using System;
using System.Collections.Generic;

namespace Sonosthesia.Link
{
    /// <summary>
    /// A segment of musical time (Protocol §10): from its effective time, the position is this
    /// beat, at this tempo, in this signature, playing or not. A value of 36 bytes on the wire.
    /// </summary>
    public readonly struct LinkSegment : IEquatable<LinkSegment>
    {
        /// <summary>The hub time from which the segment holds, in microseconds.</summary>
        public readonly long Time;
        /// <summary>The position in quarter notes at <see cref="Time"/>.</summary>
        public readonly double Beat;
        /// <summary>Quarter notes per minute.</summary>
        public readonly double Tempo;
        /// <summary>The beat of a bar line, from which bars are counted.</summary>
        public readonly double BarOrigin;
        public readonly byte Numerator;
        public readonly byte Denominator;
        public readonly byte Flags;

        public LinkSegment(long time, double beat, double tempo, double barOrigin, byte numerator, byte denominator, byte flags)
        {
            Time = time;
            Beat = beat;
            Tempo = tempo;
            BarOrigin = barOrigin;
            Numerator = numerator;
            Denominator = denominator;
            Flags = flags;
        }

        public bool Playing => (Flags & LinkSegmentFlags.Playing) != 0;
        public bool Jump => (Flags & LinkSegmentFlags.Jump) != 0;

        /// <summary>A bar's length in quarter notes.</summary>
        public double BarLength => Denominator == 0 ? 4.0 : Numerator * 4.0 / Denominator;

        /// <summary>The beat at hub time <paramref name="t"/>, within this segment.</summary>
        public double BeatAt(long t) => Playing ? Beat + (t - Time) * Tempo / 60_000_000.0 : Beat;

        /// <summary>The hub time at which this segment reaches a beat; <see cref="long.MaxValue"/> when it never does.</summary>
        public long TimeOf(double beat) => Playing && Tempo > 0 ? Time + (long)Math.Round((beat - Beat) * 60_000_000.0 / Tempo) : long.MaxValue;

        /// <summary>The bar (from 0) at a beat.</summary>
        public long BarAt(double beat) => (long)Math.Floor((beat - BarOrigin) / BarLength);

        /// <summary>The position in the bar, in quarter notes, at a beat.</summary>
        public double PositionInBar(double beat)
        {
            double x = (beat - BarOrigin) / BarLength;
            return (x - Math.Floor(x)) * BarLength;
        }

        public void Write(LinkWriter w)
        {
            w.I64(Time);
            w.F64(Beat);
            w.F64(Tempo);
            w.F64(BarOrigin);
            w.U8(Numerator);
            w.U8(Denominator);
            w.U8(Flags);
            w.U8(0);
        }

        public static LinkSegment Read(ref LinkReader r)
        {
            LinkSegment s = new(r.I64(), r.F64(), r.F64(), r.F64(), r.U8(), r.U8(), r.U8());
            r.U8();
            return s;
        }

        public bool Equals(LinkSegment o) => Time == o.Time && Beat.Equals(o.Beat) && Tempo.Equals(o.Tempo) && BarOrigin.Equals(o.BarOrigin) &&
                                             Numerator == o.Numerator && Denominator == o.Denominator && Flags == o.Flags;

        public override bool Equals(object obj) => obj is LinkSegment s && Equals(s);
        public override int GetHashCode() => Time.GetHashCode() ^ Beat.GetHashCode();

        public override string ToString() =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "from {0} beat {1:0.###} at {2:0.##} in {3}/{4}{5}{6}",
                Time, Beat, Tempo, Numerator, Denominator, Playing ? " playing" : " stopped", Jump ? " jump" : "");
    }

    /// <summary>
    /// The segments known of a time feed, merged as Protocol §10 says: a frame replaces every
    /// segment whose effective time is not before its first. Kept in a list made once, so
    /// merging allocates nothing beyond its capacity of 64 segments.
    /// </summary>
    public sealed class LinkTimeline
    {
        public const int Capacity = 64;
        private readonly List<LinkSegment> _segments = new(Capacity);

        public int Count => _segments.Count;
        public LinkSegment this[int i] => _segments[i];

        /// <summary>Raised each time a merge brought a jump.</summary>
        public long Jumps { get; private set; }

        public void Clear() => _segments.Clear();

        public void Merge(ReadOnlySpan<LinkSegment> incoming)
        {
            if (incoming.Length == 0) return;
            long first = incoming[0].Time;
            for (int i = _segments.Count - 1; i >= 0; i--)
                if (_segments[i].Time >= first)
                    _segments.RemoveAt(i);
            foreach (LinkSegment s in incoming)
            {
                if (s.Jump) Jumps++;
                if (_segments.Count == Capacity) _segments.RemoveAt(0);
                _segments.Add(s);
            }
        }

        /// <summary>Drops segments that ended before <paramref name="t"/>, keeping the one that holds.</summary>
        public void Forget(long t)
        {
            while (_segments.Count > 1 && _segments[1].Time <= t)
                _segments.RemoveAt(0);
        }

        /// <summary>The segment that holds at <paramref name="t"/>: the last not after it, or the first when it is before them all.</summary>
        public bool TryAt(long t, out LinkSegment segment)
        {
            for (int i = _segments.Count - 1; i >= 0; i--)
            {
                if (_segments[i].Time <= t)
                {
                    segment = _segments[i];
                    return true;
                }
            }
            if (_segments.Count > 0)
            {
                segment = _segments[0];
                return true;
            }
            segment = default;
            return false;
        }

        /// <summary>The first segment that starts after <paramref name="t"/>: a change announced ahead.</summary>
        public bool TryNextAfter(long t, out LinkSegment segment)
        {
            foreach (LinkSegment s in _segments)
            {
                if (s.Time > t)
                {
                    segment = s;
                    return true;
                }
            }
            segment = default;
            return false;
        }
    }
}
