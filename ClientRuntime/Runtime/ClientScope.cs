using System;
using System.Collections.Generic;
using System.Threading;
using GGFramework.Core;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("GGFramework.GGClient.Flow")]

namespace GGFramework.GGClient.Runtime
{
    /// <summary>Borrow a client lifetime. Only children created by the caller may be disposed by it.</summary>
    public interface IClientContext
    {
        string Name { get; }
        GenerationToken Token { get; }
        CancellationToken Cancellation { get; }
        bool IsCurrent { get; }
        ClientScope CreateChild(string name);
        T Own<T>(T resource) where T : class, IDisposable;
        void Defer(string name, Action release);
    }

    /// <summary>Main-thread ownership tree. Dispose a child to end just that lifetime.</summary>
    public sealed class ClientScope : IClientContext, IDisposable
    {
        private readonly GenerationScope generation = new();
        private readonly CancellationTokenSource cancellation = new();
        private readonly List<(string Name, Action Release, ClientScope Child, IDisposable Owner)> entries = new();
        private ClientScope parent;

        public string Name { get; }
        public GenerationToken Token { get; }
        public CancellationToken Cancellation { get; }
        public bool IsCurrent => Token.IsCurrent;

        private readonly bool clientOwned;

        public ClientScope(string name) : this(name, false) { }

        internal ClientScope(string name, bool clientOwned)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException(nameof(name));
            this.clientOwned = clientOwned;
            Name = name;
            Token = generation.Capture();
            Cancellation = cancellation.Token;
        }

        public ClientScope CreateChild(string name) => CreateChild(name, false);

        internal ClientScope CreateChild(string name, bool clientOwned)
        {
            if (!IsCurrent) throw new ObjectDisposedException(Name);
            var child = new ClientScope(name, clientOwned) { parent = this };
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
            if (clientOwned)
                throw new InvalidOperationException("Only the owning GameClient or ClientFlow can retire this scope.");
            ReleaseOwned();
        }

        internal void ReleaseOwned()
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
