#Requires -Version 7.2
# Simulate Unity counters, graphics telemetry and lowMemory. Run in a fresh pwsh.
$ErrorActionPreference='Stop'
$files = "$PSScriptRoot/../../GGFramework-Core/Runtime/BudgetedResourceCache.cs",
         "$PSScriptRoot/../../GGFramework-Core/Memory~/MemoryAccount.cs",
         "$PSScriptRoot/../Memory~/MobileMemory.cs",
         "$PSScriptRoot/../Memory~/ClientMemoryMonitor.cs"
$code = @"
using System;
using GGFramework.Core;
using GGFramework.Core.Memory;
using GGFramework.GGClient.Memory;
namespace GGFramework.GGClient.Memory {
    public sealed class GraphicsTelemetry {
        public int DeviceMiB => 4096;
        public long? Dedicated { get; set; }
        internal void Sample() {}
    }
}
namespace UnityEngine {
    public static class Application {
        public static event Action lowMemory;
        public static void Raise() => lowMemory?.Invoke();
    }
}
namespace UnityEngine.Profiling {
    public static class Profiler {
        public static long GetTotalAllocatedMemoryLong() => 64;
        public static long GetMonoUsedSizeLong() => 8;
    }
}
public static class CheckMemory {
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }
    public static void Run() {
        var c = new BudgetedResourceCache<int,int>(100, _ => {});
        var m = new ClientMemoryMonitor(100);
        var a = MemoryAccount.Cache("assets", 50, () => c);
        m.Register(new MemoryAccount("broken", 1, () => throw new Exception()));
        m.Register(a);
        c.Add(1,1,25);
        c.Add(2,2,40,false);
        c.Add(3,3,20,false);
        m.Tick(0);
        Check(m.Accounts[0].Error != null && a.PeakBytes == 85 && a.Usage.UsedBytes == 45, "local trim and probe isolation");
        Check(m.UnityBytes == 64 && m.ManagedBytes == 8 && m.UsedBytes == 45, "independent counters");
        m.SetBudget(10);
        m.Tick(0.5);
        Check(c.Count == 2, "rate limit");
        m.Tick(1);
        Check(c.Count == 1 && m.Pressure == MemoryPressure.OverBudget && m.LastReleasedBytes == 20, "global trim preserves pins");
        c.Add(4,4,1,false);
        UnityEngine.Application.Raise();
        Check(c.Count == 1 && m.LowMemoryEvents == 1 && m.Pressure == MemoryPressure.Critical, "low memory");
        c.UnpinAll();
        a.SetBudget(0);
        m.Sample();
        Check(c.Count == 0 && m.PeakBytes == 85, "zero budget");
        m.Dispose();
        UnityEngine.Application.Raise();
        Check(m.LowMemoryEvents == 1 && m.Accounts.Count == 0, "unsubscribe");
        long cache = 80;
        bool idle = false;
        using var host = new ClientMemoryMonitor(50, _ => throw new Exception());
        var owner = MemoryAccount.Owned("owner", 50, () => 10, () => cache, () => idle, () => cache = 0);
        host.Register(owner);
        host.Sample(true);
        Check(cache == 80 && owner.Usage.PinnedBytes == 90 && host.ReportFailures > 0, "busy owner and failing logger");
        idle = true;
        owner.Sample();
        idle = false;
        owner.ReduceTo(0);
        Check(cache == 80 && owner.TrimCount == 0, "re-check ownership before release");
        idle = true;
        host.Sample();
        Check(cache == 0 && owner.ReleasedBytes == 80 && owner.TrimCount == 1 && host.UsedBytes == 10, "idle scope auto trim");
        Check(host.Unregister(owner) && !host.Unregister(owner), "scope unregister");
        var bad = new MemoryAccount("broken trim", 0, () => new MemoryUsage(0, cache), _ => {
            cache = 0;
            throw new Exception();
        });
        cache = 99;
        host.Register(bad);
        host.Sample();
        Check(bad.Error != null && host.UsedBytes == 0, "resample after partial release failure");
        Check(ClientMemoryMonitor.DeviceBudget(0) == (64L << 20) &&
            ClientMemoryMonitor.DeviceBudget(4097) == (128L << 20) &&
            ClientMemoryMonitor.DeviceBudget(8193) == (256L << 20), "device tiers");
        var textures = new BudgetedResourceCache<int,int>(100, _ => {});
        host.Gpu.Register(MemoryAccount.Cache("targets", 90, () => textures));
        host.Gpu.SetBudget(50);
        textures.Add(0,0,20);
        textures.Add(1,1,55,false);
        textures.Add(2,2,24,false);
        host.Sample();
        Check(host.Gpu.PeakBytes == 99 && host.Gpu.UsedBytes == 44 && host.Gpu.LastReleasedBytes == 55,
            "independent graphics budget");
        host.DedicatedLimitBytes = 80;
        host.Sample();
        Check(host.Gpu.UsedBytes == 44 && !host.DedicatedExceeded, "unavailable GPU signal");
        host.Graphics.Dedicated = 81;
        host.Sample();
        Check(host.Gpu.UsedBytes == 20 && host.Gpu.Pressure == MemoryPressure.Critical, "process GPU pressure");
        host.Graphics.Dedicated = 10;
        textures.Add(3,3,10,false);
        UnityEngine.Application.Raise();
        Check(host.Gpu.UsedBytes == 20 && textures.PinnedBytes == 20, "system event trims both domains");
        MobileReading reading = new MobileReading(900, 120, 60);
        var unified = new UnifiedMemory(100, 40);
        bool offline = false;
        using var mobile = new ClientMemoryMonitor(100, null, unified,
            () => offline ? throw new Exception() : reading);
        var ram = new BudgetedResourceCache<int,int>(100, _ => {});
        var gpu = new BudgetedResourceCache<int,int>(100, _ => {});
        mobile.Register(MemoryAccount.Cache("ram", 100, () => ram));
        mobile.Gpu.Register(MemoryAccount.Cache("gpu", 100, () => gpu));
        ram.Add(1,1,10); gpu.Add(1,1,10);
        ram.Add(2,2,40,false); gpu.Add(2,2,30,false);
        mobile.Sample();
        Check(mobile.BudgetBytes == 60 && mobile.Gpu.BudgetBytes == 40 &&
            mobile.UsedBytes == 50 && mobile.Gpu.UsedBytes == 40 &&
            unified.Reading.Process == 900 && unified.Reading.Graphics == 120, "unified shares and independent measurements");
        reading = new MobileReading(901, 110, 39);
        mobile.Sample();
        Check(unified.Pressure == MemoryPressure.Warning && mobile.EffectiveBudgetBytes == 30 &&
            mobile.Gpu.EffectiveBudgetBytes == 20 && ram.Count == 1 && gpu.Count == 1, "joint warning trim");
        reading = new MobileReading(null, null, 40);
        mobile.Sample();
        Check(unified.Pressure == MemoryPressure.Warning, "headroom hysteresis");
        reading = new MobileReading(null, null, 50);
        mobile.Sample();
        Check(unified.Pressure == MemoryPressure.Normal && mobile.EffectiveBudgetBytes == 60 &&
            mobile.Gpu.EffectiveBudgetBytes == 40, "recovery restores shares");
        ram.Add(2,2,10,false); gpu.Add(2,2,10,false);
        unified.GraphicsLimitBytes = 100;
        reading = new MobileReading(700, 101, null);
        mobile.Sample();
        Check(gpu.Count == 1 && ram.Count == 2 && unified.GraphicsExceeded, "graphics guard does not evict RAM");
        gpu.Add(2,2,10,false);
        reading = new MobileReading(null, null, 10);
        mobile.Sample();
        Check(unified.Pressure == MemoryPressure.Critical && ram.Count == 1 && gpu.Count == 1, "critical app headroom");
        reading = new MobileReading(null, null, 100, true);
        mobile.Sample();
        Check(unified.Pressure == MemoryPressure.Critical, "Android low flag overrides headroom");
        offline = true;
        mobile.Sample();
        Check(unified.Pressure == MemoryPressure.Normal && !unified.GraphicsExceeded &&
            unified.PeakProcess == 901 && unified.PeakGraphics == 120, "failed probe clears stale signals and keeps peaks");
        mobile.SetBudget(200); mobile.Gpu.SetBudget(200);
        mobile.Sample();
        Check(mobile.EffectiveBudgetBytes + mobile.Gpu.EffectiveBudgetBytes == 100, "cannot oversubscribe unified cap");
        ram.Add(2,2,10,false); gpu.Add(2,2,10,false);
        UnityEngine.Application.Raise();
        Check(unified.Pressure == MemoryPressure.Critical && ram.Count == 1 && gpu.Count == 1,
            "system event without mobile counters");
    }
}
"@
foreach ($file in $files) {
    $source = Get-Content $file -Raw
    $code = $source.Substring(0,$source.IndexOf('namespace ')) + $code + $source.Substring($source.IndexOf('namespace '))
}
Add-Type -TypeDefinition $code -CompilerOptions '/nowarn:0105'
[CheckMemory]::Run()
