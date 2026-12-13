using System;
using System.Collections.Generic;

namespace GGFramework.GGClient.Startup
{
    /// <summary>Resources accepted by the next host. Dispose this owner when that host exits.</summary>
    public sealed class StartupHandoff : IDisposable
    {
        private List<IDisposable> resources;

        internal StartupHandoff(List<IDisposable> resources) => this.resources = resources;

        public void Dispose()
        {
            var owned = resources;
            resources = null;
            if (owned == null) return;
            var errors = new List<Exception>();
            Release(owned, errors);
            if (errors.Count > 0) throw new AggregateException("Startup handoff cleanup failed.", errors);
        }

        internal static void Release(List<IDisposable> owned, List<Exception> errors)
        {
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                try { owned[i].Dispose(); }
                catch (Exception error) { errors.Add(error); }
            }
        }
    }

    internal sealed class StartupResources
    {
        private readonly List<(IDisposable Resource, bool Keep)> resources = new();

        public void Own(IDisposable resource, bool keep)
        {
            foreach (var entry in resources)
                if (ReferenceEquals(entry.Resource, resource))
                    throw new InvalidOperationException("Register each startup resource only once.");
            resources.Add((resource, keep));
        }


        public StartupHandoff Finish(bool succeeded, List<Exception> errors)
        {
            var release = new List<IDisposable>();
            var retained = new List<IDisposable>();
            foreach (var entry in resources)
                (succeeded && entry.Keep ? retained : release).Add(entry.Resource);
            resources.Clear();

            StartupHandoff.Release(release, errors);
            if (errors.Count > 0)
            {
                StartupHandoff.Release(retained, errors);
                return null;
            }
            return retained.Count == 0 ? null : new StartupHandoff(retained);
        }
    }
}
