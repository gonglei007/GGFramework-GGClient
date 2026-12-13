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
        internal StartupHandoff Handoff { get; }

        internal StartupStatus(StartupState state, string stage, int completedStages, int totalStages,
            Exception error = null, StartupHandoff handoff = null)
        {
            State = state;
            Stage = stage;
            CompletedStages = completedStages;
            TotalStages = totalStages;
            Error = error;
            Handoff = handoff;
        }
    }

    /// <summary>Ownership and cancellation for one startup attempt. Check ownership before publishing a late result.</summary>
    public readonly struct StartupContext
    {
        private readonly GenerationToken generation;
        private readonly StartupResources resources;

        public CancellationToken CancellationToken { get; }
        public bool IsCurrent => generation.IsCurrent;

        /// <summary>Registers a freshly acquired resource on the owning thread. A stale context releases it immediately.</summary>
        public bool TryOwn(IDisposable resource, bool transferOnSuccess = false)
        {
            if (resource == null) throw new ArgumentNullException(nameof(resource));
            if (IsCurrent)
            {
                resources.Own(resource, transferOnSuccess);
                return true;
            }
            resource.Dispose();
            return false;
        }

        internal StartupContext(GenerationToken generation, CancellationToken cancellationToken, StartupResources resources)
        {
            this.generation = generation;
            CancellationToken = cancellationToken;
            this.resources = resources;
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
        private Attempt active;
        private StartupHandoff pendingHandoff;
        private bool finishing;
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

        private sealed class Attempt
        {
            public readonly CancellationTokenSource Cancellation = new();
            public readonly StartupResources Resources = new();
            public readonly TaskCompletionSource<StartupStatus> Cancelled = new();
        }

        public Task<StartupStatus> RunAsync()
        {
            if (disposed) throw new ObjectDisposedException(nameof(StartupFlow));
            if (active != null || finishing)
                throw new InvalidOperationException("Cancel the active attempt before starting another.");
            DiscardHandoff();
            if (disposed) throw new ObjectDisposedException(nameof(StartupFlow));
            var attempt = active = new Attempt();
            var context = new StartupContext(generations.Advance(), attempt.Cancellation.Token, attempt.Resources);
            return ExecuteAsync(attempt, context);
        }

        /// <summary>Transfers the latest successful attempt's retained resources once, on the owning thread.</summary>
        public bool TryTakeHandoff(StartupStatus result, out StartupHandoff handoff)
        {
            handoff = null;
            if (disposed || pendingHandoff == null || !ReferenceEquals(pendingHandoff, result.Handoff)) return false;
            handoff = pendingHandoff;
            pendingHandoff = null;
            return true;
        }

        public void Cancel()
        {
            if (active == null || finishing) return;
            var attempt = active;
            active = null;
            generations.Advance();
            var cancelled = new StartupStatus(StartupState.Cancelled, Current.Stage, Current.CompletedStages, stages.Length);
            Current = cancelled;

            var errors = new List<Exception>();
            try { attempt.Cancellation.Cancel(); }
            catch (Exception error) { errors.Add(error); }
            attempt.Resources.Finish(false, errors);
            attempt.Cancelled.SetResult(new StartupStatus(StartupState.Cancelled, cancelled.Stage,
                cancelled.CompletedStages, stages.Length, CombineErrors(errors)));
        }

        private async Task<StartupStatus> ExecuteAsync(Attempt attempt, StartupContext context)
        {
            int completed = 0;
            string stageName = null;
            Exception failure = null;
            try
            {
                try
                {
                    foreach (var stage in stages)
                    {
                        stageName = stage.Name;
                        Current = new StartupStatus(StartupState.Running, stageName, completed, stages.Length);
                        await stage.Execute(context);
                        if (!context.IsCurrent) break;
                        completed++;
                    }
                }
                catch (Exception error) { failure = error; }

                if (!context.IsCurrent) return await attempt.Cancelled.Task;

                finishing = true;
                try
                {
                    generations.Advance();
                    var errors = new List<Exception>();
                    if (failure != null) errors.Add(failure);
                    pendingHandoff = attempt.Resources.Finish(failure == null, errors);
                    if (disposed && pendingHandoff != null)
                    {
                        try { DiscardHandoff(); }
                        catch (Exception error) { errors.Add(error); }
                    }
                    if (disposed)
                        return Current = new StartupStatus(StartupState.Cancelled, stageName, completed, stages.Length,
                            CombineErrors(errors));
                    if (errors.Count > 0)
                        return Current = new StartupStatus(StartupState.Failed, failure == null ? "Startup cleanup" : stageName,
                            completed, stages.Length, CombineErrors(errors));
                    return Current = new StartupStatus(StartupState.Succeeded, null, completed, stages.Length,
                        handoff: pendingHandoff);
                }
                finally
                {
                    active = null;
                    finishing = false;
                }
            }
            finally { attempt.Cancellation.Dispose(); }
        }

        private static Exception CombineErrors(List<Exception> errors) =>
            errors.Count == 0 ? null : errors.Count == 1 ? errors[0] : new AggregateException(errors);

        private void DiscardHandoff()
        {
            var handoff = pendingHandoff;
            if (handoff == null) return;
            pendingHandoff = null;
            bool wasFinishing = finishing;
            finishing = true;
            try { handoff.Dispose(); }
            finally { finishing = wasFinishing; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                Cancel();
                DiscardHandoff();
            }
            finally { generations.Dispose(); }
        }
    }
}
