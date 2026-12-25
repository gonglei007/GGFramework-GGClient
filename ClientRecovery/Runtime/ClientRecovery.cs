using System;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;

namespace GGFramework.GGClient.Recovery
{
    public enum RecoveryResult { Restored, Retry, LoginRequired, Exhausted }

    public sealed class RetryPolicy
    {
        public int MaxRetries { get; }
        public int DelayMilliseconds { get; }

        public RetryPolicy(int maxRetries, int delayMilliseconds)
        {
            if (maxRetries < 0) throw new ArgumentOutOfRangeException(nameof(maxRetries));
            if (delayMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(delayMilliseconds));
            MaxRetries = maxRetries;
            DelayMilliseconds = delayMilliseconds;
        }

        public bool CanRetry(int retries) => retries >= 0 && retries < MaxRetries;
    }

    /// <summary>One coordinator per session and recovery operation. Concurrent callers join the same attempt.</summary>
    public sealed class ClientRecovery
    {
        private readonly IClientContext session;
        private readonly RetryPolicy policy;
        private Task<RecoveryResult> pending;

        public int Attempts { get; private set; }
        public bool IsRecovering => pending != null && session.IsCurrent;

        public ClientRecovery(ClientScope session, RetryPolicy policy) : this((IClientContext)session, policy) { }

        public ClientRecovery(IClientContext session, RetryPolicy policy)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.policy = policy ?? throw new ArgumentNullException(nameof(policy));
        }

        public Task<RecoveryResult> RecoverAsync(Func<CancellationToken, Task<RecoveryResult>> restore)
        {
            if (restore == null) throw new ArgumentNullException(nameof(restore));
            if (!session.IsCurrent) return Task.FromCanceled<RecoveryResult>(new CancellationToken(true));
            if (pending != null) return pending;
            var completion = new TaskCompletionSource<RecoveryResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending = completion.Task;
            _ = RunAsync(restore, completion);
            return completion.Task;
        }

        private async Task RunAsync(Func<CancellationToken, Task<RecoveryResult>> restore,
            TaskCompletionSource<RecoveryResult> completion)
        {
            var cancellation = session.Cancellation;
            using var registration = cancellation.Register(() => completion.TrySetCanceled());
            try
            {
                Attempts = 0;
                while (true)
                {
                    if (!session.IsCurrent) throw new OperationCanceledException(cancellation);
                    Attempts++;
                    var result = await restore(cancellation);
                    // Generation invalidation precedes cancellation during reverse parent cleanup.
                    if (!session.IsCurrent) throw new OperationCanceledException(cancellation);
                    if (result != RecoveryResult.Retry || !policy.CanRetry(Attempts - 1))
                    {
                        completion.TrySetResult(result == RecoveryResult.Retry ? RecoveryResult.Exhausted : result);
                        return;
                    }
                    await Task.Delay(policy.DelayMilliseconds, cancellation);
                }
            }
            catch (OperationCanceledException) { completion.TrySetCanceled(); }
            catch (Exception error) { completion.TrySetException(error); }
            finally { pending = null; }
        }
    }
}
