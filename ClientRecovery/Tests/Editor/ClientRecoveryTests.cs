using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using NUnit.Framework;

namespace GGFramework.GGClient.Recovery.Tests
{
    public class ClientRecoveryTests
    {
        [Test]
        public async Task ConcurrentSignalsShareOneRestoration()
        {
            using var session = new ClientScope("session");
            var recovery = new ClientRecovery(session, new RetryPolicy(2, 0));
            var held = new TaskCompletionSource<RecoveryResult>();
            var first = recovery.RecoverAsync(_ => held.Task);
            Assert.AreSame(first, recovery.RecoverAsync(_ => throw new Exception()));
            held.SetResult(RecoveryResult.Restored);
            Assert.AreEqual(RecoveryResult.Restored, await first);
            Assert.AreEqual(1, recovery.Attempts);
        }

        [Test]
        public async Task RetriesOnlyTransientErrorsAndStopsAtLimit()
        {
            using var session = new ClientScope("session");
            var recovery = new ClientRecovery(session, new RetryPolicy(2, 0));
            Assert.AreEqual(RecoveryResult.Exhausted, await recovery.RecoverAsync(_ => Task.FromResult(RecoveryResult.Retry)));
            Assert.AreEqual(3, recovery.Attempts);
            Assert.AreEqual(RecoveryResult.LoginRequired, await recovery.RecoverAsync(_ => Task.FromResult(RecoveryResult.LoginRequired)));
            Assert.AreEqual(1, recovery.Attempts);
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task EndingSessionCancelsWaitAndIgnoresLateSuccess(bool delayed)
        {
            var session = new ClientScope("session");
            var recovery = new ClientRecovery(session, new RetryPolicy(2, 60000));
            var held = new TaskCompletionSource<RecoveryResult>();
            var pending = recovery.RecoverAsync(_ => delayed ? Task.FromResult(RecoveryResult.Retry) : held.Task);
            session.Dispose();
            held.TrySetResult(RecoveryResult.Restored);
            try { await pending; Assert.Fail(); } catch (OperationCanceledException) { }
            Assert.IsFalse(recovery.IsRecovering);
            Assert.AreEqual(1, recovery.Attempts);
        }
    }
}
