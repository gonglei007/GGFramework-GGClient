using System;
using System.Collections.Generic;
using GGFramework.Core.Memory;
using UnityEngine;
using UnityEngine.Profiling;

namespace GGFramework.GGClient.Memory
{
    /// <summary>Owned by a single client session. Register and tick on the Unity main thread.</summary>
    public class BudgetGroup : IDisposable
    {
        readonly List<MemoryAccount> accounts = new List<MemoryAccount>();
        readonly Action<string> report;
        readonly string label;
        protected bool disposed, sampling;
        public IReadOnlyList<MemoryAccount> Accounts { get; }
        public long BudgetBytes { get; private set; }
        public long UsedBytes { get; private set; }
        public long PeakBytes { get; private set; }
        public long LastReleasedBytes { get; private set; }
        public MemoryPressure Pressure { get; private set; }

        public BudgetGroup(string label, long budget, Action<string> report = null)
        {
            this.label = label;
            SetBudget(budget);
            Accounts = accounts.AsReadOnly();
            this.report = report;
        }

        public void SetBudget(long bytes)
        {
            if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
            BudgetBytes = bytes;
        }

        public void Register(MemoryAccount account)
        {
            if (disposed || sampling) throw new InvalidOperationException();
            if (account == null) throw new ArgumentNullException(nameof(account));
            foreach (var current in accounts)
                if (current.Name == account.Name) throw new ArgumentException(account.Name);
            accounts.Add(account);
        }

        public bool Unregister(MemoryAccount account)
        {
            if (sampling) throw new InvalidOperationException();
            return accounts.Remove(account);
        }

        void Report(string message)
        {
            try { report?.Invoke(message); }
            catch (Exception) { ReportFailures++; }
        }
        public int ReportFailures { get; private set; }

        static long Add(long total, long value) => total > long.MaxValue - value ? long.MaxValue : total + value;

        long Total()
        {
            long total = 0;
            foreach (var a in accounts) total = Add(total, a.Usage.UsedBytes);
            return total;
        }

        public virtual void Sample(bool emergency = false)
        {
            if (sampling || disposed) return;
            sampling = true;
            try
            {
                foreach (var a in accounts)
                {
                    var previous = a.Pressure;
                    var error = a.Error;
                    a.Sample();
                    if (a.Error != null && error != a.Error) Report(a.Name + " 采样失败 " + a.Error);
                    if (previous != a.Pressure && a.Pressure != MemoryPressure.Normal)
                        Report($"{label} {a.Name} {a.Pressure} · {a.Usage.UsedBytes} / {a.BudgetBytes} B");
                }
                long before = Total();
                PeakBytes = Math.Max(PeakBytes, before);
                foreach (var a in accounts) a.ReduceTo(emergency ? 0 : a.BudgetBytes);
                // Registration order is reclaim priority. Re-read after each owner, since eviction is granular.
                long remaining = Total();
                if (!emergency && remaining > BudgetBytes)
                    foreach (var a in accounts)
                    {
                        a.ReduceTo(a.Usage.UsedBytes - (remaining - BudgetBytes));
                        remaining = Total();
                        if (remaining <= BudgetBytes) break;
                    }
                UsedBytes = remaining;
                LastReleasedBytes = Math.Max(0, before - remaining);
                var level = emergency ? MemoryPressure.Critical : Level(remaining);
                if (emergency || level != Pressure || LastReleasedBytes > 0)
                    Report($"{label} {level} · 账本回收 {LastReleasedBytes} B · 剩余 {remaining} B");
                Pressure = level;
            }
            finally { sampling = false; }
        }

        internal void Refresh()
        {
            long before = UsedBytes;
            foreach (var account in accounts) account.Sample();
            UsedBytes = Total();
            if (before > UsedBytes) LastReleasedBytes += before - UsedBytes;
            if (Pressure != MemoryPressure.Critical)
                Pressure = Level(UsedBytes);
        }

        MemoryPressure Level(long bytes) => bytes > BudgetBytes ? MemoryPressure.OverBudget :
            bytes > 0 && bytes >= BudgetBytes * 0.85 ? MemoryPressure.Warning : MemoryPressure.Normal;

        public virtual void Dispose()
        {
            if (disposed) return;
            disposed = true;
            accounts.Clear();
        }
    }

    public sealed class ClientMemoryMonitor : BudgetGroup
    {
        double next;
        bool updating;
        public long UnityBytes { get; private set; }
        public long ManagedBytes { get; private set; }
        public int LowMemoryEvents { get; private set; }
        public BudgetGroup Gpu { get; }
        public GraphicsTelemetry Graphics { get; } = new GraphicsTelemetry();
        // Optional process-wide guard. A zero threshold disables it (e.g. Editor overhead).
        public long DedicatedLimitBytes { get; set; }
        public bool DedicatedExceeded => DedicatedLimitBytes > 0 && Graphics.Dedicated > DedicatedLimitBytes;

        public static long DeviceBudget(int ramMiB) =>
            (ramMiB <= 4096 ? 64L : ramMiB <= 8192 ? 128L : 256L) << 20;
        public static long VideoBudget(int videoMiB) =>
            (videoMiB <= 2048 ? 64L : videoMiB <= 4096 ? 128L : 256L) << 20;

        public ClientMemoryMonitor(long budget, Action<string> report = null) : base("内存", budget, report)
        {
            Gpu = new BudgetGroup("GPU", VideoBudget(Graphics.DeviceMiB), report);
            Application.lowMemory += LowMemory;
        }

        public void Tick(double seconds)
        {
            if (seconds < next || disposed) return;
            next = seconds + 1;
            Sample();
        }

        void LowMemory()
        {
            LowMemoryEvents++;
            Sample(true);
        }

        public override void Sample(bool emergency = false)
        {
            if (disposed || updating) return;
            updating = true;
            try
            {
                UnityBytes = Profiler.GetTotalAllocatedMemoryLong();
                ManagedBytes = Profiler.GetMonoUsedSizeLong();
                Graphics.Sample();
                Gpu.Sample(emergency || DedicatedExceeded);
                base.Sample(emergency);
                // RAM trimming can also drop texture owners. Refresh without issuing more trims.
                if (LastReleasedBytes > 0) Gpu.Refresh();
            }
            finally { updating = false; }
        }

        public override void Dispose()
        {
            if (disposed) return;
            Application.lowMemory -= LowMemory;
            Gpu.Dispose();
            base.Dispose();
        }
    }
}
