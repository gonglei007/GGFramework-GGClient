using System;
using GGFramework.Core.Memory;
using GGFramework.GGClient.Runtime;

namespace GGFramework.MemoryIntegration
{
    public static class GGClientMemory
    {
        public static MemoryAccount Runtime(long budget, GameClient client, System.Collections.Generic.List<string> logs)
        {
            long LogBytes()
            {
                long sum = 0;
                foreach (var line in logs) sum += MemoryUsage.Text(line);
                return sum;
            }
            long Modules() => logs.Capacity * (long)IntPtr.Size + MemoryUsage.Text(client.StartingModule);
            return new MemoryAccount("GGClient", budget, () => new MemoryUsage(Modules(), LogBytes()), target =>
            {
                long bytes = Modules() + LogBytes();
                while (bytes > target && logs.Count > 0)
                {
                    int last = logs.Count - 1;
                    bytes -= MemoryUsage.Text(logs[last]);
                    logs.RemoveAt(last);
                }
            }, MemoryBasis.Payload);
        }
    }
}
