using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.Core;

namespace GGFramework.GGClient.Startup
{
    public enum StartupState { Idle, Running, Succeeded, Failed, Cancelled }

    public readonly struct StartupStatus
    {
        public StartupState State { get; }
        public string Stage { get; }
        public int CompletedStages { get; }
        public int TotalStages { get; }
        public Exception Error { get; }

        internal StartupStatus(StartupState state, string stage, int completedStages, int totalStages, Exception error = null)
        {
            State = state;
            Stage = stage;
            CompletedStages = completedStages;
            TotalStages = totalStages;
            Error = error;
        }
    }

    /// <summary>Ownership and cancellation for one startup attempt. Check ownership before publishing a late result.</summary>
    public readonly struct StartupContext
    {
        private readonly GenerationToken generation;

        public CancellationToken CancellationToken { get; }
        public bool IsCurrent => generation.IsCurrent;

        internal StartupContext(GenerationToken generation, CancellationToken cancellationToken)
        {
            this.generation = generation;
            CancellationToken = cancellationToken;
        }
    }

    public sealed class StartupStage
    {
        public string Name { get; }
        internal Func<StartupContext, Task> Execute { get; }

        public StartupStage(string name, Func<StartupContext, Task> execute)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A stage needs a name.", nameof(name));
            Name = name;
            Execute = execute ?? throw new ArgumentNullException(nameof(execute));
        }
    }

    /// <summary>Runs independent attempts on its owning synchronization context, normally Unity's main thread.</summary>
    public sealed class StartupFlow : IDisposable
    {
        private readonly StartupStage[] stages;
        private readonly GenerationScope generations = new();
        private CancellationTokenSource active;
        private bool disposed;

        public StartupStatus Current { get; private set; }

        public StartupFlow(IEnumerable<StartupStage> stages)
        {
            if (stages == null) throw new ArgumentNullException(nameof(stages));
            this.stages = new List<StartupStage>(stages).ToArray();
            if (this.stages.Length == 0 || Array.Exists(this.stages, stage => stage == null))
                throw new ArgumentException("Provide at least one stage and no null stages.", nameof(stages));
            Current = new StartupStatus(StartupState.Idle, null, 0, this.stages.Length);
        }

        public Task<StartupStatus> RunAsync()
        {
            if (disposed) throw new ObjectDisposedException(nameof(StartupFlow));
            if (active != null) throw new InvalidOperationException("Cancel the active attempt before starting another.");
            active = new CancellationTokenSource();
            return ExecuteAsync(active, new StartupContext(generations.Advance(), active.Token));
        }

        public void Cancel()
        {
            if (active == null) return;
            var attempt = active;
            active = null;
            generations.Advance();
            Current = new StartupStatus(StartupState.Cancelled, Current.Stage, Current.CompletedStages, stages.Length);
            attempt.Cancel();
        }

        private async Task<StartupStatus> ExecuteAsync(CancellationTokenSource attempt, StartupContext context)
        {
            int completed = 0;
            string stageName = null;
            StartupStatus result;
            try
            {
                foreach (var stage in stages)
                {
                    stageName = stage.Name;
                    Current = new StartupStatus(StartupState.Running, stageName, completed, stages.Length);
                    await stage.Execute(context);
                    if (!context.IsCurrent)
                        return new StartupStatus(StartupState.Cancelled, stageName, completed, stages.Length);
                    completed++;
                }

                result = new StartupStatus(StartupState.Succeeded, null, completed, stages.Length);
            }
            catch (Exception error)
            {
                if (!context.IsCurrent)
                    return new StartupStatus(StartupState.Cancelled, stageName, completed, stages.Length);
                result = new StartupStatus(StartupState.Failed, stageName, completed, stages.Length, error);
            }
            finally
            {
                attempt.Dispose();
            }

            active = null;
            generations.Advance();
            Current = result;
            return result;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { Cancel(); }
            finally { generations.Dispose(); }
        }
    }
}
