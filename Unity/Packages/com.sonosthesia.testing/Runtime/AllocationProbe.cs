using System;
using Unity.Profiling;

namespace Sonosthesia.Testing
{
    /// <summary>
    /// Managed allocation, read from the profiler counter <c>GC Allocated In Frame</c>.
    /// <c>GC.GetAllocatedBytesForCurrentThread</c> returns 0 in this Editor whatever is allocated
    /// (Docs/ReactiveGeometry/Design.md §13.1), so a test that asserts on it cannot fail.
    /// <para>
    /// The counter sees every thread, and it starts again at each Editor frame: a measured window
    /// must stay within one frame, which a test that does not yield does. Create the delegate
    /// before the call, so that its own allocation is not counted.
    /// </para>
    /// </summary>
    public static class AllocationProbe
    {
        public const string Counter = "GC Allocated In Frame";

        /// <summary>Bytes allocated, on any thread, while <paramref name="action"/> runs.</summary>
        public static long AllocatedBytes(Action action)
        {
            using AllocationMeter meter = AllocationMeter.Start();
            action();
            return meter.Bytes;
        }

        /// <summary>
        /// The smallest of up to <paramref name="attempts"/> runs of a window that is safe to run
        /// more than once, stopping at the first that allocates nothing. The Editor allocates on
        /// its own threads now and then; code that allocates every time shows in every run.
        /// </summary>
        public static long SteadyAllocation(Action window, int attempts = 3)
        {
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < attempts && smallest > 0; attempt++)
                smallest = Math.Min(smallest, AllocatedBytes(window));
            return smallest;
        }
    }

    /// <summary>
    /// Counts the bytes allocated from <see cref="Start"/> on, for a window that cannot be a
    /// delegate: <c>using var meter = AllocationMeter.Start(); ...; long bytes = meter.Bytes;</c>.
    /// </summary>
    public readonly struct AllocationMeter : IDisposable
    {
        private readonly ProfilerRecorder _recorder;
        private readonly long _start;

        private AllocationMeter(ProfilerRecorder recorder)
        {
            _recorder = recorder;
            _start = recorder.CurrentValue;
        }

        public static AllocationMeter Start() =>
            new(ProfilerRecorder.StartNew(ProfilerCategory.Memory, AllocationProbe.Counter, 1));

        public long Bytes => _recorder.CurrentValue - _start;

        public void Dispose() => _recorder.Dispose();
    }
}
