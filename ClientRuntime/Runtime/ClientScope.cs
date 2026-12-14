using System;
using System.Collections.Generic;
using System.Threading;
using GGFramework.Core;

namespace GGFramework.GGClient.Runtime
{
    /// <summary>Main-thread ownership tree. Dispose a child to end just that lifetime.</summary>
    public sealed class ClientScope : IDisposable
    {
        private readonly GenerationScope generation = new();
        private readonly CancellationTokenSource cancellation = new();
        private readonly List<(string Name, Action Release, ClientScope Child, IDisposable Owner)> entries = new();
        private ClientScope parent;

        public string Name { get; }
        public GenerationToken Token { get; }
        public CancellationToken Cancellation { get; }
        public bool IsCurrent => Token.IsCurrent;

        public ClientScope(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException(nameof(name));
            Name = name;
            Token = generation.Capture();
            Cancellation = cancellation.Token;
        }

        public ClientScope CreateChild(string name)
        {
            if (!IsCurrent) throw new ObjectDisposedException(Name);
            var child = new ClientScope(name) { parent = this };
            entries.Add((name, null, child, null));
            return child;
        }

        /// <summary>Takes ownership, including disposal of results arriving after shutdown.</summary>
        public T Own<T>(T resource) where T : class, IDisposable
        {
            if (resource == null) throw new ArgumentNullException(nameof(resource));
            if (resource is ClientScope) throw new ArgumentException("Use CreateChild for nested scopes.");
            foreach (var entry in entries)
                if (ReferenceEquals(entry.Owner, resource)) throw new InvalidOperationException("Already owned.");
            if (!IsCurrent)
            {
                resource.Dispose();
                throw new ObjectDisposedException(Name);
            }
            entries.Add((resource.GetType().Name, resource.Dispose, null, resource));
            return resource;
        }

        public void Defer(string name, Action release)
        {
            if (release == null) throw new ArgumentNullException(nameof(release));
            if (!IsCurrent) throw new ObjectDisposedException(Name);
            entries.Add((name, release, null, null));
        }

        public void Dispose()
        {
            if (!IsCurrent) return;
            parent?.entries.RemoveAll(entry => entry.Child == this);
            Invalidate();
            var failures = new List<Exception>();
            Release(failures);
            if (failures.Count > 0) throw new AggregateException(Name + " cleanup failed.", failures);
        }

        // Invalidate every descendant before invoking any user cancellation or release callback.
        private void Invalidate()
        {
            generation.Dispose();
            parent = null;
            foreach (var entry in entries) entry.Child?.Invalidate();
        }

        private void Release(List<Exception> failures)
        {
            try { cancellation.Cancel(); }
            catch (Exception error) { failures.Add(error); }
            cancellation.Dispose();
            for (int i = entries.Count - 1; i >= 0; --i)
            {
                var entry = entries[i];
                if (entry.Child != null) entry.Child.Release(failures);
                else
                {
                    try { entry.Release(); }
                    catch (Exception error)
                    {
                        failures.Add(new InvalidOperationException(Name + "/" + entry.Name + " cleanup failed.", error));
                    }
                }
            }
            entries.Clear();
        }
    }
}
