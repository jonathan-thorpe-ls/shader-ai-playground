using System;
using Unity.Profiling;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// Allocation for the layout's measurements: the profiler counter <c>GC Allocated In Frame</c>
    /// read before and after, within one Editor frame. The technique of <c>ChannelsProbe</c> in
    /// the channels tests and of procgeo's <c>PerformanceProbe</c>, copied and not referenced:
    /// <c>GC.GetAllocatedBytesForCurrentThread</c> returns 0 in this Editor whatever is allocated
    /// (found again at Phase 2 M13: S3's first report of 0 bytes came from it). The counter sees
    /// every thread, so a window is measured more than once and the smallest kept.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LayoutProbe
    {
        public const string Category = "InstrumentPerformance";

        public static long AllocatedBytes(Action action)
        {
            using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            long start = recorder.CurrentValue;
            action();
            return recorder.CurrentValue - start;
        }

        /// <summary>The smallest of up to <paramref name="attempts"/> runs of a window that can run more than once.</summary>
        public static long SteadyAllocation(Action window, int attempts = 3)
        {
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < attempts && smallest > 0; attempt++)
                smallest = Math.Min(smallest, AllocatedBytes(window));
            return smallest;
        }
    }
}
