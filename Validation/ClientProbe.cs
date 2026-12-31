using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using UnityEngine;
#if HAS_FLOW
using GGFramework.GGClient.Flow;
#endif
#if HAS_RECOVERY
using GGFramework.GGClient.Recovery;
#endif
#if HAS_STARTUP
using GGFramework.GGClient.Startup;
#endif

public sealed class ClientProbe : MonoBehaviour
{
    private sealed class Lease : IDisposable
    {
        public int Calls;
        public void Dispose() => Calls++;
    }

    public static async Task<List<string>> Check()
    {
        var results = new List<string>();
        void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            results.Add("PASS " + name);
        }

        int releases = 0;
        using var client = new GameClient().Use("service", scope =>
        {
            scope.Defer("release", () => releases++);
            return Task.CompletedTask;
        });
        await client.StartAsync();
        Require(client.State == ClientState.Running && client.StartedCount == 1, "start");
        client.Suspend();
        Require(client.State == ClientState.Suspended, "suspend");
        client.Resume();
        Require(client.State == ClientState.Running, "resume");
#if LEGACY_API
        var old = client.Session;
#else
        var old = client.SessionContext;
#endif
        var lease = old.Own(new Lease());

#if HAS_STARTUP
        var retained = new Lease();
        using (var startup = new StartupFlow(new[]
        {
            new StartupStage("prepare", context =>
            {
                context.TryOwn(retained, transferOnSuccess: true);
                return Task.CompletedTask;
            })
        }))
        {
            var result = await startup.RunAsync();
            if (!startup.TryTakeHandoff(result, out var handoff)) throw new Exception("Missing handoff");
            old.Own(handoff);
            Require(!startup.TryTakeHandoff(result, out _), "one-time handoff");
        }
        Require(retained.Calls == 0, "handoff survives startup disposal");
#endif
#if HAS_FLOW
        var flow = new ClientFlow<int>(old);
        await flow.SwitchAsync("home", _ => Task.FromResult(1));
        var partial = new Lease();
        try
        {
            await flow.SwitchAsync("bad", stage =>
            {
#if LEGACY_API
                stage.Scope.Own(partial);
#else
                stage.Context.Own(partial);
#endif
                throw new FormatException();
            });
        }
        catch (FormatException) { }
        Require(flow.Current == 1 && partial.Calls == 1, "failed scene rollback");
        await flow.SwitchAsync("level", stage => Task.FromResult(stage.Previous + 1));
        Require(flow.Current == 2 && flow.CurrentName == "level", "scene commit");
#endif
#if HAS_RECOVERY
        var recovery = new ClientRecovery(old, new RetryPolicy(1, 0));
        int attempts = 0;
        var restored = await recovery.RecoverAsync(_ => Task.FromResult(
            ++attempts == 1 ? RecoveryResult.Retry : RecoveryResult.Restored));
        Require(restored == RecoveryResult.Restored && attempts == 2, "transient retry");
        var login = await recovery.RecoverAsync(_ => Task.FromResult(RecoveryResult.LoginRequired));
        Require(login == RecoveryResult.LoginRequired && recovery.Attempts == 1, "login without retry");
#endif
        client.ReplaceSession();
#if LEGACY_API
        var fresh = client.Session;
#else
        var fresh = client.SessionContext;
#endif
        Require(!old.IsCurrent && fresh.IsCurrent && lease.Calls == 1 && releases == 0, "account switch");
#if HAS_STARTUP
        Require(retained.Calls == 1, "session releases handoff once");
#endif
#if HAS_FLOW
        Require(flow.CurrentName == null, "old scene retired");
#endif
#if HAS_RECOVERY
        Require(recovery.RecoverAsync(_ => Task.FromResult(RecoveryResult.Restored)).IsCanceled, "old recovery rejected");
#endif
        await client.RestartAsync();
        Require(releases == 1 && client.State == ClientState.Running, "restart");
        client.Stop();
        client.Stop();
        Require(releases == 2 && lease.Calls == 1, "idempotent shutdown");
        return results;
    }

    private async void Start()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            var rows = await Check();
            File.WriteAllLines(args[Array.IndexOf(args, "--report") + 1], rows);
            Application.Quit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            Application.Quit(1);
        }
    }
}
