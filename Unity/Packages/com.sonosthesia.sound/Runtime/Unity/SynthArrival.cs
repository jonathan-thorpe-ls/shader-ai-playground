// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.4, M7).

using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine.InputSystem.LowLevel;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// Arrival times as Profiler timestamps, the clock the direct path maps to engine frames
    /// (phase 3 plan §5.4). An input that knows when it happened passes that time; one that does
    /// not passes 0, which means "now".
    /// </summary>
    public static class SynthArrival
    {
        /// <summary>An arrival further back than this is taken as this far back: the event is then simply late.</summary>
        public const double MaxAgeSeconds = 0.25;

        public static long Now => ProfilerUnsafeUtility.Timestamp;

        public static double TicksPerSecond
        {
            get
            {
                var ratio = ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
                return 1e9 * ratio.Denominator / ratio.Numerator;
            }
        }

        /// <summary>The timestamp <paramref name="seconds"/> before now, clamped to 0..<see cref="MaxAgeSeconds"/>.</summary>
        public static long SecondsAgo(double seconds)
        {
            if (!(seconds > 0)) return Now;
            if (seconds > MaxAgeSeconds) seconds = MaxAgeSeconds;
            return Now - (long)(seconds * TicksPerSecond);
        }

        /// <summary>An Input System time (<c>InputEvent.time</c>, <c>InputDevice.lastUpdateTime</c>) as a timestamp.</summary>
        public static long FromInputSystemTime(double time) => time > 0 ? SecondsAgo(InputState.currentTime - time) : Now;

        /// <summary>
        /// An Input System time of an event handled in this frame (a device's <c>lastUpdateTime</c>):
        /// older than this frame and the one before, it is not this frame's input and is taken as now.
        /// Main thread.
        /// </summary>
        public static long FromInputSystemTimeThisFrame(double time)
        {
            if (!(time > 0)) return Now;
            double age = InputState.currentTime - time;
            return age > 2.0 * UnityEngine.Time.unscaledDeltaTime + 0.005 ? Now : SecondsAgo(age);
        }

        /// <summary>A time on <c>Time.realtimeSinceStartupAsDouble</c>'s scale as a timestamp. Main thread.</summary>
        public static long FromRealtime(double realtimeSinceStartup) =>
            SecondsAgo(UnityEngine.Time.realtimeSinceStartupAsDouble - realtimeSinceStartup);
    }
}
