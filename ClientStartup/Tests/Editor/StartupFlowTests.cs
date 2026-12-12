using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GGFramework.GGClient.Startup;
using NUnit.Framework;

public class StartupFlowTests
{
    [Test]
    public async Task RunsStagesInOrderAndReportsProgress()
    {
        var order = new List<string>();
        var ready = new TaskCompletionSource<bool>();
        StartupContext context = default;
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Prepare", value => { context = value; order.Add("prepare"); return ready.Task; }),
            new StartupStage("Enter", _ => { order.Add("enter"); return Task.CompletedTask; })
        });

        var result = flow.RunAsync();
        Assert.That(flow.Current.Stage, Is.EqualTo("Prepare"));
        Assert.That(flow.Current.CompletedStages, Is.Zero);
        Assert.That(context.IsCurrent, Is.True);
        Assert.Throws<InvalidOperationException>(() => flow.RunAsync());

        ready.SetResult(true);
        var status = await result;
        Assert.That(order, Is.EqualTo(new[] { "prepare", "enter" }));
        Assert.That(status.State, Is.EqualTo(StartupState.Succeeded));
        Assert.That(status.CompletedStages, Is.EqualTo(2));
        Assert.That(context.IsCurrent, Is.False);
    }

    [Test]
    public async Task StageFailureStopsExecutionAndAllowsFullRetry()
    {
        int launches = 0;
        int enters = 0;
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Prepare", _ => ++launches == 1
                ? Task.FromException(new InvalidOperationException("Update failed"))
                : Task.CompletedTask),
            new StartupStage("Enter", _ => { enters++; return Task.CompletedTask; })
        });

        var first = await flow.RunAsync();
        Assert.That(first.State, Is.EqualTo(StartupState.Failed));
        Assert.That(first.Stage, Is.EqualTo("Prepare"));
        Assert.That(first.Error.Message, Is.EqualTo("Update failed"));
        Assert.That(enters, Is.Zero);
        Assert.That((await flow.RunAsync()).State, Is.EqualTo(StartupState.Succeeded));
        Assert.That(enters, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CancelledAttemptCannotPublishSuccessOrFailureOverRetry(bool failsLate)
    {
        var old = new TaskCompletionSource<bool>();
        var replacement = new TaskCompletionSource<bool>();
        var contexts = new List<StartupContext>();
        int enters = 0;
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Wait", context => { contexts.Add(context); return contexts.Count == 1 ? old.Task : replacement.Task; }),
            new StartupStage("Enter", _ => { enters++; return Task.CompletedTask; })
        });

        var first = flow.RunAsync();
        flow.Cancel();
        Assert.That(flow.Current.State, Is.EqualTo(StartupState.Cancelled));
        Assert.That(contexts[0].CancellationToken.IsCancellationRequested, Is.True);
        var second = flow.RunAsync();
        if (failsLate) old.SetException(new Exception("Late error")); else old.SetResult(true);
        Assert.That((await first).State, Is.EqualTo(StartupState.Cancelled));
        Assert.That(contexts[0].IsCurrent, Is.False);
        Assert.That(contexts[1].IsCurrent, Is.True);
        Assert.That(flow.Current.State, Is.EqualTo(StartupState.Running));
        Assert.That(enters, Is.Zero);
        replacement.SetResult(true);
        Assert.That((await second).State, Is.EqualTo(StartupState.Succeeded));
        Assert.That(enters, Is.EqualTo(1));
    }

    [Test]
    public async Task DisposeInvalidatesPendingAttempt()
    {
        var gate = new TaskCompletionSource<bool>();
        StartupContext context = default;
        var flow = new StartupFlow(new[] { new StartupStage("Wait", value => { context = value; return gate.Task; }) });
        var pending = flow.RunAsync();
        flow.Dispose();
        Assert.That(context.IsCurrent, Is.False);
        Assert.That(context.CancellationToken.IsCancellationRequested, Is.True);
        Assert.Throws<ObjectDisposedException>(() => flow.RunAsync());
        gate.SetResult(true);
        Assert.That((await pending).State, Is.EqualTo(StartupState.Cancelled));
    }
}
