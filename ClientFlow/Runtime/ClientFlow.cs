using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;

namespace GGFramework.GGClient.Flow
{
    public sealed class FlowStage<T>
    {
        internal FlowStage(ClientScope scope, T previous)
        {
            Lifetime = scope;
            Previous = previous;
        }

        public T Previous { get; }
        internal ClientScope Lifetime { get; }
        public IClientContext Context => Lifetime;
        [Obsolete("Borrow Context instead. Only ClientFlow can retire this stage.")]
        public ClientScope Scope => Lifetime;
        public float Progress { get; private set; }

        public void Report(float value)
        {
            if (float.IsNaN(value) || value < 0 || value > 1) throw new ArgumentOutOfRangeException(nameof(value));
            if (Context.IsCurrent && value > Progress) Progress = value;
        }
    }

    /// <summary>Prepare a candidate under the session, then publish it and retire the previous stage.</summary>
    public sealed class ClientFlow<T> : IDisposable
    {
        private readonly ClientScope lifetime;
        private FlowStage<T> pending;
        private ClientScope active;
        private T value;

        public ClientFlow(ClientScope session) : this((IClientContext)session) { }

        public ClientFlow(IClientContext session) =>
            lifetime = (session ?? throw new ArgumentNullException(nameof(session))).CreateChild("Flow");

        public T Current => active?.IsCurrent == true ? value : default;
        public string CurrentName => active?.IsCurrent == true ? active.Name : null;
        public bool IsSwitching => pending != null && lifetime.IsCurrent;
        public float Progress => IsSwitching ? pending.Progress : CurrentName == null ? 0 : 1;
        public Exception LastExitError { get; private set; }

        public async Task<T> SwitchAsync(string name, Func<FlowStage<T>, Task<T>> prepare)
        {
            if (prepare == null) throw new ArgumentNullException(nameof(prepare));
            if (IsSwitching || name == CurrentName) throw new InvalidOperationException("Duplicate or overlapping transition.");
            var next = pending = new FlowStage<T>(lifetime.CreateChild(name, clientOwned: true), Current);
            try
            {
                T result = await prepare(next);
                // A parent's cleanup callback can finish the loader before cancellation reaches this child.
                if (!next.Lifetime.IsCurrent) throw new OperationCanceledException(next.Lifetime.Cancellation);
                var previous = active;
                active = next.Lifetime;
                value = result;
                LastExitError = null;
                // The new stage is committed. A teardown error cannot resurrect its predecessor.
                try { previous?.ReleaseOwned(); }
                catch (Exception error) { LastExitError = error; }
                // Exit callbacks can stop the client or replace its session synchronously.
                if (!next.Context.IsCurrent) throw new OperationCanceledException(next.Context.Cancellation);
                return result;
            }
            catch (Exception error)
            {
                try { next.Lifetime.ReleaseOwned(); }
                catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                throw;
            }
            finally { if (pending == next) pending = null; }
        }

        public void Cancel()
        {
            var attempt = pending;
            if (attempt == null || active == attempt.Lifetime) return;
            pending = null;
            attempt.Lifetime.ReleaseOwned();
        }

        public void Dispose() => lifetime.Dispose();
    }
}
