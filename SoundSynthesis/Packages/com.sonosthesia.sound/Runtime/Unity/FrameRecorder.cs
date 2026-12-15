// SPDX-License-Identifier: MIT
//
// Main-thread frame record for measurements (phase 3 plan, M1, M4 and M6): the length of every
// frame, what happened during it, and the synthesizer's count of late events at its end, so that
// a stall can be matched with the late events that follow it.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Sonosthesia.Sound.Unity
{
    [Flags]
    public enum FrameFlags : byte
    {
        None = 0,
        /// <summary>The application had focus at the end of the frame.</summary>
        Focused = 1,
        /// <summary>The Editor was compiling scripts.</summary>
        Compiling = 2,
        /// <summary>The Editor was refreshing assets.</summary>
        Updating = 4,
        /// <summary>The Profiler's data was collected during the frame.</summary>
        ProfilerCollect = 8,
    }

    /// <summary>One main-thread frame: from the previous <see cref="FrameRecorder.Tick"/> to this one.</summary>
    public struct FrameRecord
    {
        /// <summary>Seconds from <see cref="FrameRecorder.Begin"/> to the start of the frame.</summary>
        public double start;
        public float milliseconds;
        /// <summary>The synthesizer's late events at the end of the frame (cumulative).</summary>
        public long late;
        /// <summary>Collections of each generation that ended during the frame.</summary>
        public byte gc0, gc1, gc2;
        public FrameFlags flags;
    }

    /// <summary>A frame over the stall threshold, with what may explain it.</summary>
    public struct StallRecord
    {
        public double start;
        public float milliseconds;
        public byte gc0, gc1, gc2;
        public FrameFlags flags;
        /// <summary>Late events counted from the end of the stall to one second after it.</summary>
        public long lateAfter;
    }

    /// <summary>
    /// Records every main-thread frame into a preallocated array (no allocation per frame).
    /// Call <see cref="Begin"/>, then <see cref="Tick"/> once per frame.
    /// </summary>
    public sealed class FrameRecorder
    {
        readonly FrameRecord[] _frames;
        readonly Stopwatch _clock = new Stopwatch();
        int _count;
        long _lastTicks;
        int _gc0, _gc1, _gc2;
        long _dropped;

        public FrameRecorder(int capacity)
        {
            _frames = new FrameRecord[Math.Max(1, capacity)];
        }

        public int Count => _count;
        /// <summary>Frames not recorded because the array was full.</summary>
        public long Dropped => _dropped;
        public FrameRecord this[int index] => _frames[index];
        public double ElapsedSeconds => _clock.Elapsed.TotalSeconds;

        public void Begin()
        {
            _count = 0;
            _dropped = 0;
            _clock.Restart();
            _lastTicks = 0;
            _gc0 = GC.CollectionCount(0);
            _gc1 = GC.CollectionCount(1);
            _gc2 = GC.CollectionCount(2);
        }

        /// <summary>Ends the current frame.</summary>
        public void Tick(long lateEvents, FrameFlags flags)
        {
            long now = _clock.ElapsedTicks;
            int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
            if (_count < _frames.Length)
            {
                _frames[_count++] = new FrameRecord
                {
                    start = _lastTicks / (double)Stopwatch.Frequency,
                    milliseconds = (float)((now - _lastTicks) * 1000.0 / Stopwatch.Frequency),
                    late = lateEvents,
                    gc0 = (byte)Math.Min(255, gc0 - _gc0),
                    gc1 = (byte)Math.Min(255, gc1 - _gc1),
                    gc2 = (byte)Math.Min(255, gc2 - _gc2),
                    flags = flags,
                };
            }
            else _dropped++;
            _lastTicks = now;
            _gc0 = gc0;
            _gc1 = gc1;
            _gc2 = gc2;
        }

        /// <summary>Frames longer than <paramref name="thresholdMs"/>, in time order.</summary>
        public List<StallRecord> Stalls(double thresholdMs = 50.0, double followSeconds = 1.0)
        {
            var stalls = new List<StallRecord>();
            for (int i = 0; i < _count; i++)
            {
                FrameRecord f = _frames[i];
                if (f.milliseconds <= thresholdMs) continue;
                double end = f.start + f.milliseconds / 1000.0;
                long lateAtEnd = i > 0 ? _frames[i - 1].late : 0;
                long lateLater = f.late;
                for (int j = i; j < _count && _frames[j].start <= end + followSeconds; j++) lateLater = _frames[j].late;
                stalls.Add(new StallRecord
                {
                    start = f.start, milliseconds = f.milliseconds,
                    gc0 = f.gc0, gc1 = f.gc1, gc2 = f.gc2, flags = f.flags,
                    lateAfter = lateLater - lateAtEnd,
                });
            }
            return stalls;
        }

        /// <summary>Frame length in milliseconds at percentile <paramref name="p"/> (nearest rank).</summary>
        public double Percentile(double p)
        {
            if (_count == 0) return double.NaN;
            var sorted = new float[_count];
            for (int i = 0; i < _count; i++) sorted[i] = _frames[i].milliseconds;
            Array.Sort(sorted);
            int rank = (int)Math.Ceiling(p / 100.0 * _count);
            return sorted[Math.Max(0, Math.Min(_count - 1, rank - 1))];
        }

        public double Longest
        {
            get
            {
                double m = 0;
                for (int i = 0; i < _count; i++) m = Math.Max(m, _frames[i].milliseconds);
                return m;
            }
        }

        public int CountOver(double ms)
        {
            int n = 0;
            for (int i = 0; i < _count; i++) if (_frames[i].milliseconds > ms) n++;
            return n;
        }

        /// <summary>Frames with every bit of <paramref name="flags"/> set.</summary>
        public int CountWith(FrameFlags flags)
        {
            int n = 0;
            for (int i = 0; i < _count; i++) if ((_frames[i].flags & flags) == flags) n++;
            return n;
        }

        /// <summary>One line, invariant culture: frames, median, p99, longest, over 50 and 100 ms, focused frames.</summary>
        public string Summary()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0} frames over {1:F1} s, median {2:F2} ms, p99 {3:F2} ms, longest {4:F1} ms, {5} over 50 ms, {6} over 100 ms, focused {7} of {0}",
                _count, ElapsedSeconds, Percentile(50), Percentile(99), Longest, CountOver(50), CountOver(100),
                CountWith(FrameFlags.Focused));
        }

        /// <summary>The <paramref name="top"/> longest stalls, longest first, invariant culture.</summary>
        public static string Describe(List<StallRecord> stalls, int top = 20)
        {
            var sorted = new List<StallRecord>(stalls);
            sorted.Sort((a, b) => b.milliseconds.CompareTo(a.milliseconds));
            var sb = new StringBuilder();
            for (int i = 0; i < Math.Min(top, sorted.Count); i++)
            {
                StallRecord s = sorted[i];
                if (i > 0) sb.Append("; ");
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0:F1} s: {1:F0} ms, GC {2}/{3}/{4}, {5}, late after {6}",
                    s.start, s.milliseconds, s.gc0, s.gc1, s.gc2, s.flags, s.lateAfter);
            }
            return sb.ToString();
        }
    }
}
