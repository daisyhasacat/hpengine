// NOT ORIGINAL (tvOS port): the run log's memory figures. tvOS ends an app that uses more than its share of the memory.
#if TVOS
using System.Runtime.InteropServices;

namespace HPEngine
{
    static class TvosMemory
    {
        [DllImport("libSystem.dylib")] static extern nuint os_proc_available_memory();

        // A line at start, then whenever the managed memory has grown by 64 MB since the last line.
        public static void Watch() => new Thread(() =>
        {
            const long mb = 1 << 20;
            long logged = -64 * mb;
            while (true)
            {
                var gc = GC.GetGCMemoryInfo();
                if (gc.TotalCommittedBytes >= logged + 64 * mb)
                {
                    logged = gc.TotalCommittedBytes;
                    Console.WriteLine($"[Memory] managed {GC.GetTotalMemory(false) / mb} MB, committed {logged / mb} MB, limit {gc.TotalAvailableMemoryBytes / mb} MB; tvOS allows {(long)os_proc_available_memory() / mb} MB more");
                }
                Thread.Sleep(100);
            }
        }) { IsBackground = true, Name = "TvosMemory" }.Start();
    }
}
#endif
