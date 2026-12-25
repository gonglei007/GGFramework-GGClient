using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GGFramework.GGClient.Runtime
{
    public enum ClientState { Created, Starting, Running, Suspended, Stopping, Stopped, Failed }

    /// <summary>Configure once. Each start creates fresh module and session lifetimes.</summary>
    public sealed class GameClient : IDisposable
    {
        private readonly List<(string Name, Func<ClientScope, Task> Start, Action Suspend, Action Resume)> modules = new();
        private bool notifying;
        private bool disposed;

        public ClientState State { get; private set; }
        // Concrete handles remain available for compatibility. Prefer borrowed contexts.
        public IClientContext RootContext => Root;
        public IClientContext SessionContext => Session;
        public ClientScope Root { get; private set; }
        public ClientScope Session { get; private set; }
        public string StartingModule { get; private set; }
        public int StartedCount { get; private set; }
        public int ModuleCount => modules.Count;
        public Exception LastError { get; private set; }

        public GameClient Use(string name, Func<ClientScope, Task> start, Action suspend = null, Action resume = null)
        {
            if (State != ClientState.Created) throw new InvalidOperationException("Registration is closed.");
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException(nameof(name));
            if (start == null) throw new ArgumentNullException(nameof(start));
            if (modules.Exists(m => m.Name == name)) throw new InvalidOperationException("Duplicate module " + name);
            modules.Add((name, start, suspend, resume));
            return this;
        }

        public async Task StartAsync()
        {
            if (disposed) throw new ObjectDisposedException(nameof(GameClient));
            if (State != ClientState.Created && State != ClientState.Stopped && State != ClientState.Failed)
                throw new InvalidOperationException("Cannot start from " + State);
            var run = Root = new ClientScope("Client", clientOwned: true);
            State = ClientState.Starting;
            LastError = null;
            try
            {
                foreach (var module in modules)
                {
                    StartingModule = module.Name;
                    await module.Start(run.CreateChild(module.Name, clientOwned: true));
                    run.Cancellation.ThrowIfCancellationRequested();
                    StartedCount++;
                }
                StartingModule = null;
                Session = run.CreateChild("Session", clientOwned: true);
                State = ClientState.Running;
            }
            catch (Exception error)
            {
                if (Root != run) throw new OperationCanceledException("Start superseded.", error, run.Cancellation);
                LastError = error;
                try { Shutdown(ClientState.Failed); }
                catch (Exception cleanup)
                {
                    LastError = new AggregateException(error, cleanup);
                    throw LastError;
                }
                throw;
            }
        }

        public ClientScope ReplaceSession()
        {
            EnsureActive();
            // Allocate before retiring the old session. A failed allocation leaves it usable.
            var next = Root.CreateChild("Session", clientOwned: true);
            notifying = true;
            try { Session.ReleaseOwned(); }
            finally
            {
                Session = next;
                notifying = false;
            }
            return Session;
        }

        public void Suspend() => Notify(true);
        public void Resume() => Notify(false);

        private void EnsureActive()
        {
            if (notifying || (State != ClientState.Running && State != ClientState.Suspended))
                throw new InvalidOperationException("No active client or lifecycle callback in progress.");
        }

        private void Notify(bool suspend)
        {
            EnsureActive();
            var target = suspend ? ClientState.Suspended : ClientState.Running;
            if (State == target) return;
            State = target;
            notifying = true;
            var failures = new List<Exception>();
            try
            {
                for (int i = 0; i < modules.Count; i++)
                {
                    var module = modules[suspend ? modules.Count - i - 1 : i];
                    try { (suspend ? module.Suspend : module.Resume)?.Invoke(); }
                    catch (Exception e) { failures.Add(new InvalidOperationException(module.Name, e)); }
                }
            }
            finally { notifying = false; }
            if (failures.Count > 0)
            {
                LastError = new AggregateException(failures);
                throw LastError;
            }
        }

        public async Task RestartAsync()
        {
            Stop();
            await StartAsync();
        }

        public void Stop()
        {
            if (notifying) throw new InvalidOperationException("Cannot stop during a lifecycle notification.");
            if (State == ClientState.Stopping || State == ClientState.Stopped) return;
            Shutdown(ClientState.Stopped);
        }

        private void Shutdown(ClientState finalState)
        {
            State = ClientState.Stopping;
            var run = Root;
            Root = Session = null;
            StartingModule = null;
            StartedCount = 0;
            try { run?.ReleaseOwned(); }
            catch (Exception error) { LastError = error; throw; }
            finally { State = finalState; }
        }

        public void Dispose()
        {
            if (notifying) throw new InvalidOperationException("Cannot dispose during a lifecycle notification.");
            disposed = true;
            Stop();
        }
    }
}
