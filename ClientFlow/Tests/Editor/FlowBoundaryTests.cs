using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using NUnit.Framework;

namespace GGFramework.GGClient.Flow.Tests
{
    public class FlowBoundaryTests
    {
        [Test]
        public async Task OnlyFlowCanRetireAStageButBorrowersCanEndTheirOwnChildren()
        {
            using var session = new ClientScope("session");
            using var flow = new ClientFlow<string>(session);
            IClientContext context = null;
            int releases = 0, children = 0;
            await flow.SwitchAsync("a", stage =>
            {
                context = stage.Context;
                context.Defer("stage", () => releases++);
                using var child = context.CreateChild("child");
                child.Defer("child", () => children++);
#pragma warning disable CS0618
                Assert.Throws<InvalidOperationException>(() => stage.Scope.Dispose());
#pragma warning restore CS0618
                return Task.FromResult("a");
            });
            Assert.AreEqual(1, children);
            if (context is IDisposable disposable)
                Assert.Throws<InvalidOperationException>(() => disposable.Dispose());
            Assert.IsTrue(context.IsCurrent);
            Assert.AreEqual("a", flow.CurrentName);
            Assert.AreEqual(0, releases);
            await flow.SwitchAsync("b", _ => Task.FromResult("b"));
            Assert.IsTrue(context.Cancellation.IsCancellationRequested);
            session.Dispose();
            Assert.AreEqual(1, releases);
        }

        [Test]
        public async Task ExitReplacingSessionCannotReturnAnAlreadyRetiredStage()
        {
            using var client = new GameClient();
            await client.StartAsync();
            using var flow = new ClientFlow<string>(client.SessionContext);
            await flow.SwitchAsync("previous", stage =>
            {
                stage.Context.Defer("logout", () => client.ReplaceSession());
                return Task.FromResult("previous");
            });
            int releases = 0;
            try
            {
                await flow.SwitchAsync("new", stage =>
                {
                    stage.Context.Defer("released", () => releases++);
                    return Task.FromResult("new");
                });
                Assert.Fail("Returned a retired result");
            }
            catch (OperationCanceledException) { }
            Assert.AreEqual(1, releases);
            Assert.IsNull(flow.Current);
            Assert.IsTrue(client.SessionContext.IsCurrent);
        }

        [Test]
        public async Task SwitchingAccountRejectsPendingSceneEvenWhenLoaderIgnoresCancellation()
        {
            using var client = new GameClient();
            await client.StartAsync();
            var old = new ClientFlow<string>(client.Session);
            var gate = new TaskCompletionSource<string>();
            int releases = 0;
            var loading = old.SwitchAsync("level", stage =>
            {
                stage.Context.Defer("level", () => releases++);
                return gate.Task;
            });
            var next = new ClientFlow<string>(client.ReplaceSession());
            await next.SwitchAsync("home", _ => Task.FromResult("new"));
            Assert.AreEqual(1, releases);
            gate.SetResult("old");
            try { await loading; Assert.Fail("Late scene committed."); }
            catch (OperationCanceledException) { }
            Assert.IsNull(old.CurrentName);
            Assert.AreEqual("new", next.Current);
            Assert.AreEqual(1, releases);
        }

        [Test]
        public async Task RollbackKeepsCurrentStageAndBothPreparationAndCleanupErrors()
        {
            using var session = new ClientScope("session");
            var flow = new ClientFlow<string>(session);
            var home = await flow.SwitchAsync("home", _ => Task.FromResult("home"));
            var prepare = new FormatException();
            var cleanup = new InvalidOperationException();
            try
            {
                await flow.SwitchAsync("level", stage =>
                {
                    stage.Context.Defer("release", () => throw cleanup);
                    throw prepare;
                });
                Assert.Fail("Transition succeeded.");
            }
            catch (AggregateException error)
            {
                var failures = error.Flatten().InnerExceptions;
                Assert.AreEqual(2, failures.Count);
                Assert.AreSame(prepare, failures[0]);
                Assert.AreSame(cleanup, failures[1].InnerException);
            }
            Assert.AreEqual(home, flow.Current);
            Assert.IsFalse(flow.IsSwitching);
            Assert.AreEqual("retry", await flow.SwitchAsync("level", _ => Task.FromResult("retry")));
        }

        [Test]
        public async Task InlineLoaderCompletionDuringParentReleaseCannotCommit()
        {
            var session = new ClientScope("session");
            var flow = new ClientFlow<int>(session);
            var gate = new TaskCompletionSource<int>();
            var loading = flow.SwitchAsync("scene", _ => gate.Task);
            session.Defer("finish loader", () => gate.SetResult(1));
            session.Dispose();
            try { await loading; Assert.Fail("Disposed stage committed."); }
            catch (OperationCanceledException) { }
            Assert.IsNull(flow.CurrentName);
        }

        [Test]
        public async Task ProgressIsMonotonicBoundedAndStartsOverForEachCandidate()
        {
            using var session = new ClientScope("session");
            var flow = new ClientFlow<int>(session);
            await flow.SwitchAsync("one", stage =>
            {
                stage.Report(.75f);
                stage.Report(.2f);
                foreach (float value in new[] { -.1f, 1.1f, float.NaN, float.PositiveInfinity })
                    Assert.Throws<ArgumentOutOfRangeException>(() => stage.Report(value));
                Assert.AreEqual(.75f, flow.Progress);
                return Task.FromResult(1);
            });
            Assert.AreEqual(1f, flow.Progress);
            await flow.SwitchAsync("two", stage =>
            {
                Assert.AreEqual(0f, flow.Progress);
                return Task.FromResult(2);
            });
        }
    }
}
