using System;
using System.Collections.Generic;
using System.Globalization;

namespace Sonosthesia.Xas
{
    public enum Xas2Alignment : byte
    {
        Trailing = 0,
        Centred = 1,
        Leading = 2
    }

    public enum Xas2Shape : byte
    {
        Box = 0,
        Triangular = 1,
        Gaussian = 2
    }

    public enum Xas2Statistic : byte
    {
        Mean = 0,
        Maximum = 1,
        Minimum = 2,
        Slope = 3
    }

    public enum Xas2Curve : byte
    {
        Linear = 0,
        EaseIn = 1,
        EaseOut = 2,
        EaseInOut = 3,
        Exponential = 4
    }

    public enum Xas2Combine : byte
    {
        Maximum = 0,
        Sum = 1
    }

    /// <summary>Which side of a time a musical duration is measured on (specification 6.9).</summary>
    public enum Xas2Direction : byte
    {
        Back = 0,
        Forward = 1,
        Centre = 2
    }

    /// <summary>
    /// A duration in seconds or in a musical unit: "8 s", "120 ms", "1/2 beat",
    /// "2 bars", or a bare number of seconds.
    /// </summary>
    public readonly struct Xas2Duration : IEquatable<Xas2Duration>
    {
        public readonly double Amount;
        public readonly Xas2Unit Unit;

        public Xas2Duration(double amount, Xas2Unit unit = Xas2Unit.Seconds)
        {
            Amount = amount;
            Unit = unit;
        }

        public static Xas2Duration Zero => default;
        public static Xas2Duration Seconds(double seconds) => new(seconds);
        public bool IsMusical => Unit != Xas2Unit.Seconds;
        public bool IsZero => Amount == 0;

        public static implicit operator Xas2Duration(double seconds) => new(seconds);

        public static Xas2Duration Parse(string text) =>
            TryParse(text, out Xas2Duration duration)
                ? duration
                : throw new FormatException($"Cannot read the duration '{text}'.");

        public static bool TryParse(string text, out Xas2Duration duration)
        {
            duration = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string s = text.Trim();
            int split = s.Length;
            while (split > 0 && char.IsLetter(s[split - 1]))
                split--;
            string number = s.Substring(0, split).Replace(" ", string.Empty);
            string unit = s.Substring(split).ToLowerInvariant();
            if (number.Length == 0 || number[0] == '-' || number[0] == '+')
                return false;
            double amount;
            int slash = number.IndexOf('/');
            if (slash >= 0)
            {
                if (!TryNumber(number.Substring(0, slash), out double numerator)
                    || !TryNumber(number.Substring(slash + 1), out double denominator) || denominator == 0)
                    return false;
                amount = numerator / denominator;
            }
            else if (!TryNumber(number, out amount))
            {
                return false;
            }
            switch (unit)
            {
                case "":
                case "s":
                case "sec":
                case "second":
                case "seconds":
                    duration = new Xas2Duration(amount);
                    return true;
                case "ms":
                    duration = new Xas2Duration(amount * 0.001);
                    return true;
                default:
                    if (!TryParseUnit(unit, out Xas2Unit musical) || musical == Xas2Unit.Seconds)
                        return false;
                    duration = new Xas2Duration(amount, musical);
                    return true;
            }
        }

        private static bool TryNumber(string text, out double value)
        {
            value = 0;
            foreach (char c in text)
                if (!(c >= '0' && c <= '9') && c != '.')
                    return false;
            return double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        }

        public static bool TryParseUnit(string text, out Xas2Unit unit)
        {
            switch ((text ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "s":
                case "sec":
                case "second":
                case "seconds": unit = Xas2Unit.Seconds; return true;
                case "pulse":
                case "pulses": unit = Xas2Unit.Pulse; return true;
                case "beat":
                case "beats": unit = Xas2Unit.Beat; return true;
                case "bar":
                case "bars": unit = Xas2Unit.Bar; return true;
                case "phrase":
                case "phrases": unit = Xas2Unit.Phrase; return true;
                case "section":
                case "sections": unit = Xas2Unit.Section; return true;
                default: unit = Xas2Unit.Seconds; return false;
            }
        }

        public static string UnitName(Xas2Unit unit) => unit switch
        {
            Xas2Unit.Pulse => "pulse",
            Xas2Unit.Beat => "beat",
            Xas2Unit.Bar => "bar",
            Xas2Unit.Phrase => "phrase",
            Xas2Unit.Section => "section",
            _ => "seconds"
        };

        /// <summary>Canonical text: "0.04s", "0.5beat".</summary>
        public override string ToString() =>
            Amount.ToString("R", CultureInfo.InvariantCulture) + (Unit == Xas2Unit.Seconds ? "s" : UnitName(Unit));

        public bool Equals(Xas2Duration other) => Amount.Equals(other.Amount) && Unit == other.Unit;
        public override bool Equals(object obj) => obj is Xas2Duration other && Equals(other);
        public override int GetHashCode() => Amount.GetHashCode() * 397 ^ (int)Unit;
    }

    /// <summary>
    /// The stateless reader operations of specification section 6. Every
    /// result is a function of the file and the query alone, and nothing here
    /// allocates. Operations over events take a view (the records a filter
    /// keeps) and, where it matters, a range [low, high) of positions in it.
    /// </summary>
    public static class Xas2Ops
    {
        // ------------------------------------------------------------- names

        public static bool TryParse(string text, out Xas2Alignment value)
        {
            switch (text)
            {
                case "trailing": value = Xas2Alignment.Trailing; return true;
                case "centred":
                case "centered": value = Xas2Alignment.Centred; return true;
                case "leading": value = Xas2Alignment.Leading; return true;
                default: value = default; return false;
            }
        }

        public static bool TryParse(string text, out Xas2Shape value)
        {
            switch (text)
            {
                case "box": value = Xas2Shape.Box; return true;
                case "triangular": value = Xas2Shape.Triangular; return true;
                case "gaussian": value = Xas2Shape.Gaussian; return true;
                default: value = default; return false;
            }
        }

        public static bool TryParse(string text, out Xas2Statistic value)
        {
            switch (text)
            {
                case "mean": value = Xas2Statistic.Mean; return true;
                case "maximum":
                case "max": value = Xas2Statistic.Maximum; return true;
                case "minimum":
                case "min": value = Xas2Statistic.Minimum; return true;
                case "slope": value = Xas2Statistic.Slope; return true;
                default: value = default; return false;
            }
        }

        public static bool TryParse(string text, out Xas2Curve value)
        {
            switch (text)
            {
                case "linear": value = Xas2Curve.Linear; return true;
                case "ease_in": value = Xas2Curve.EaseIn; return true;
                case "ease_out": value = Xas2Curve.EaseOut; return true;
                case "ease_in_out": value = Xas2Curve.EaseInOut; return true;
                case "exponential": value = Xas2Curve.Exponential; return true;
                default: value = default; return false;
            }
        }

        public static bool TryParse(string text, out Xas2Combine value)
        {
            switch (text)
            {
                case "maximum":
                case "max": value = Xas2Combine.Maximum; return true;
                case "sum": value = Xas2Combine.Sum; return true;
                default: value = default; return false;
            }
        }

        public static string Name(Xas2Alignment value) =>
            value == Xas2Alignment.Centred ? "centred" : value == Xas2Alignment.Leading ? "leading" : "trailing";

        public static string Name(Xas2Shape value) =>
            value == Xas2Shape.Triangular ? "triangular" : value == Xas2Shape.Gaussian ? "gaussian" : "box";

        public static string Name(Xas2Statistic value) => value switch
        {
            Xas2Statistic.Maximum => "maximum",
            Xas2Statistic.Minimum => "minimum",
            Xas2Statistic.Slope => "slope",
            _ => "mean"
        };

        public static string Name(Xas2Curve value) => value switch
        {
            Xas2Curve.EaseIn => "ease_in",
            Xas2Curve.EaseOut => "ease_out",
            Xas2Curve.EaseInOut => "ease_in_out",
            Xas2Curve.Exponential => "exponential",
            _ => "linear"
        };

        public static string Name(Xas2Combine value) => value == Xas2Combine.Sum ? "sum" : "maximum";

        public static Xas2Direction DirectionOf(Xas2Alignment alignment) =>
            alignment == Xas2Alignment.Centred ? Xas2Direction.Centre
            : alignment == Xas2Alignment.Leading ? Xas2Direction.Forward
            : Xas2Direction.Back;

        // ------------------------------------------------------------ curves

        private static readonly double ExpFour = Math.Exp(4.0) - 1.0;
        private static readonly double ExpMinusFive = Math.Exp(-5.0);

        /// <summary>0..1 rising shape for u in 0..1 (specification 6.6).</summary>
        public static double Rise(double u, Xas2Curve curve)
        {
            u = u < 0 ? 0 : u > 1 ? 1 : u;
            switch (curve)
            {
                case Xas2Curve.EaseIn: return u * u;
                case Xas2Curve.EaseOut: return 1.0 - (1.0 - u) * (1.0 - u);
                case Xas2Curve.EaseInOut: return u * u * (3.0 - 2.0 * u);
                case Xas2Curve.Exponential: return (Math.Exp(4.0 * u) - 1.0) / ExpFour;
                default: return u;
            }
        }

        /// <summary>1..0 falling shape for u in 0..1 (specification 6.6).</summary>
        public static double Fall(double u, Xas2Curve curve)
        {
            if (curve == Xas2Curve.Exponential)
            {
                u = u < 0 ? 0 : u > 1 ? 1 : u;
                return (Math.Exp(-5.0 * u) - ExpMinusFive) / (1.0 - ExpMinusFive);
            }
            return 1.0 - Rise(u, curve);
        }

        // -------------------------------------------------- musical durations

        /// <summary>
        /// Seconds taken by an amount of a position signal before, after or
        /// around a time (specification 6.9). 0 when the signal is absent.
        /// </summary>
        public static double Span(Xas2Component position, double t, double amount, Xas2Direction direction)
        {
            if (position == null || position.Frames == 0)
                return 0;
            double at = position.SamplePosition(t);
            switch (direction)
            {
                case Xas2Direction.Forward:
                    return position.TimeOf(at + amount) - t;
                case Xas2Direction.Centre:
                    return position.TimeOf(at + amount / 2.0) - position.TimeOf(at - amount / 2.0);
                default:
                    return t - position.TimeOf(at - amount);
            }
        }

        /// <summary>Length in seconds of a duration applied at a time.</summary>
        public static double Seconds(Xas2File file, Xas2Duration duration, double at, Xas2Direction direction) =>
            duration.Unit == Xas2Unit.Seconds
                ? duration.Amount
                : Span(file.GetPosition(duration.Unit), at, duration.Amount, direction);

        /// <summary>
        /// Distance between two times in a unit: seconds, or the difference of
        /// the unit's position signal (specification 6.4). Seconds when the
        /// file lacks the signal.
        /// </summary>
        public static double Distance(Xas2File file, Xas2Unit unit, double from, double to)
        {
            Xas2Component position = file.GetPosition(unit);
            return position == null
                ? Math.Abs(to - from)
                : Math.Abs(position.Sample(to) - position.Sample(from));
        }

        /// <summary>Length of the track in a unit: the result of a proximity query with no record.</summary>
        public static double TrackLength(Xas2File file, Xas2Unit unit)
        {
            Xas2Component position = file.GetPosition(unit);
            return position == null
                ? file.Duration
                : position.Sample(file.Duration) - position.Sample(0.0);
        }

        // ------------------------------------------------ events and segments

        /// <summary>
        /// Events overlapping [t0, t1]: start &lt;= t1 and start + duration &gt;= t0
        /// (specification 6.3). Appends positions in the view to
        /// <paramref name="into"/> and returns how many.
        /// </summary>
        public static int EventsIn(Xas2EventView view, double t0, double t1, List<int> into)
        {
            int high = view.CountAtOrBefore(t1);
            int found = 0;
            for (int index = view.FirstEndingAtOrAfter(t0); index < high; index++)
            {
                if (view.End(index) >= t0)
                {
                    into.Add(index);
                    found++;
                }
            }
            return found;
        }

        /// <summary>
        /// The segment active at t: the last record with start &lt;= t, if
        /// t &lt; start + duration (specification 6.3); -1 otherwise.
        /// </summary>
        public static int SegmentAt(Xas2EventView view, double t)
        {
            int index = view.CountAtOrBefore(t) - 1;
            return index >= 0 && t < view.End(index) ? index : -1;
        }

        public static int SegmentAt(Xas2EventView view, double t, ref int cursor)
        {
            int index = view.CountAtOrBefore(t, ref cursor) - 1;
            return index >= 0 && t < view.End(index) ? index : -1;
        }

        /// <summary>Position 0..1 within a record at t.</summary>
        public static double Progress(Xas2EventView view, int index, double t)
        {
            if (index < 0)
                return 0;
            double start = view.Start(index);
            double x = (t - start) / Math.Max(view.End(index) - start, 1e-9);
            return x < 0 ? 0 : x > 1 ? 1 : x;
        }

        /// <summary>Position 0..1 within the active segment, 0 outside any segment.</summary>
        public static double Progress(Xas2EventView view, double t) => Progress(view, SegmentAt(view, t), t);

        // --------------------------------------------------------- proximity

        /// <summary>
        /// Time since the last record starting at or before t, in a unit
        /// (specification 6.4). The length of the track when there is none.
        /// </summary>
        public static double SincePrevious(Xas2File file, Xas2EventView view, double t,
            Xas2Unit unit = Xas2Unit.Seconds)
        {
            int index = view.CountAtOrBefore(t) - 1;
            if (index < 0)
                return TrackLength(file, unit);
            return unit == Xas2Unit.Seconds ? t - view.Start(index) : Distance(file, unit, t, view.Start(index));
        }

        /// <summary>
        /// Time until the first record starting after t, in a unit
        /// (specification 6.4). The length of the track when there is none.
        /// </summary>
        public static double UntilNext(Xas2File file, Xas2EventView view, double t,
            Xas2Unit unit = Xas2Unit.Seconds)
        {
            int index = view.CountAtOrBefore(t);
            if (index >= view.Count)
                return TrackLength(file, unit);
            return unit == Xas2Unit.Seconds ? view.Start(index) - t : Distance(file, unit, t, view.Start(index));
        }

        // -------------------------------------------------------------- rate

        /// <summary>
        /// Records per second in a window around t (specification 6.7), over
        /// positions [low, high) of the view.
        /// </summary>
        public static double Rate(Xas2File file, Xas2EventView view, double t, Xas2Duration width,
            Xas2Alignment alignment, int low, int high)
        {
            double seconds = Math.Max(Seconds(file, width, t, DirectionOf(alignment)), 1e-9);
            double from, to;
            switch (alignment)
            {
                case Xas2Alignment.Centred:
                    from = t - seconds / 2;
                    to = t + seconds / 2;
                    break;
                case Xas2Alignment.Leading:
                    from = t;
                    to = t + seconds;
                    break;
                default:
                    from = t - seconds;
                    to = t;
                    break;
            }
            int last = Math.Min(Math.Max(view.CountAtOrBefore(to), low), high);
            int first = Math.Min(Math.Max(view.CountAtOrBefore(from), low), high);
            return (last - first) / seconds;
        }

        public static double Rate(Xas2File file, Xas2EventView view, double t, Xas2Duration width,
            Xas2Alignment alignment = Xas2Alignment.Trailing) =>
            Rate(file, view, t, width, alignment, 0, view.Count);
    }

    /// <summary>Parameters of windowed sampling (specification 6.5).</summary>
    public struct Xas2WindowSpec
    {
        public Xas2Duration Width;
        public Xas2Alignment Alignment;
        public Xas2Shape Shape;
        public Xas2Statistic Statistic;
        /// <summary>Seconds, rounded to whole frames: positive reads later.</summary>
        public double Offset;
    }

    /// <summary>
    /// Windowed sampling of one continuous component, prepared once: the
    /// windowed series is defined at each frame of the stream and sampled
    /// linearly between frames (specification 6.5). Evaluation does not
    /// allocate, and its result depends on the time asked alone: what is kept
    /// between calls (weights, the two frames last computed) is a cache of
    /// pure functions.
    /// </summary>
    public sealed class Xas2Window
    {
        private readonly Xas2Component _component;
        private readonly Xas2Component _position;
        private readonly int _element;
        private readonly Xas2WindowSpec _spec;
        private readonly int _shift;
        private readonly int _fixedCount;
        // Weight tables by |k|, each for one span. A musical width measured at successive frames
        // rounds to spans one frame apart, so a single table would be refilled on nearly every call.
        private const int WeightTables = 4;
        private readonly double[][] _weights;
        private readonly int[] _weightSpans = { -1, -1, -1, -1 };
        private int _weightNext;
        private int _frameA = -1, _frameB = -1;
        private double _valueA, _valueB;

        public Xas2Window(Xas2File file, Xas2Component component, int element, Xas2WindowSpec spec)
        {
            _component = component ?? throw new ArgumentNullException(nameof(component));
            _element = Math.Min(Math.Max(element, 0), component.Dimension - 1);
            _spec = spec;
            double period = component.Period;
            _shift = (int)Math.Round(spec.Offset / period, MidpointRounding.ToEven);
            int capacity;
            if (spec.Width.IsMusical)
            {
                _position = file.GetPosition(spec.Width.Unit);
                _fixedCount = 0;
                // Room for the widest window met on a coarse scan, with a margin.
                // A wider one is still computed correctly, without the cache.
                int widest = 1;
                int stride = Math.Max(1, component.Frames / 256);
                for (int frame = 0; frame < component.Frames; frame += stride)
                    widest = Math.Max(widest, CountAt(frame));
                capacity = widest + widest / 4 + 2;
            }
            else
            {
                _fixedCount = Math.Max(1, RoundToInt(spec.Width.Amount / period));
                capacity = _fixedCount + 1;
            }
            Valid = !spec.Width.IsMusical || _position != null;
            if (spec.Shape != Xas2Shape.Box && spec.Statistic != Xas2Statistic.Maximum
                && spec.Statistic != Xas2Statistic.Minimum)
            {
                capacity = Math.Min(capacity, 1 << 16);
                _weights = new double[WeightTables][];
                // A width in seconds has one span, so one table.
                for (int table = 0; table < (spec.Width.IsMusical ? WeightTables : 1); table++)
                    _weights[table] = new double[capacity];
            }
        }

        /// <summary>False when the width is musical and the file lacks the position signal.</summary>
        public bool Valid { get; }
        public Xas2Component Component => _component;

        private static int RoundToInt(double value)
        {
            double rounded = Math.Round(value, MidpointRounding.ToEven);
            return rounded > int.MaxValue ? int.MaxValue : rounded < int.MinValue ? int.MinValue : (int)rounded;
        }

        private int CountAt(int frame)
        {
            if (_fixedCount > 0)
                return _fixedCount;
            double seconds = Xas2Ops.Span(_position, _component.FrameTime(frame), _spec.Width.Amount,
                Xas2Ops.DirectionOf(_spec.Alignment));
            return Math.Max(1, RoundToInt(seconds / _component.Period));
        }

        public double Evaluate(double t)
        {
            Xas2Component c = _component;
            int n = c.Frames;
            if (n == 0)
                return 0;
            double p = (t - c.Start) / c.Period;
            if (!(p > 0))
                p = 0;
            else if (p > n - 1)
                p = n - 1;
            int i0 = (int)Math.Floor(p);
            double f = p - i0;
            double v0 = Series(i0);
            if (f == 0)
                return v0;
            double v1 = Series(Math.Min(i0 + 1, n - 1));
            return v0 + (v1 - v0) * f;
        }

        /// <summary>The windowed series at a frame of the stream.</summary>
        public double Series(int frame)
        {
            int n = _component.Frames;
            int at = frame + _shift;
            at = at < 0 ? 0 : at > n - 1 ? n - 1 : at;
            if (at == _frameA)
                return _valueA;
            if (at == _frameB)
                return _valueB;
            double value = Compute(at);
            // Keep the two frames computed last: playing forward asks for the
            // later one again on the next call.
            _frameA = _frameB;
            _valueA = _valueB;
            _frameB = at;
            _valueB = value;
            return value;
        }

        private double Compute(int frame)
        {
            Xas2Component c = _component;
            int n = c.Frames;
            int element = _element;
            int count = CountAt(frame);
            int low, high;
            switch (_spec.Alignment)
            {
                case Xas2Alignment.Centred:
                    high = count / 2;
                    low = -high;
                    break;
                case Xas2Alignment.Leading:
                    low = 0;
                    high = count - 1;
                    break;
                default:
                    low = -(count - 1);
                    high = 0;
                    break;
            }
            int first = Math.Max(frame + low, 0);
            int last = Math.Min(frame + high, n - 1);

            if (_spec.Statistic == Xas2Statistic.Maximum)
            {
                double best = double.NegativeInfinity;
                for (int j = first; j <= last; j++)
                    best = Math.Max(best, c.Value(j, element));
                return best;
            }
            if (_spec.Statistic == Xas2Statistic.Minimum)
            {
                double best = double.PositiveInfinity;
                for (int j = first; j <= last; j++)
                    best = Math.Min(best, c.Value(j, element));
                return best;
            }

            int span = Math.Max(-low, high) + 1;
            Xas2Shape shape = _spec.Shape;
            double[] weights = null;
            if (shape != Xas2Shape.Box && _weights != null && span <= _weights[0].Length)
                weights = WeightsFor(span, shape);

            if (_spec.Statistic == Xas2Statistic.Mean)
            {
                double sw = 0, swv = 0;
                if (shape == Xas2Shape.Box || weights != null)
                {
                    // One loop inside the component: the cost of a wide window is this sum.
                    c.WeightedSum(first, last, frame, weights, element, out sw, out swv);
                }
                else
                {
                    // Wider than the weight tables: correct, without the cache.
                    for (int j = first; j <= last; j++)
                    {
                        int k = Math.Abs(j - frame);
                        double w = Weight(k, span, shape);
                        sw += w;
                        swv += w * c.Value(j, element);
                    }
                }
                return swv / sw;
            }

            // Slope: weighted least squares of value against time.
            {
                double period = c.Period;
                double sw = 0, swv = 0, swk = 0, swkk = 0, swkv = 0;
                for (int j = first; j <= last; j++)
                {
                    int offset = j - frame;
                    int k = Math.Abs(offset);
                    double w = shape == Xas2Shape.Box ? 1.0 : weights != null ? weights[k] : Weight(k, span, shape);
                    double x = offset * period;
                    double v = c.Value(j, element);
                    sw += w;
                    swv += w * v;
                    swk += w * x;
                    swkk += w * x * x;
                    swkv += w * x * v;
                }
                double denominator = sw * swkk - swk * swk;
                return Math.Abs(denominator) > 1e-12 ? (sw * swkv - swk * swv) / denominator : 0.0;
            }
        }

        private double[] WeightsFor(int span, Xas2Shape shape)
        {
            for (int table = 0; table < WeightTables; table++)
                if (_weightSpans[table] == span)
                    return _weights[table];
            // Not kept: fill the table used longest ago (the only one for a width in seconds).
            int slot = _weights[_weightNext] != null ? _weightNext : 0;
            _weightNext = (slot + 1) % WeightTables;
            double[] weights = _weights[slot];
            for (int k = 0; k < span; k++)
                weights[k] = Weight(k, span, shape);
            _weightSpans[slot] = span;
            return weights;
        }

        private static double Weight(int k, int span, Xas2Shape shape)
        {
            if (shape == Xas2Shape.Triangular)
                return 1.0 - k / (double)span;
            if (shape == Xas2Shape.Gaussian)
            {
                double sigma = Math.Max(span / 3.0, 0.5);
                double z = k / sigma;
                return Math.Exp(-0.5 * (z * z));
            }
            return 1.0;
        }
    }

    /// <summary>Parameters of an envelope over events (specification 6.6).</summary>
    public struct Xas2EnvelopeSpec
    {
        public Xas2Duration Attack;
        public Xas2Duration Hold;
        public Xas2Duration Decay;
        public Xas2Duration Lead;
        /// <summary>The envelope starts one attack before each event, so it peaks on the event.</summary>
        public bool LeadIsAttack;
        public Xas2Curve AttackCurve;
        public Xas2Curve DecayCurve;
        /// <summary>Attribute that scales each envelope, or -1 for strength 1.</summary>
        public int ScaleAttribute;
        public double ScaleLow;
        public double ScaleHigh;
        public Xas2Combine Combine;

        /// <summary>The reference defaults: no attack, hold or lead, 200 ms decay, linear, strength 1, maximum.</summary>
        public static Xas2EnvelopeSpec Default => new()
        {
            Decay = new Xas2Duration(0.2),
            ScaleAttribute = -1,
            ScaleLow = 0,
            ScaleHigh = 1
        };

        /// <summary>
        /// Specification 6.8: a ramp from 0 to 1 over <paramref name="length"/>
        /// before each event, then an optional release back to 0.
        /// </summary>
        public static Xas2EnvelopeSpec Approach(Xas2Duration length, Xas2Curve curve, Xas2Duration release,
            Xas2Curve releaseCurve) => new()
        {
            Attack = length,
            LeadIsAttack = true,
            Hold = Xas2Duration.Zero,
            Decay = release,
            AttackCurve = curve,
            DecayCurve = releaseCurve,
            ScaleAttribute = -1,
            ScaleLow = 0,
            ScaleHigh = 1,
            Combine = Xas2Combine.Maximum
        };
    }

    /// <summary>
    /// An envelope over the records of a view, prepared once: musical
    /// durations are measured at each record when it is built. Evaluation
    /// does not allocate and depends on the time asked alone.
    /// </summary>
    public sealed class Xas2Envelope
    {
        private readonly Xas2EventView _view;
        private readonly Xas2EnvelopeSpec _spec;
        private readonly double[] _attack, _hold, _decay, _lead;    // per record, or null when constant
        private readonly double _attackConstant, _holdConstant, _decayConstant, _leadConstant;
        private readonly float[] _scale;
        private readonly double _scaleLow, _scaleSpan;
        private readonly double _reachBack;     // a record can still sound this long after its start
        private readonly double _reachAhead;    // a record can sound this long before its start

        public Xas2Envelope(Xas2File file, Xas2EventView view, Xas2EnvelopeSpec spec)
        {
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _spec = spec;
            Valid = true;
            _attack = Measure(file, view, spec.Attack, Xas2Direction.Back, out _attackConstant);
            _hold = Measure(file, view, spec.Hold, Xas2Direction.Forward, out _holdConstant);
            _decay = Measure(file, view, spec.Decay, Xas2Direction.Forward, out _decayConstant);
            if (spec.LeadIsAttack)
            {
                _lead = _attack;
                _leadConstant = _attackConstant;
            }
            else
            {
                _lead = Measure(file, view, spec.Lead, Xas2Direction.Back, out _leadConstant);
            }

            int count = view.Count;
            double back = 0, ahead = 0;
            if (_attack == null && _hold == null && _decay == null && _lead == null)
            {
                ahead = _leadConstant;
                back = _attackConstant + _holdConstant + _decayConstant - _leadConstant;
            }
            else
            {
                for (int index = 0; index < count; index++)
                {
                    double lead = Lead(index);
                    ahead = Math.Max(ahead, lead);
                    back = Math.Max(back, Attack(index) + Hold(index) + Decay(index) - lead);
                }
            }
            // A little slack: the exact test is made per record.
            _reachAhead = Math.Max(ahead, 0) + 1e-6;
            _reachBack = Math.Max(back, 0) + 1e-6;

            if (spec.ScaleAttribute >= 0 && spec.ScaleAttribute < view.Events.Attributes.Length)
            {
                _scale = view.Events.Attributes[spec.ScaleAttribute];
                _scaleLow = spec.ScaleLow;
                _scaleSpan = Math.Max(spec.ScaleHigh - spec.ScaleLow, 1e-12);
            }
        }

        private double[] Measure(Xas2File file, Xas2EventView view, Xas2Duration duration, Xas2Direction direction,
            out double constant)
        {
            constant = duration.Unit == Xas2Unit.Seconds ? duration.Amount : 0;
            if (duration.Unit == Xas2Unit.Seconds)
                return null;
            Xas2Component position = file.GetPosition(duration.Unit);
            if (position == null)
            {
                Valid = false;
                return null;
            }
            var seconds = new double[view.Count];
            for (int index = 0; index < seconds.Length; index++)
                seconds[index] = Xas2Ops.Span(position, view.Start(index), duration.Amount, direction);
            return seconds;
        }

        /// <summary>False when a duration is musical and the file lacks the position signal.</summary>
        public bool Valid { get; private set; }
        public Xas2EventView View => _view;
        /// <summary>Seconds before a record's start at which its envelope can begin.</summary>
        public double ReachAhead => _reachAhead;
        /// <summary>Seconds after a record's start at which its envelope can still sound.</summary>
        public double ReachBack => _reachBack;

        public double Attack(int index) => _attack != null ? _attack[index] : _attackConstant;
        public double Hold(int index) => _hold != null ? _hold[index] : _holdConstant;
        public double Decay(int index) => _decay != null ? _decay[index] : _decayConstant;
        public double Lead(int index) => _lead != null ? _lead[index] : _leadConstant;

        /// <summary>Strength of a record: its scaling attribute through the scale range, or 1.</summary>
        public double Strength(int index)
        {
            if (_scale == null)
                return 1.0;
            double x = (_scale[_view.Record(index)] - _scaleLow) / _scaleSpan;
            return x < 0 ? 0 : x > 1 ? 1 : x;
        }

        /// <summary>The envelope of one record at a time; 0 outside it.</summary>
        public double Contribution(int index, double t)
        {
            double attack = Attack(index);
            double decay = Decay(index);
            double t0 = _view.Start(index) - Lead(index);
            double t1 = t0 + attack;
            double t2 = t1 + Hold(index);
            double t3 = t2 + decay;
            if (t < t0 || t > t3)
                return 0;
            double value = 1.0;
            if (attack > 0 && t < t1)
                value = Xas2Ops.Rise((t - t0) / attack, _spec.AttackCurve);
            if (t > t2)
                value = decay > 0 ? Xas2Ops.Fall((t - t2) / decay, _spec.DecayCurve) : 0.0;
            return value * Strength(index);
        }

        /// <summary>
        /// The most records of positions [low, high) one evaluation can
        /// visit: the cost of the worst frame. Computed by a pass over the
        /// records; call it at setup.
        /// </summary>
        public int MaximumVisited(int low, int high)
        {
            double reach = _reachBack + _reachAhead;
            int most = 0;
            int first = low;
            for (int index = low; index < high; index++)
            {
                double start = _view.Start(index);
                while (start - _view.Start(first) > reach)
                    first++;
                most = Math.Max(most, index - first + 1);
            }
            return most;
        }

        public double Evaluate(double t) => Evaluate(t, 0, _view.Count);

        /// <summary>The combined envelopes of positions [low, high) of the view at a time.</summary>
        public double Evaluate(double t, int low, int high)
        {
            Xas2EventView view = _view;
            int first = Math.Max(view.CountBefore(t - _reachBack), low);
            int last = Math.Min(view.CountAtOrBefore(t + _reachAhead), high);
            double result = 0;
            if (_spec.Combine == Xas2Combine.Sum)
            {
                for (int index = first; index < last; index++)
                    result += Contribution(index, t);
            }
            else
            {
                for (int index = first; index < last; index++)
                {
                    double value = Contribution(index, t);
                    if (value > result)
                        result = value;
                }
            }
            return result;
        }
    }
}
