using System;
using System.Collections;
using UnityEngine;

namespace GGFramework.GGClient.Runtime
{
    /// <summary>One replaceable main-thread operation. Dispose its scope on completion.</summary>
    public sealed class ClientTaskSlot
    {
        public ClientScope Current { get; private set; }
        public bool Busy => Current?.IsCurrent == true;

        public ClientScope Begin(string name, ClientScope parent = null)
        {
            var next = parent == null ? new ClientScope(name) : parent.CreateChild(name);
            var old = Current;
            Current = next;
            next.Defer("Clear task", () =>
            {
                if (Current == next) Current = null;
            });
            // An old cleanup can re-enter Begin. Never overwrite that newer operation.
            old?.Dispose();
            return next;
        }

        public void Cancel() => Current?.Dispose();
    }

    public static class ClientCoroutines
    {
        /// <summary>The scope can outlive the coroutine, e.g. while its result is playing.</summary>
        public static void Run(this ClientScope scope, MonoBehaviour host, IEnumerator work)
        {
            if (!scope.IsCurrent) return;
            if (!host) throw new ArgumentNullException(nameof(host));
            if (work == null) throw new ArgumentNullException(nameof(work));
            var routine = host.StartCoroutine(work);
            if (routine == null) return;
            // The first MoveNext may already have cancelled the scope.
            void Stop() { if (host) host.StopCoroutine(routine); }
            if (scope.IsCurrent) scope.Cancellation.Register(Stop);
            else Stop();
        }
    }
}
