using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GGFramework.GGClient.Startup;
using NUnit.Framework;

public class StartupHandoffTests
{
    private sealed class Lease : IDisposable
    {
        private readonly Action release;
        public int Releases { get; private set; }

        public Lease(Action release = null) => this.release = release;

        public void Dispose()
        {
            Releases++;
            release?.Invoke();
        }
    }

    [Test]
    public async Task SuccessReleasesTemporaryResourcesAndAllowsOneClaim()
    {
        var order = new List<string>();
        var temporary = new Lease(() => order.Add("temporary"));
        var first = new Lease(() => order.Add("first"));
        var second = new Lease(() => order.Add("second"));
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Prepare", context =>
            {
                Assert.That(context.TryOwn(first, transferOnSuccess: true), Is.True);
                context.TryOwn(temporary);
                context.TryOwn(second, transferOnSuccess: true);
                return Task.CompletedTask;
            })
        });

        var result = await flow.RunAsync();
        Assert.That(result.State, Is.EqualTo(StartupState.Succeeded));
        Assert.That(order, Is.EqualTo(new[] { "temporary" }));
        Assert.That(flow.TryTakeHandoff(result, out var handoff), Is.True);
        Assert.That(flow.TryTakeHandoff(result, out _), Is.False);
        flow.Dispose();
        Assert.That(first.Releases, Is.Zero);
        handoff.Dispose();
        handoff.Dispose();
        Assert.That(order, Is.EqualTo(new[] { "temporary", "second", "first" }));
    }

    [Test]
    public async Task InitializationFailureReleasesAllInReverseOrderAndKeepsOriginalError()
    {
        var order = new List<string>();
        var error = new InvalidOperationException("Initialization failed");
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Prepare", context =>
            {
                context.TryOwn(new Lease(() => order.Add("first")));
                context.TryOwn(new Lease(() => order.Add("second")), transferOnSuccess: true);
                return Task.CompletedTask;
            }),
            new StartupStage("Initialize", _ => Task.FromException(error))
        });

        var result = await flow.RunAsync();
        Assert.That(result.State, Is.EqualTo(StartupState.Failed));
        Assert.That(result.Stage, Is.EqualTo("Initialize"));
        Assert.That(result.Error, Is.SameAs(error));
        Assert.That(order, Is.EqualTo(new[] { "second", "first" }));
        Assert.That(flow.TryTakeHandoff(result, out _), Is.False);
    }

    [Test]
    public async Task CancelReleasesImmediatelyAndDisposesFreshLateResourceWithoutTouchingRetry()
    {
        var gate = new TaskCompletionSource<bool>();
        var late = new Lease();
        var old = new Lease();
        var replacement = new Lease();
        int launches = 0;
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Wait", async context =>
            {
                if (++launches == 1)
                {
                    context.TryOwn(old, transferOnSuccess: true);
                    await gate.Task;
                    Assert.That(context.TryOwn(late, transferOnSuccess: true), Is.False);
                }
                else context.TryOwn(replacement, transferOnSuccess: true);
            })
        });

        var pending = flow.RunAsync();
        flow.Cancel();
        Assert.That(old.Releases, Is.EqualTo(1));
        Assert.That(pending.IsCompleted, Is.False);
        var retry = await flow.RunAsync();
        gate.SetResult(true);
        var cancelled = await pending;
        Assert.That(cancelled.State, Is.EqualTo(StartupState.Cancelled));
        Assert.That(cancelled.Error, Is.Null);
        Assert.That(late.Releases, Is.EqualTo(1));
        Assert.That(replacement.Releases, Is.Zero);
        Assert.That(flow.TryTakeHandoff(cancelled, out _), Is.False);
        Assert.That(flow.TryTakeHandoff(retry, out var handoff), Is.True);
        handoff.Dispose();
        Assert.That(replacement.Releases, Is.EqualTo(1));
    }

    [Test]
    public async Task NewAttemptOrFlowDisposalReleasesUnclaimedHandoff()
    {
        var first = new Lease();
        var second = new Lease();
        int launches = 0;
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Prepare", context =>
            {
                context.TryOwn(++launches == 1 ? first : second, transferOnSuccess: true);
                return Task.CompletedTask;
            })
        });

        var old = await flow.RunAsync();
        var latest = await flow.RunAsync();
        Assert.That(flow.TryTakeHandoff(old, out _), Is.False);
        Assert.That(first.Releases, Is.EqualTo(1));
        Assert.That(second.Releases, Is.Zero);
        flow.Dispose();
        Assert.That(flow.TryTakeHandoff(latest, out _), Is.False);
        Assert.That(second.Releases, Is.EqualTo(1));
    }

    [Test]
    public async Task CleanupErrorsReleaseOtherResourcesAndPreventHandoff()
    {
        var retained = new Lease();
        var normal = new Lease();
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Prepare", context =>
            {
                context.TryOwn(retained, transferOnSuccess: true);
                context.TryOwn(normal);
                context.TryOwn(new Lease(() => throw new InvalidOperationException("Cleanup failed")));
                return Task.CompletedTask;
            })
        });

        var result = await flow.RunAsync();
        Assert.That(result.State, Is.EqualTo(StartupState.Failed));
        Assert.That(result.Stage, Is.EqualTo("Startup cleanup"));
        Assert.That(result.Error.Message, Is.EqualTo("Cleanup failed"));
        Assert.That(normal.Releases, Is.EqualTo(1));
        Assert.That(retained.Releases, Is.EqualTo(1));
        Assert.That(flow.TryTakeHandoff(result, out _), Is.False);
    }

    [Test]
    public async Task SynchronousCancellationCallbackStillWaitsForCleanup()
    {
        var gate = new TaskCompletionSource<bool>();
        var good = new Lease();
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Wait", async context =>
            {
                using var registration = context.CancellationToken.Register(() => gate.TrySetResult(true));
                context.TryOwn(good);
                context.TryOwn(new Lease(() => throw new InvalidOperationException("Cancellation cleanup failed")));
                await gate.Task;
            })
        });

        var pending = flow.RunAsync();
        flow.Cancel();
        var result = await pending;
        Assert.That(result.State, Is.EqualTo(StartupState.Cancelled));
        Assert.That(result.Error.Message, Is.EqualTo("Cancellation cleanup failed"));
        Assert.That(good.Releases, Is.EqualTo(1));
    }

    [Test]
    public async Task DuplicateRegistrationDoesNotReleaseTheSameResourceTwice()
    {
        var resource = new Lease();
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Prepare", context =>
            {
                context.TryOwn(resource);
                context.TryOwn(resource);
                return Task.CompletedTask;
            })
        });

        Assert.That((await flow.RunAsync()).State, Is.EqualTo(StartupState.Failed));
        Assert.That(resource.Releases, Is.EqualTo(1));
    }
}
