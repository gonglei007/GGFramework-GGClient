using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using NUnit.Framework;

namespace GGFramework.GGClient.Flow.Tests
{
    public class ClientFlowTests
    {
        [Test]
        public async Task PreparationFailureKeepsPreviousStage()
        {
            using var root = new ClientScope("session");
            var flow = new ClientFlow<string>(root);
            bool rolledBack = false;
            await flow.SwitchAsync("home", _ => Task.FromResult("profile"));
            try
            {
                await flow.SwitchAsync("bad", stage =>
                {
                    stage.Context.Defer("partial", () => rolledBack = true);
                    throw new FormatException();
                });
                Assert.Fail();
            }
            catch (FormatException) { }
            Assert.IsTrue(rolledBack);
            Assert.AreEqual("profile", flow.Current);
            Assert.AreEqual("home", flow.CurrentName);
        }

        [Test]
        public async Task CancelThenRetryDiscardsLateResultAndProgress()
        {
            using var root = new ClientScope("session");
            var flow = new ClientFlow<int>(root);
            var held = new TaskCompletionSource<int>();
            var pending = flow.SwitchAsync("first", stage => { stage.Report(.4f); return held.Task; });
            Assert.AreEqual(.4f, flow.Progress);
            Assert.Throws<InvalidOperationException>(() => flow.SwitchAsync("other", _ => Task.FromResult(9)).GetAwaiter().GetResult());
            flow.Cancel();
            await flow.SwitchAsync("second", _ => Task.FromResult(2));
            held.SetResult(1);
            try { await pending; Assert.Fail(); } catch (OperationCanceledException) { }
            Assert.AreEqual(2, flow.Current);
            Assert.AreEqual(1, flow.Progress);
        }

        [Test]
        public async Task CommitReportsExitFailureWithoutRestoringDisposedStage()
        {
            using var root = new ClientScope("session");
            var flow = new ClientFlow<int>(root);
            await flow.SwitchAsync("first", stage =>
            {
                stage.Context.Defer("exit", () => throw new Exception());
                return Task.FromResult(1);
            });
            await flow.SwitchAsync("second", stage => Task.FromResult(stage.Previous + 1));
            Assert.AreEqual(2, flow.Current);
            Assert.IsInstanceOf<AggregateException>(flow.LastExitError);
            root.Dispose();
            Assert.IsNull(flow.CurrentName);
        }
    }
}
