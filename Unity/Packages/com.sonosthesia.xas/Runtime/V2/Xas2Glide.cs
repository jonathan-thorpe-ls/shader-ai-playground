using System;

namespace Sonosthesia.Xas
{
    /// <summary>Where the glide into a record lies relative to its start.</summary>
    public enum Xas2GlidePlacement : byte
    {
        /// <summary>Over the length before the record starts: it lands on the boundary.</summary>
        Before = 0,
        /// <summary>Half before and half after the start.</summary>
        Centre = 1,
        /// <summary>Over the length after the record starts.</summary>
        After = 2
    }

    /// <summary>Which part of a glide a request gives.</summary>
    public enum Xas2GlidePart : byte
    {
        /// <summary>The value, moving from one record's value to the next.</summary>
        Value = 0,
        /// <summary>The value the glide leaves; the held value outside a glide.</summary>
        From = 1,
        /// <summary>The value the glide reaches; the held value outside a glide.</summary>
        To = 2,
        /// <summary>0..1 through the glide along its curve; 0 outside a glide.</summary>
        Mix = 3
    }

    /// <summary>
    /// A value that steps from record to record of a view and glides into
    /// each new value over a length, ending on the boundary (or around it, or
    /// after it). Built once (it measures each glide's window), evaluated with
    /// no allocation; the result is a function of the time alone.
    /// <para>
    /// This operation is not in the pipeline's specification: it is a Unity
    /// addition (Control Signals Phase 9 §4.1), computed from what the reader
    /// gives, and has no conformance cases.
    /// </para>
    /// </summary>
    public sealed class Xas2Glide
    {
        private readonly Xas2EventView _view;
        private readonly int _low;
        private readonly int _count;
        private readonly float[] _values;
        private readonly double[] _glideStart;   // per position in [low, high); NaN when there is no glide into it
        private readonly double[] _glideEnd;
        private readonly Xas2Curve _curve;
        private readonly double _wrap;
        private int _cursor;

        /// <param name="file">The file, for a musical length.</param>
        /// <param name="view">The records, sorted by start.</param>
        /// <param name="low">First position of the view that takes part.</param>
        /// <param name="high">One past the last position that takes part.</param>
        /// <param name="values">The value of each position low..high-1; kept, not copied.</param>
        /// <param name="length">The length of each glide: seconds, or a musical length measured at the record's start.</param>
        /// <param name="curve">The shape of the glide.</param>
        /// <param name="placement">Where the glide lies around the record's start.</param>
        /// <param name="wrap">Above 0: values wrap at this period and glide the short way round.</param>
        public Xas2Glide(Xas2File file, Xas2EventView view, int low, int high, float[] values, Xas2Duration length,
            Xas2Curve curve, Xas2GlidePlacement placement, double wrap)
        {
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _low = Math.Max(low, 0);
            _count = Math.Max(Math.Min(high, view.Count) - _low, 0);
            _values = values ?? throw new ArgumentNullException(nameof(values));
            if (_values.Length < _count)
                throw new ArgumentException($"{_count} values are needed; {_values.Length} were given.", nameof(values));
            _curve = curve;
            _wrap = wrap > 0 ? wrap : 0;
            _glideStart = new double[_count];
            _glideEnd = new double[_count];

            Xas2Component position = length.IsMusical ? file?.GetPosition(length.Unit) : null;
            Valid = !length.IsMusical || position != null;
            Xas2Direction direction = placement == Xas2GlidePlacement.After ? Xas2Direction.Forward
                : placement == Xas2GlidePlacement.Centre ? Xas2Direction.Centre
                : Xas2Direction.Back;
            for (int i = 0; i < _count; i++)
            {
                _glideStart[i] = double.NaN;
                _glideEnd[i] = double.NaN;
                if (i == 0)
                    continue;   // no glide into the first record: before it, it holds
                double b = Start(i);
                double previous = Start(i - 1);
                double next = i + 1 < _count ? Start(i + 1) : double.PositiveInfinity;
                double l = position != null
                    ? Xas2Ops.Span(position, b, length.Amount, direction)
                    : length.IsMusical ? 0 : length.Amount;
                if (!(l > 0))
                    continue;
                double g, e;
                switch (placement)
                {
                    case Xas2GlidePlacement.Centre:
                        g = Math.Max(b - l / 2, (previous + b) / 2);
                        e = Math.Min(b + l / 2, double.IsPositiveInfinity(next) ? double.PositiveInfinity : (b + next) / 2);
                        break;
                    case Xas2GlidePlacement.After:
                        g = b;
                        e = Math.Min(b + l, next);
                        break;
                    default:
                        g = Math.Max(b - l, previous);
                        e = b;
                        break;
                }
                if (e > g)
                {
                    _glideStart[i] = g;
                    _glideEnd[i] = e;
                }
            }
        }

        /// <summary>False when the length is musical and the file lacks its position signal.</summary>
        public bool Valid { get; }
        public int Count => _count;

        private double Start(int i) => _view.Start(_low + i);

        /// <summary>Start of the glide into record i (relative to low), or NaN when there is none.</summary>
        public double GlideStart(int i) => _glideStart[i];
        /// <summary>End of the glide into record i (relative to low), or NaN when there is none.</summary>
        public double GlideEnd(int i) => _glideEnd[i];

        /// <summary>The parts of the glide at a time. All 0 for an empty view.</summary>
        public void Evaluate(double t, out double from, out double to, out double mix)
        {
            int n = _count;
            if (n == 0)
            {
                from = to = mix = 0;
                return;
            }
            // h: the record holding at t (the last one started at or before t), or 0 before the first.
            int started = _view.CountAtOrBefore(t, ref _cursor) - _low;
            int h = started <= 0 ? 0 : Math.Min(started, n) - 1;
            int glide = -1;
            if (h + 1 < n && Inside(h + 1, t))
                glide = h + 1;
            else if (h >= 1 && Inside(h, t))
                glide = h;
            if (glide < 0)
            {
                from = to = _values[h];
                mix = 0;
                return;
            }
            double g = _glideStart[glide];
            double e = _glideEnd[glide];
            from = _values[glide - 1];
            to = _values[glide];
            mix = Xas2Ops.Rise((t - g) / (e - g), _curve);
        }

        private bool Inside(int i, double t) => t >= _glideStart[i] && t < _glideEnd[i];

        /// <summary>The value at a time: from + (to − from) × mix, the short way round when it wraps.</summary>
        public double Value(double t)
        {
            Evaluate(t, out double from, out double to, out double mix);
            return Mix(from, to, mix, _wrap);
        }

        /// <summary>A part at a time.</summary>
        public double Evaluate(double t, Xas2GlidePart part)
        {
            Evaluate(t, out double from, out double to, out double mix);
            return part switch
            {
                Xas2GlidePart.From => from,
                Xas2GlidePart.To => to,
                Xas2GlidePart.Mix => mix,
                _ => Mix(from, to, mix, _wrap)
            };
        }

        /// <summary>from + (to − from) × mix; with a wrap above 0, the short way round and wrapped into [0, wrap).</summary>
        public static double Mix(double from, double to, double mix, double wrap)
        {
            if (!(wrap > 0))
                return from + (to - from) * mix;
            double d = Xas2Component.FlooredMod(to - from + wrap / 2, wrap) - wrap / 2;
            return Xas2Component.FlooredMod(from + d * mix, wrap);
        }
    }
}
