using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

namespace GGFramework.GGClient.Memory
{
    // Process-wide counters include unmanaged graphics allocations outside our accounts.
    public sealed class GraphicsTelemetry
    {
        public long? DriverEstimate { get; private set; }
        public long? Dedicated { get; private set; }
        public long? Shared { get; private set; }
        public long PeakDedicated { get; private set; }
        public long PeakShared { get; private set; }
        public bool Available => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
        public int DeviceMiB => Available ? Math.Max(0, SystemInfo.graphicsMemorySize) : 0;

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        Task<(long? dedicated, long? shared)> pending;
        double next;
#endif

        internal void Sample()
        {
            if (!Available) { DriverEstimate = Dedicated = Shared = null; return; }
            long driver = Profiler.GetAllocatedMemoryForGraphicsDriver();
            DriverEstimate = driver > 0 ? driver : (long?)null;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            double now = Time.realtimeSinceStartupAsDouble;
            if (pending != null && pending.IsCompleted)
            {
                var values = pending.GetAwaiter().GetResult();
                pending = null;
                Dedicated = values.dedicated;
                Shared = values.shared;
                PeakDedicated = Math.Max(PeakDedicated, Dedicated ?? 0);
                PeakShared = Math.Max(PeakShared, Shared ?? 0);
            }
            if (pending == null && now >= next)
            {
                next = now + 2;
                // PDH can block during provider discovery. Never query on the frame thread.
                pending = Task.Run(WindowsGpuCounters.Read);
            }
#endif
        }
    }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    internal static class WindowsGpuCounters
    {
        const string Library = "pdh.dll";
        const uint Large = 0x400, MoreData = 0x800007D2;
        [DllImport(Library, ExactSpelling = true)]
        static extern uint PdhOpenQueryW(IntPtr source, UIntPtr user, out IntPtr query);
        [DllImport(Library, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint PdhAddEnglishCounterW(IntPtr query, string path, UIntPtr user, out IntPtr counter);
        [DllImport(Library)] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport(Library)] static extern uint PdhCloseQuery(IntPtr query);
        [DllImport(Library, ExactSpelling = true)]
        static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format,
            ref uint bytes, out uint count, IntPtr items);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();

        [StructLayout(LayoutKind.Sequential)]
        struct Item
        {
            public IntPtr Name;
            public uint Status;
            public long Value;
        }

        internal static (long? dedicated, long? shared) Read()
        {
            IntPtr query = IntPtr.Zero;
            try
            {
                if (IntPtr.Size != 8 || PdhOpenQueryW(IntPtr.Zero, UIntPtr.Zero, out query) != 0) return default;
                const string prefix = @"\GPU Process Memory(*)\";
                bool hasDedicated = PdhAddEnglishCounterW(query, prefix + "Dedicated Usage", UIntPtr.Zero, out var d) == 0;
                bool hasShared = PdhAddEnglishCounterW(query, prefix + "Shared Usage", UIntPtr.Zero, out var s) == 0;
                if (PdhCollectQueryData(query) != 0) return default;
                string pid = "pid_" + GetCurrentProcessId() + "_";
                return (hasDedicated ? Sum(d, pid) : null, hasShared ? Sum(s, pid) : null);
            }
            catch (Exception) { return default; }
            finally { if (query != IntPtr.Zero) PdhCloseQuery(query); }
        }

        static long? Sum(IntPtr counter, string pid)
        {
            uint bytes = 0;
            if (PdhGetFormattedCounterArrayW(counter, Large, ref bytes, out _, IntPtr.Zero) != MoreData ||
                bytes == 0 || bytes > 16 * 1024 * 1024) return null;
            int capacity = (int)bytes;
            IntPtr buffer = Marshal.AllocHGlobal(capacity);
            try
            {
                int stride = Marshal.SizeOf<Item>();
                if (PdhGetFormattedCounterArrayW(counter, Large, ref bytes, out uint count, buffer) != 0 ||
                    count > capacity / stride) return null;
                long? sum = null;
                for (int i = 0; i < count; i++)
                {
                    var item = Marshal.PtrToStructure<Item>(IntPtr.Add(buffer, i * stride));
                    if (item.Status > 1 || item.Value < 0 || item.Name == IntPtr.Zero) continue;
                    if (Marshal.PtrToStringUni(item.Name).StartsWith(pid, StringComparison.OrdinalIgnoreCase))
                        sum = checked((sum ?? 0) + item.Value);
                }
                return sum;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }
#endif
}
