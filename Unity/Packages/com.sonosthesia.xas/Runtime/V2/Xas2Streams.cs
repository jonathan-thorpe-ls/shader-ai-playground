using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Xas
{
    /// <summary>
    /// One decoded continuous component: every frame, kept in the codec the
    /// file stores (so memory equals the size in the file) and de-quantised
    /// when read.
    /// </summary>
    public sealed class Xas2Component
    {
        private readonly float[] _float;
        private readonly ushort[] _uint16;
        private readonly byte[] _uint8;
        private readonly float _low;
        private readonly float _span;
        private readonly float _wrap;
        private readonly double _wrapPeriod;

        internal Xas2Component(Xas2ComponentInfo info, int frames, float[] f, ushort[] u16, byte[] u8)
        {
            Info = info;
            Frames = frames;
            Dimension = info.Dimension;
            Start = info.Start;
            Period = info.Period;
            Interpolation = info.Interpolation;
            _float = f;
            _uint16 = u16;
            _uint8 = u8;
            _low = (float)info.QuantLow;
            _span = (float)(info.QuantHigh - info.QuantLow);
            _wrapPeriod = info.WrapPeriod > 0 ? info.WrapPeriod : 1.0;
            _wrap = (float)_wrapPeriod;
        }

        public Xas2ComponentInfo Info { get; }
        public string Name => Info.Name;
        public int Frames { get; }
        public int Dimension { get; }
        /// <summary>Time of frame 0 in seconds.</summary>
        public double Start { get; }
        /// <summary>Seconds between frames.</summary>
        public double Period { get; }
        public Xas2Interpolation Interpolation { get; }
        public double End => Start + Math.Max(Frames - 1, 0) * Period;
        public long MemoryBytes => (long)Frames * Dimension * Info.BytesPerValue;

        public double FrameTime(int frame) => Start + frame * Period;

        // The casts to float are deliberate: the reference de-quantises and
        // takes differences in single precision, and a runtime is free to
        // evaluate float expressions in double unless told otherwise.

        /// <summary>The value stored at a frame, de-quantised.</summary>
        public float Value(int frame, int element = 0)
        {
            int index = frame * Dimension + element;
            if (_float != null)
                return _float[index];
            float q = _uint16 != null ? (float)(_uint16[index] / 65535f) : (float)(_uint8[index] / 255f);
            float scaled = (float)(q * _span);
            return (float)(_low + scaled);
        }

        /// <summary>
        /// The sum of w and of w × value over the frames [first, last], where w
        /// is <c>weights[|frame − centre|]</c>, or 1 when <paramref name="weights"/>
        /// is null. The arithmetic is that of <see cref="Value"/> called per
        /// frame, in one loop: a window visits thousands of frames per call.
        /// </summary>
        public void WeightedSum(int first, int last, int centre, double[] weights, int element,
            out double sumWeights, out double sumValues)
        {
            int dimension = Dimension;
            int index = first * dimension + element;
            double sw = 0, swv = 0;
            if (_float != null)
            {
                float[] data = _float;
                for (int frame = first; frame <= last; frame++, index += dimension)
                {
                    int k = frame - centre;
                    double w = weights != null ? weights[k < 0 ? -k : k] : 1.0;
                    sw += w;
                    swv += w * data[index];
                }
            }
            else if (_uint16 != null)
            {
                ushort[] data = _uint16;
                float low = _low, span = _span;
                for (int frame = first; frame <= last; frame++, index += dimension)
                {
                    int k = frame - centre;
                    double w = weights != null ? weights[k < 0 ? -k : k] : 1.0;
                    float q = (float)(data[index] / 65535f);
                    float scaled = (float)(q * span);
                    float value = (float)(low + scaled);
                    sw += w;
                    swv += w * value;
                }
            }
            else
            {
                byte[] data = _uint8;
                float low = _low, span = _span;
                for (int frame = first; frame <= last; frame++, index += dimension)
                {
                    int k = frame - centre;
                    double w = weights != null ? weights[k < 0 ? -k : k] : 1.0;
                    float q = (float)(data[index] / 255f);
                    float scaled = (float)(q * span);
                    float value = (float)(low + scaled);
                    sw += w;
                    swv += w * value;
                }
            }
            sumWeights = sw;
            sumValues = swv;
        }

        /// <summary>Specification 6.1, with the component's own interpolation.</summary>
        public double Sample(double t, int element = 0) => Sample(t, element, Interpolation);

        public double Sample(double t, int element, Xas2Interpolation interpolation)
        {
            int n = Frames;
            if (n == 0 || (uint)element >= (uint)Dimension)
                return 0;
            double p = (t - Start) / Period;
            if (!(p > 0))
                p = 0;
            else if (p > n - 1)
                p = n - 1;
            int i = (int)Math.Floor(p);
            double f = p - i;
            float a = Value(i, element);
            if (interpolation == Xas2Interpolation.Step)
                return a;
            float b = Value(Math.Min(i + 1, n - 1), element);
            if (interpolation == Xas2Interpolation.Wrap)
            {
                float half = (float)(0.5 * _wrapPeriod);
                float shifted = (float)((float)(b - a) + half);
                float d = (float)(FlooredMod(shifted, _wrap) - half);
                return FlooredMod(a + d * f, _wrapPeriod);
            }
            float difference = (float)(b - a);
            return a + difference * f;
        }

        /// <summary>
        /// Linear sampling in double precision whatever the component declares:
        /// how the position signals are read when a musical duration becomes
        /// seconds (specification 6.9).
        /// </summary>
        public double SamplePosition(double t)
        {
            int n = Frames;
            if (n == 0)
                return 0;
            double p = (t - Start) / Period;
            if (!(p > 0))
                p = 0;
            else if (p > n - 1)
                p = n - 1;
            int i = (int)Math.Floor(p);
            double f = p - i;
            double a = Value(i);
            double b = Value(Math.Min(i + 1, n - 1));
            return a + (b - a) * f;
        }

        /// <summary>
        /// Time at which a monotonic component reaches a value, linear between
        /// frames and clamped to the stream (specification 6.9).
        /// </summary>
        public double TimeOf(double target)
        {
            int n = Frames;
            if (n == 0)
                return Start;
            if (target > Value(n - 1))
                return FrameTime(n - 1);
            if (target < Value(0))
                return FrameTime(0);
            int low = 0, high = n;                  // frames with value <= target
            while (low < high)
            {
                int middle = (low + high) >> 1;
                if (Value(middle) <= target)
                    low = middle + 1;
                else
                    high = middle;
            }
            int j = low - 1;
            if (j >= n - 1)
                return FrameTime(n - 1);
            double x0 = Value(j);
            if (x0 == target)
                return FrameTime(j);
            double y0 = FrameTime(j);
            double slope = (FrameTime(j + 1) - y0) / (Value(j + 1) - x0);
            return slope * (target - x0) + y0;
        }

        /// <summary>Specification 6.2: the value through the component's range, clamped to 0..1.</summary>
        public double Normalise(double value)
        {
            double low = Info.HasRange ? Info.RangeLow : 0;
            double high = Info.HasRange ? Info.RangeHigh : 1;
            double x = (value - low) / Math.Max(high - low, 1e-12);
            return x < 0 ? 0 : x > 1 ? 1 : x;
        }

        internal static float FlooredMod(float x, float w)
        {
            float m = x % w;
            if (m != 0f && (w < 0f) != (m < 0f))
                m += w;
            return m;
        }

        internal static double FlooredMod(double x, double w)
        {
            double m = x % w;
            if (m != 0 && (w < 0) != (m < 0))
                m += w;
            return m;
        }
    }

    /// <summary>One decoded event stream as parallel arrays, sorted by start.</summary>
    public sealed class Xas2Events
    {
        internal Xas2Events(Xas2EventStreamInfo info, double[] start, double[] duration, ushort[] channel,
            ushort[] label, float[][] attributes)
        {
            Info = info;
            Start = start;
            Duration = duration;
            Channel = channel;
            Label = label;
            Attributes = attributes;
        }

        public Xas2EventStreamInfo Info { get; }
        public string Name => Info.Name;
        public int Count => Start.Length;
        /// <summary>Start of each record in seconds.</summary>
        public double[] Start { get; }
        /// <summary>Duration of each record in seconds.</summary>
        public double[] Duration { get; }
        public ushort[] Channel { get; }
        public ushort[] Label { get; }
        /// <summary>One array per attribute name, in the order of <see cref="Xas2EventStreamInfo.Attributes"/>.</summary>
        public float[][] Attributes { get; }

        public double End(int record) => Start[record] + Duration[record];

        public long MemoryBytes => (long)Count * (8 + 8 + 2 + 2 + 4 * Attributes.Length);
    }

    /// <summary>Which records of an event stream a query sees. Empty lists mean no restriction.</summary>
    [NoAutoStaticsCleanup]
    public sealed class Xas2EventFilter
    {
        public static readonly Xas2EventFilter None = new();

        public int[] Channels = Array.Empty<int>();
        public int[] Labels = Array.Empty<int>();
        /// <summary>Attribute index and the least value kept.</summary>
        public (int Attribute, float Minimum)[] Minimums = Array.Empty<(int, float)>();

        public bool IsEmpty => Channels.Length == 0 && Labels.Length == 0 && Minimums.Length == 0;

        /// <summary>
        /// A filter from names, checked against the stream. Any list may be
        /// null. Returns false and says why when a name is not in the stream.
        /// </summary>
        public static bool TryCreate(Xas2EventStreamInfo info, IReadOnlyList<string> channels,
            IReadOnlyList<string> labels, IReadOnlyList<KeyValuePair<string, float>> minimums,
            out Xas2EventFilter filter, out string error)
        {
            filter = None;
            error = null;
            int channelCount = channels?.Count ?? 0;
            int labelCount = labels?.Count ?? 0;
            int minimumCount = minimums?.Count ?? 0;
            if (channelCount + labelCount + minimumCount == 0)
                return true;
            var result = new Xas2EventFilter
            {
                Channels = new int[channelCount],
                Labels = new int[labelCount],
                Minimums = new (int, float)[minimumCount]
            };
            for (int index = 0; index < channelCount; index++)
            {
                int found = info.ChannelIndex(channels[index]);
                if (found < 0)
                {
                    error = $"'{info.Name}' has no channel '{channels[index]}' (it has: {Listed(info.Channels)}).";
                    return false;
                }
                result.Channels[index] = found;
            }
            for (int index = 0; index < labelCount; index++)
            {
                int found = info.LabelIndex(labels[index]);
                if (found < 0)
                {
                    error = $"'{info.Name}' has no label '{labels[index]}' (it has: {Listed(info.Labels)}).";
                    return false;
                }
                result.Labels[index] = found;
            }
            for (int index = 0; index < minimumCount; index++)
            {
                int found = info.AttributeIndex(minimums[index].Key);
                if (found < 0)
                {
                    error = $"'{info.Name}' has no attribute '{minimums[index].Key}' (it has: {Listed(info.Attributes)}).";
                    return false;
                }
                result.Minimums[index] = (found, minimums[index].Value);
            }
            Array.Sort(result.Channels);
            Array.Sort(result.Labels);
            Array.Sort(result.Minimums, (a, b) => a.Attribute.CompareTo(b.Attribute));
            filter = result;
            return true;
        }

        private static string Listed(string[] names) =>
            names.Length == 0 ? "none" : string.Join(", ", names);

        internal string Key()
        {
            if (IsEmpty)
                return string.Empty;
            var builder = new System.Text.StringBuilder();
            foreach (int channel in Channels) builder.Append('c').Append(channel);
            foreach (int label in Labels) builder.Append('l').Append(label);
            foreach ((int attribute, float minimum) in Minimums)
                builder.Append('m').Append(attribute).Append('=')
                    .Append(minimum.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            return builder.ToString();
        }

        public bool Accepts(Xas2Events events, int record)
        {
            if (Channels.Length > 0 && Array.IndexOf(Channels, events.Channel[record]) < 0)
                return false;
            if (Labels.Length > 0 && Array.IndexOf(Labels, events.Label[record]) < 0)
                return false;
            foreach ((int attribute, float minimum) in Minimums)
                if (!(events.Attributes[attribute][record] >= minimum))
                    return false;
            return true;
        }
    }

    /// <summary>
    /// The records of an event stream that pass a filter, sorted by start. Built once per
    /// distinct filter. Queries take and return positions in the view; use
    /// <see cref="Record"/> for the record in the stream.
    /// </summary>
    public sealed class Xas2EventView
    {
        private readonly int[] _records;
        private readonly double[] _starts;
        private readonly double[] _maxEnd;

        internal Xas2EventView(Xas2Events events, Xas2EventFilter filter)
        {
            Events = events;
            int count = events.Count;
            if (filter == null || filter.IsEmpty)
            {
                _records = null;
                _starts = events.Start;
            }
            else
            {
                var kept = new List<int>();
                for (int record = 0; record < count; record++)
                    if (filter.Accepts(events, record))
                        kept.Add(record);
                _records = kept.ToArray();
                _starts = new double[_records.Length];
                for (int index = 0; index < _records.Length; index++)
                    _starts[index] = events.Start[_records[index]];
            }
            _maxEnd = new double[_starts.Length];
            double running = double.NegativeInfinity;
            for (int index = 0; index < _starts.Length; index++)
            {
                running = Math.Max(running, events.End(Record(index)));
                _maxEnd[index] = running;
            }
        }

        public Xas2Events Events { get; }
        public int Count => _starts.Length;
        public bool IsSegments => Events.Info.Semantics == Xas2Semantics.Segment;

        /// <summary>Record in the stream of a position in the view.</summary>
        public int Record(int index) => _records == null ? index : _records[index];
        public double Start(int index) => _starts[index];
        public double Duration(int index) => Events.Duration[Record(index)];
        public double End(int index) => Events.End(Record(index));
        public int Channel(int index) => Events.Channel[Record(index)];
        public int Label(int index) => Events.Label[Record(index)];
        public float Attribute(int index, int attribute) => Events.Attributes[attribute][Record(index)];
        /// <summary>Latest end among positions 0..index.</summary>
        public double MaxEnd(int index) => _maxEnd[index];
        public ReadOnlySpan<double> Starts => _starts;

        /// <summary>Number of records with start &lt;= t: the position after the last such record.</summary>
        public int CountAtOrBefore(double t)
        {
            int low = 0, high = _starts.Length;
            while (low < high)
            {
                int middle = (low + high) >> 1;
                if (_starts[middle] <= t)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }

        /// <summary>
        /// As <see cref="CountAtOrBefore(double)"/>, starting from the position
        /// found last time. The cursor is a hint only: the result does not
        /// depend on it.
        /// </summary>
        public int CountAtOrBefore(double t, ref int cursor)
        {
            int n = _starts.Length;
            int c = cursor;
            if ((uint)c <= (uint)n)
            {
                // c is right when starts[c - 1] <= t < starts[c].
                if ((c == 0 || _starts[c - 1] <= t) && (c == n || _starts[c] > t))
                    return c;
                if (c < n && _starts[c] <= t && (c + 1 == n || _starts[c + 1] > t))
                    return cursor = c + 1;
            }
            return cursor = CountAtOrBefore(t);
        }

        /// <summary>Number of records with start &lt; t.</summary>
        public int CountBefore(double t)
        {
            int low = 0, high = _starts.Length;
            while (low < high)
            {
                int middle = (low + high) >> 1;
                if (_starts[middle] < t)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }

        /// <summary>First position whose running latest end is after t: no earlier record can still be active at t.</summary>
        public int FirstPossiblyActive(double t)
        {
            int low = 0, high = _maxEnd.Length;
            while (low < high)
            {
                int middle = (low + high) >> 1;
                if (_maxEnd[middle] > t)
                    high = middle;
                else
                    low = middle + 1;
            }
            return low;
        }

        /// <summary>First position whose running latest end is at or after t.</summary>
        internal int FirstEndingAtOrAfter(double t)
        {
            int low = 0, high = _maxEnd.Length;
            while (low < high)
            {
                int middle = (low + high) >> 1;
                if (_maxEnd[middle] >= t)
                    high = middle;
                else
                    low = middle + 1;
            }
            return low;
        }

        public long MemoryBytes => (_records?.Length ?? 0) * 12L + _maxEnd.Length * 8L;
    }
}
