using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using NUnit.Framework;
#if HAS_FLOW && HAS_RECOVERY
using GGFramework.GGClient.Flow;
using GGFramework.GGClient.Recovery;
#endif
#if HAS_STARTUP
using GGFramework.GGClient.Startup;
#endif

// These tests live outside the UPM packages so optional modules never become test dependencies.
public class ClientIntegrationTests
{
#if HAS_FLOW && HAS_RECOVERY
    [Test]
    public async Task AccountSwitchCancelsSceneAndRecoveryTogether()
    {
        using var client = new GameClient();
        await client.StartAsync();
        var old = client.Session;
        var flow = new ClientFlow<string>(old);
        var recovery = new ClientRecovery(old, new RetryPolicy(1, 0));
        var scene = new TaskCompletionSource<string>();
        var response = new TaskCompletionSource<RecoveryResult>();
        var load = flow.SwitchAsync("level", _ => scene.Task);
        var restore = recovery.RecoverAsync(_ => response.Task);
        client.ReplaceSession();
        var fresh = new ClientFlow<string>(client.Session);
        await fresh.SwitchAsync("home", _ => Task.FromResult("new"));
        Assert.IsTrue(restore.IsCanceled);
        scene.SetResult("old");
        response.SetResult(RecoveryResult.Restored);
        try { await load; Assert.Fail("Stale scene committed."); }
        catch (OperationCanceledException) { }
        Assert.IsTrue(restore.IsCanceled);
        Assert.IsNull(flow.CurrentName);
        Assert.AreEqual("new", fresh.Current);
        Assert.IsTrue(client.Root.IsCurrent && client.Session.IsCurrent);
    }

    [Test]
    public async Task InlineResultsDuringParentCleanupCannotPublish()
    {
        using var client = new GameClient();
        await client.StartAsync();
        var flow = new ClientFlow<int>(client.Session);
        var recovery = new ClientRecovery(client.Session, new RetryPolicy(1, 0));
        var scene = new TaskCompletionSource<int>();
        var response = new TaskCompletionSource<RecoveryResult>();
        var load = flow.SwitchAsync("level", _ => scene.Task);
        var restore = recovery.RecoverAsync(_ => response.Task);
        // The root is already invalid, but the children's cancellation callbacks have not run.
        client.Root.Defer("late results", () =>
        {
            scene.SetResult(1);
            response.SetResult(RecoveryResult.Restored);
        });
        client.Stop();
        try { await Task.WhenAll(load, restore); }
        catch (OperationCanceledException) { }
        Assert.IsTrue(load.IsCanceled && restore.IsCanceled, $"Scene {load.Status}, recovery {restore.Status}");
    }
#endif

#if HAS_STARTUP
    private sealed class Lease : IDisposable
    {
        public int Releases;
        public void Dispose() => Releases++;
    }

    [Test]
    public async Task DisposingStartupKeepsTransferredLeaseUntilAccountExit()
    {
        using var client = new GameClient();
        await client.StartAsync();
        var lease = new Lease();
        using (var startup = new StartupFlow(new[]
        {
            new StartupStage("prepare", context =>
            {
                Assert.IsTrue(context.TryOwn(lease, transferOnSuccess: true));
                return Task.CompletedTask;
            })
        }))
        {
            var result = await startup.RunAsync();
            Assert.IsTrue(startup.TryTakeHandoff(result, out var handoff));
            client.Session.Own(handoff);
            Assert.IsFalse(startup.TryTakeHandoff(result, out _));
        }
        Assert.AreEqual(0, lease.Releases);
        client.ReplaceSession();
        Assert.AreEqual(1, lease.Releases);
        client.Stop();
        Assert.AreEqual(1, lease.Releases);
    }
#endif
}
