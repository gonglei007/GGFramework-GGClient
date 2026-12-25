using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;

namespace GGFramework.GGClient.Runtime.Tests
{
    public class RuntimeBoundaryTests
    {
        [Test]
        public async Task ModuleCannotEndItsOwnLifetimeWhileClientKeepsRunning()
        {
            ClientScope module = null;
            int released = 0;
            using var client = new GameClient().Use("owned", scope =>
            {
                module = scope;
                scope.Defer("module", () => released++);
                Assert.Throws<InvalidOperationException>(scope.Dispose);
                return Task.CompletedTask;
            });
            await client.StartAsync();
            Assert.Throws<InvalidOperationException>(module.Dispose);
            client.ReplaceSession();
            Assert.IsTrue(module.IsCurrent);
            Assert.AreEqual(0, released);
            client.Stop();
            Assert.IsFalse(module.IsCurrent);
            module.Dispose();
            Assert.AreEqual(1, released);
        }

        [Test]
        public async Task BorrowersCannotEndClientLifetimes()
        {
            using var client = new GameClient();
            await client.StartAsync();
            var root = client.RootContext;
            var session = client.SessionContext;
            Assert.Throws<InvalidOperationException>(() => client.Root.Dispose());
            Assert.Throws<InvalidOperationException>(() => client.Session.Dispose());
            Assert.IsTrue(root.IsCurrent && session.IsCurrent);
            var child = session.CreateChild("screen");
            child.Dispose();
            Assert.IsFalse(child.IsCurrent);
            client.ReplaceSession();
            Assert.IsFalse(session.IsCurrent);
            Assert.IsTrue(root.IsCurrent && client.SessionContext.IsCurrent);
            client.Stop();
            Assert.IsFalse(root.IsCurrent);
            await client.StartAsync();
            Assert.AreEqual(ClientState.Running, client.State);
        }

        [Test]
        public async Task ReentrantRootDisposalCannotStrandSessionReplacement()
        {
            using var client = new GameClient();
            await client.StartAsync();
            client.SessionContext.Defer("invalid release", client.Root.Dispose);
            Assert.Throws<AggregateException>(() => client.ReplaceSession());
            Assert.IsTrue(client.SessionContext.IsCurrent);
            client.Stop();
            Assert.AreEqual(ClientState.Stopped, client.State);
            await client.RestartAsync();
            Assert.IsTrue(client.RootContext.IsCurrent && client.SessionContext.IsCurrent);
        }

        [Test]
        public async Task MultipleStopFailuresDoNotSkipOtherModulesOrRetryTheirCleanup()
        {
            using var client = new GameClient();
            var order = new List<string>();
            foreach (var name in new[] { "first", "second", "third" })
                client.Use(name, module =>
                {
                    module.Defer("stop", () =>
                    {
                        order.Add(name);
                        if (name != "first") throw new InvalidOperationException(name);
                    });
                    return Task.CompletedTask;
                });

            await client.StartAsync();
            var error = Assert.Throws<AggregateException>(client.Stop);
            Assert.AreSame(error, client.LastError);
            Assert.AreEqual(2, error.InnerExceptions.Count);
            Assert.AreEqual("third", error.InnerExceptions[0].InnerException.Message);
            Assert.AreEqual("second", error.InnerExceptions[1].InnerException.Message);
            Assert.AreEqual(ClientState.Stopped, client.State);
            client.Stop();
            CollectionAssert.AreEqual(new[] { "third", "second", "first" }, order);
        }

        [Test]
        public async Task ReplacementIsUsableEvenWhenOldSessionCleanupThrows()
        {
            using var client = new GameClient();
            await client.StartAsync();
            var old = client.Session;
            var scene = old.CreateChild("scene");
            old.Defer("broken", () => throw new FormatException());

            Assert.Throws<AggregateException>(() => client.ReplaceSession());
            Assert.IsFalse(old.IsCurrent || scene.IsCurrent);
            Assert.IsTrue(client.Root.IsCurrent && client.Session.IsCurrent);
            Assert.AreNotSame(old, client.Session);
            Assert.AreEqual(ClientState.Running, client.State);
            var calls = 0;
            client.Session.Defer("next", () => calls++);
            client.ReplaceSession();
            Assert.AreEqual(1, calls);
        }
    }
}
