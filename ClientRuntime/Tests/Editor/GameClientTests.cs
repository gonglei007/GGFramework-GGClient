using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;

namespace GGFramework.GGClient.Runtime.Tests
{
    public class GameClientTests
    {
        private sealed class Lease : IDisposable
        {
            public int Calls;
            public void Dispose() => Calls++;
        }

        [Test]
        public async Task LifecycleOrdersModulesAndRecreatesScopes()
        {
            var calls = new List<string>();
            using var client = new GameClient();
            foreach (string name in new[] { "a", "b" })
                client.Use(name, scope =>
                {
                    calls.Add("+" + name);
                    scope.Defer(name, () => calls.Add("-" + name));
                    return Task.CompletedTask;
                }, () => calls.Add("pause" + name), () => calls.Add("resume" + name));
            await client.StartAsync();
            var first = client.Root.Token;
            client.Suspend();
            client.Suspend();
            client.Resume();
            client.Resume();
            await client.RestartAsync();
            Assert.IsFalse(first.IsCurrent);
            Assert.AreEqual(2, client.StartedCount);
            client.Stop();
            client.Stop();
            CollectionAssert.AreEqual(new[] { "+a", "+b", "pauseb", "pausea", "resumea", "resumeb",
                "-b", "-a", "+a", "+b", "-b", "-a" }, calls);
        }

        [Test]
        public async Task FailingModuleRollsBackPartialResourcesAndKeepsBothErrors()
        {
            var calls = new List<string>();
            using var client = new GameClient()
                .Use("one", scope =>
                {
                    scope.Defer("first", () => calls.Add("first"));
                    return Task.CompletedTask;
                })
                .Use("two", scope =>
                {
                    scope.Defer("partial", () => { calls.Add("partial"); throw new Exception("cleanup"); });
                    throw new Exception("init");
                });
            try { await client.StartAsync(); Assert.Fail(); }
            catch (AggregateException e) { Assert.AreEqual(2, e.Flatten().InnerExceptions.Count); }
            Assert.AreEqual(ClientState.Failed, client.State);
            CollectionAssert.AreEqual(new[] { "partial", "first" }, calls);
        }

        [Test]
        public async Task StopWhileStartingDoesNotPublishIntoRestart()
        {
            var held = new TaskCompletionSource<bool>();
            ClientScope old = null;
            using var client = new GameClient().Use("held", s =>
            {
                if (old != null) return Task.CompletedTask;
                old = s;
                return held.Task;
            });
            var first = client.StartAsync();
            Assert.AreEqual("held", client.StartingModule);
            await client.RestartAsync();
            Assert.IsTrue(old.Cancellation.IsCancellationRequested);
            held.SetResult(true);
            try { await first; Assert.Fail(); } catch (OperationCanceledException) { }
            Assert.AreEqual(ClientState.Running, client.State);
            Assert.AreEqual(1, client.StartedCount);
        }

        [Test]
        public async Task SessionSwitchKeepsGlobalServicesAndReleasesOldSceneOnce()
        {
            using var client = new GameClient();
            await client.StartAsync();
            var session = client.Session;
            var scene = session.CreateChild("level");
            var lease = scene.Own(new Lease());
            client.ReplaceSession();
            Assert.IsFalse(scene.Token.IsCurrent);
            Assert.IsTrue(client.Root.IsCurrent && client.Session.IsCurrent);
            session.Dispose();
            client.Stop();
            Assert.AreEqual(1, lease.Calls);
        }

        [Test]
        public void InvalidatesEntireTreeBeforeAnyCallbackAndContinuesAfterErrors()
        {
            var root = new ClientScope("root");
            var first = root.CreateChild("one");
            var lease = first.Own(new Lease());
            var second = root.CreateChild("two");
            bool invalid = false;
            second.Defer("broken", () => { invalid = !first.IsCurrent; throw new Exception(); });
            root.Cancellation.Register(() => throw new Exception("cancel"));
            var error = Assert.Throws<AggregateException>(root.Dispose);
            Assert.AreEqual(2, error.InnerExceptions.Count);
            Assert.IsTrue(invalid);
            Assert.AreEqual(1, lease.Calls);
            root.Dispose();
        }

        [Test]
        public void DuplicateAndLateOwnershipAreSafe()
        {
            var scope = new ClientScope("session");
            var lease = scope.Own(new Lease());
            Assert.Throws<InvalidOperationException>(() => scope.Own(lease));
            scope.Dispose();
            var late = new Lease();
            Assert.Throws<ObjectDisposedException>(() => scope.Own(late));
            Assert.AreEqual(1, late.Calls);
            Assert.AreEqual(1, lease.Calls);
        }

        [Test]
        public async Task GuardsRegistrationAndNotificationReentry()
        {
            using var client = new GameClient();
            client.Use("first", _ => Task.CompletedTask, client.Stop);
            Assert.Throws<InvalidOperationException>(() => client.Use("first", _ => Task.CompletedTask));
            await client.StartAsync();
            Assert.Throws<InvalidOperationException>(() => client.Use("other", _ => Task.CompletedTask));
            Assert.Throws<AggregateException>(client.Suspend);
            Assert.AreEqual(ClientState.Suspended, client.State);
            client.Resume();
            client.Dispose();
            Assert.Throws<ObjectDisposedException>(() => client.StartAsync().GetAwaiter().GetResult());
        }
    }
}
