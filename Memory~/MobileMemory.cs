using System;
using GGFramework.Core.Memory;
using UnityEngine;

namespace GGFramework.GGClient.Memory
{
    // Android headroom is system-wide above the low-memory threshold. iOS reports app headroom.
    // Graphics is a separate diagnostic view of shared memory, never added to process usage.
    public readonly struct MobileReading
    {
        public readonly long? Process, Graphics, Headroom;
        public readonly bool Low;

        public MobileReading(long? process, long? graphics, long? headroom, bool low = false)
        {
            Process = process >= 0 ? process : null;
            Graphics = graphics >= 0 ? graphics : null;
            Headroom = headroom >= 0 ? headroom : null;
            Low = low;
        }
    }

    public sealed class UnifiedMemory
    {
        public long BudgetBytes { get; }
        public long ReserveBytes { get; }
        public long GpuBytes => BudgetBytes * 2 / 5;
        public long CpuBytes => BudgetBytes - GpuBytes;
        public MobileReading Reading { get; private set; }
        public MemoryPressure Pressure { get; private set; }
        public long PeakProcess { get; private set; }
        public long PeakGraphics { get; private set; }
        public long GraphicsLimitBytes { get; set; }
        public bool GraphicsExceeded => GraphicsLimitBytes > 0 && Reading.Graphics > GraphicsLimitBytes;

        public UnifiedMemory(long budget, long reserve)
        {
            if (budget < 2 || reserve < 4 || budget > long.MaxValue / 4 || reserve > long.MaxValue / 4)
                throw new ArgumentOutOfRangeException();
            BudgetBytes = budget;
            ReserveBytes = reserve;
        }

        internal void Update(MobileReading value, bool emergency)
        {
            Reading = value;
            PeakProcess = Math.Max(PeakProcess, value.Process ?? 0);
            PeakGraphics = Math.Max(PeakGraphics, value.Graphics ?? 0);
            // Recover through a warning band to avoid cycling around the reserve threshold.
            if (emergency || value.Low || value.Headroom <= ReserveBytes / 4)
                Pressure = MemoryPressure.Critical;
            else if (value.Headroom < ReserveBytes ||
                (Pressure != MemoryPressure.Normal && value.Headroom < ReserveBytes + ReserveBytes / 4))
                Pressure = MemoryPressure.Warning;
            else Pressure = MemoryPressure.Normal;
        }

        internal long Limit(long configured, long share)
        {
            long limit = Math.Min(configured, share);
            return Pressure == MemoryPressure.Warning ? limit / 2 : limit;
        }
    }

    internal sealed class MobileProbe
    {
        public static string Platform
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return "Android";
#elif UNITY_IOS && !UNITY_EDITOR
                return "iOS";
#else
                return null;
#endif
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        System.Threading.Tasks.Task<MobileReading> pending;
        MobileReading cached;
        double next, expires;

        static MobileReading Android()
        {
            if (AndroidJNI.AttachCurrentThread() != 0) return default;
            try
            {
                long? process = null, graphics = null, headroom = null;
                bool low = false;
                try
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    using var manager = activity.Call<AndroidJavaObject>("getSystemService", "activity");
                    using var info = new AndroidJavaObject("android.app.ActivityManager$MemoryInfo");
                    manager.Call("getMemoryInfo", info);
                    low = info.Get<bool>("lowMemory");
                    headroom = Math.Max(0, info.Get<long>("availMem") - info.Get<long>("threshold"));
                }
                catch (Exception) { } // Activity can be absent during transitions.
                try
                {
                    using var debug = new AndroidJavaClass("android.os.Debug");
                    using var info = new AndroidJavaObject("android.os.Debug$MemoryInfo");
                    debug.CallStatic("getMemoryInfo", info);
                    process = info.Call<int>("getTotalPss") * 1024L;
                    string kb = info.Call<string>("getMemoryStat", "summary.graphics");
                    if (long.TryParse(kb, out var size) && size >= 0 && size <= long.MaxValue / 1024)
                        graphics = size * 1024;
                }
                catch (Exception) { } // Some devices omit graphics attribution.
                return new MobileReading(process, graphics, headroom, low);
            }
            finally { AndroidJNI.DetachCurrentThread(); }
        }
#elif UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void GGReadMobileMemory(out long footprint, out long graphics, out long available);
#endif
        public MobileReading Read()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            double now = Time.realtimeSinceStartupAsDouble;
            if (pending != null && pending.IsCompleted)
            {
                try { cached = pending.GetAwaiter().GetResult(); }
                catch (Exception) { cached = default; }
                pending = null;
            }
            if (now > expires) cached = default;
            if (pending == null && now >= next)
            {
                next = now + 3;
                expires = now + 7;
                pending = System.Threading.Tasks.Task.Factory.StartNew(Android,
                    System.Threading.CancellationToken.None, System.Threading.Tasks.TaskCreationOptions.LongRunning,
                    System.Threading.Tasks.TaskScheduler.Default);
            }
            return cached;
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                GGReadMobileMemory(out long process, out long gpu, out long available);
                return new MobileReading(process, gpu, available);
            }
            catch (EntryPointNotFoundException) { return default; }
#else
            return default;
#endif
        }
    }
}
