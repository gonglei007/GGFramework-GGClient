using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using NUnit.Framework;

namespace GGFramework.GGClient.Recovery.Tests
{
    public class RecoveryBoundaryTests
    {
        [Test]
        public async Task BorrowedContextCancelsPendingRecoveryWithoutStoppingRoot()
        {
            using var client = new GameClient();
            await client.StartAsync();
            var old = client.SessionContext;
            var recovery = new ClientRecovery(old, new RetryPolicy(1, 0));
            var delayed = new TaskCompletionSource<RecoveryResult>();
            var result = recovery.RecoverAsync(_ => delayed.Task);
            client.ReplaceSession();
            Assert.IsTrue(result.IsCanceled);
            delayed.SetResult(RecoveryResult.Retry);
            Assert.AreEqual(1, recovery.Attempts);
            Assert.IsFalse(old.IsCurrent);
            Assert.IsTrue(client.RootContext.IsCurrent && client.SessionContext.IsCurrent);
        }

        [Test]
        public async Task NextRecoveryAfterSuccessHasAnIndependentBudget()
        {
            using var session = new ClientScope("session");
            var recovery = new ClientRecovery(session, new RetryPolicy(1, 0));
            int calls = 0;
            for (int i = 0; i < 2; ++i)
            {
                var result = await recovery.RecoverAsync(_ => Task.FromResult(
                    ++calls % 2 == 1 ? RecoveryResult.Retry : RecoveryResult.Restored));
                Assert.AreEqual(RecoveryResult.Restored, result);
                Assert.AreEqual(2, recovery.Attempts);
                Assert.IsFalse(recovery.IsRecovering);
            }
            Assert.AreEqual(4, calls);
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task FailureDoesNotPoisonNextRecovery(bool synchronous)
        {
            using var session = new ClientScope("session");
            var recovery = new ClientRecovery(session, new RetryPolicy(2, 0));
            var gate = new TaskCompletionSource<RecoveryResult>();
            var error = new FormatException();
            var attempt = recovery.RecoverAsync(_ => synchronous ? throw error : gate.Task);
            if (!synchronous) gate.SetException(error);
            try { await attempt; Assert.Fail("Expected the original error."); }
            catch (FormatException failure) { Assert.AreSame(error, failure); }
            Assert.IsFalse(recovery.IsRecovering);
            Assert.AreEqual(1, recovery.Attempts);
            Assert.AreEqual(RecoveryResult.Restored,
                await recovery.RecoverAsync(_ => Task.FromResult(RecoveryResult.Restored)));
        }

        [Test]
        public async Task ParentCleanupCannotCompleteOldRecoveryWithSuccess()
        {
            var root = new ClientScope("root");
            var recovery = new ClientRecovery(root.CreateChild("session"), new RetryPolicy(1, 0));
            var gate = new TaskCompletionSource<RecoveryResult>();
            var pending = recovery.RecoverAsync(_ => gate.Task);
            root.Defer("finish request", () => gate.SetResult(RecoveryResult.Restored));
            root.Dispose();
            try { await pending; Assert.Fail("Disposed session restored."); }
            catch (OperationCanceledException) { }
            Assert.IsFalse(recovery.IsRecovering);
        }

        [Test]
        public async Task ZeroBudgetMakesExactlyOneAttemptAndPolicyRejectsNegativeArguments()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new RetryPolicy(-1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RetryPolicy(0, -1));
            using var session = new ClientScope("session");
            var recovery = new ClientRecovery(session, new RetryPolicy(0, 1000));
            Assert.AreEqual(RecoveryResult.Exhausted,
                await recovery.RecoverAsync(_ => Task.FromResult(RecoveryResult.Retry)));
            Assert.AreEqual(1, recovery.Attempts);
        }
    }
}
