using System;
using System.Collections.Generic;
using GGFramework.Core.Memory;
using UnityEngine;
using UnityEngine.Profiling;

namespace GGFramework.GGClient.Memory
{
    /// <summary>Owned by a single client session. Register and tick on the Unity main thread.</summary>
    public sealed class ClientMemoryMonitor : IDisposable
    {
        readonly List<MemoryAccount> accounts = new List<MemoryAccount>();
        readonly Action<string> report;
        double next;
        bool disposed, sampling;
        public IReadOnlyList<MemoryAccount> Accounts { get; }
        public long BudgetBytes { get; private set; }
        public long UsedBytes { get; private set; }
        public long PeakBytes { get; private set; }
        public long UnityBytes { get; private set; }
        public long ManagedBytes { get; private set; }
        public long LastReleasedBytes { get; private set; }
        public int LowMemoryEvents { get; private set; }
        public MemoryPressure Pressure { get; private set; }

        public static long DeviceBudget(int ramMiB) =>
            (ramMiB <= 4096 ? 64L : ramMiB <= 8192 ? 128L : 256L) << 20;

        public ClientMemoryMonitor(long budget, Action<string> report = null)
        {
            SetBudget(budget);
            Accounts = accounts.AsReadOnly();
            this.report = report;
            Application.lowMemory += LowMemory;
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

        public void Tick(double seconds)
        {
            if (seconds < next || disposed) return;
            next = seconds + 1;
            Sample();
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

        void LowMemory()
        {
            LowMemoryEvents++;
            Sample(true);
        }

        static long Add(long total, long value) => total > long.MaxValue - value ? long.MaxValue : total + value;

        long Total()
        {
            long total = 0;
            foreach (var a in accounts) total = Add(total, a.Usage.UsedBytes);
            return total;
        }

        public void Sample(bool emergency = false)
        {
            if (sampling || disposed) return;
            sampling = true;
            try
            {
                UnityBytes = Profiler.GetTotalAllocatedMemoryLong();
                ManagedBytes = Profiler.GetMonoUsedSizeLong();
                foreach (var a in accounts)
                {
                    var previous = a.Pressure;
                    var error = a.Error;
                    a.Sample();
                    if (a.Error != null && error != a.Error) Report(a.Name + " 采样失败 " + a.Error);
                    if (previous != a.Pressure && a.Pressure != MemoryPressure.Normal)
                        Report($"{a.Name} {a.Pressure} · {a.Usage.UsedBytes} / {a.BudgetBytes} B");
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
                var level = emergency ? MemoryPressure.Critical :
                    remaining > BudgetBytes ? MemoryPressure.OverBudget :
                    remaining > 0 && remaining >= BudgetBytes * 0.85 ? MemoryPressure.Warning : MemoryPressure.Normal;
                if (emergency || level != Pressure || LastReleasedBytes > 0)
                    Report($"内存 {level} · 账本回收 {LastReleasedBytes} B · 剩余 {remaining} B");
                Pressure = level;
            }
            finally { sampling = false; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Application.lowMemory -= LowMemory;
            accounts.Clear();
        }
    }
}
