using System;
using Sonosthesia.Xas;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>
    /// The part of a file a clip plays, in source seconds, and how fast.
    /// Requests over events see only the records in it (Phase 7 design 8.7).
    /// </summary>
    public readonly struct Xas2ClipRange
    {
        public readonly double Start;
        public readonly double End;
        /// <summary>Source seconds per Timeline second.</summary>
        public readonly double Speed;

        public Xas2ClipRange(double start, double end, double speed)
        {
            Start = start;
            End = Math.Max(end, start);
            Speed = speed > 0 ? speed : 1;
        }

        public static Xas2ClipRange Whole(Xas2File file) => new(0, Math.Max(file.Duration, 0), 1);
    }

    /// <summary>
    /// One request bound to one file and clip range: the streams are
    /// decoded, names are indices and durations are in source seconds.
    /// Built once per clip (it allocates); evaluation allocates nothing and,
    /// for continuous requests, is a function of the source time alone, so it
    /// is exact after any seek and while scrubbing in either direction.
    /// <para>
    /// Durations in seconds in a request are Timeline seconds: they are
    /// multiplied by the clip speed here, and results in seconds are divided
    /// by it. Musical units need no conversion.
    /// </para>
    /// </summary>
    public sealed class Xas2Sampler
    {
        /// <summary>An envelope that can visit more records than this in one frame is reported.</summary>
        public const int EnvelopeVisitWarning = 64;

        private const int AttributeOne = -1;
        private const int AttributeLabel = -2;
        private const int AttributeChannel = -3;

        private Xas2RequestOp _op;
        private Xas2File _file;
        private double _speed = 1;
        private int _width = 1;

        // Continuous components.
        private Xas2Component _component;
        private Xas2Component _offsetPosition;
        private Xas2ValueMode _mode;
        private int _element;
        private double _offsetSeconds;
        private double _offsetAmount;
        private bool _offsetBack;
        private Xas2Window _window;
        private bool _alphaOne;
        private int _span = 1;

        // Events.
        private Xas2EventView _view;
        private int _low, _high;
        private Xas2Unit _unit;
        private int _attribute = AttributeOne;
        private bool _segments;
        private Xas2Envelope _envelope;
        private Xas2Duration _rateWidth;
        private Xas2Alignment _alignment;
        private double[] _fireTimes;
        private float[] _firePayloads;
        private int _cursor;
        /// <summary>By label index: the number a label map gives it; null without a map.</summary>
        private float[] _labelMap;
        private Xas2Glide _glide;
        private Xas2GlidePart _part;

        private double _constant;

        private Xas2Sampler()
        {
        }

        public Xas2Request Request { get; private set; }
        public bool IsEvent => _op == Xas2RequestOp.Trigger;
        /// <summary>Number of floats a continuous request writes.</summary>
        public int Width => _width;
        /// <summary>Something worth telling the user that does not stop the request, or null.</summary>
        public string Warning { get; private set; }

        // ------------------------------------------------------------- setup

        /// <summary>
        /// Binds a request to a file. Returns null and says why when the file
        /// cannot answer it (signal, channel, label, attribute or unit
        /// absent, or a value type the request cannot produce). Never throws
        /// for a well-formed file.
        /// </summary>
        public static Xas2Sampler Create(Xas2Request request, int valueType, Xas2File file, Xas2ClipRange range,
            out string problem)
        {
            problem = null;
            var sampler = new Xas2Sampler
            {
                Request = request,
                _op = request.Op,
                _file = file,
                _speed = range.Speed,
                _width = Math.Max(1, ControlValueTypes.Width(valueType))
            };
            Xas2Catalogue catalogue = file.Catalogue;
            string signal = request.Signal;

            if (request.Op == Xas2RequestOp.Metadata)
            {
                if (valueType != ControlValueType.Float)
                    return Fail(out problem, $"metadata '{signal}' is a Float; the input is {ControlValueTypes.NameOf(valueType)}.");
                if (!catalogue.TryGetMetadataNumber(signal, out sampler._constant))
                    return Fail(out problem, $"the file's metadata has no number at '{signal}'.");
                return sampler;
            }

            if (!request.OverEvents)
            {
                if (!file.TryGetComponent(signal, out sampler._component))
                    return Fail(out problem, catalogue.TryGetEvents(signal, out _)
                        ? $"'{signal}' is an event stream, not a continuous signal: use an event request."
                        : Absent(catalogue, signal, "continuous signal"));
                Xas2Component component = sampler._component;
                sampler._mode = request.Mode;
                sampler._element = request.Element;
                int width = sampler._width;
                if (request.Op == Xas2RequestOp.Window)
                {
                    if (valueType != ControlValueType.Float)
                        return Fail(out problem, $"a window of '{signal}' is a Float; the input is {ControlValueTypes.NameOf(valueType)}.");
                    if (request.Element >= component.Dimension)
                        return Fail(out problem, $"'{signal}' has {component.Dimension} elements; element {request.Element} does not exist.");
                    if (request.Width.IsMusical && file.GetPosition(request.Width.Unit) == null)
                        return Fail(out problem, MissingUnit(catalogue, request.Width.Unit));
                    var spec = new Xas2WindowSpec
                    {
                        Width = Scaled(request.Width, range.Speed),
                        Alignment = request.Alignment,
                        Shape = request.Shape,
                        Statistic = request.Statistic,
                        Offset = (request.OffsetBack ? -1 : 1) * request.Offset.Amount * range.Speed
                    };
                    sampler._window = new Xas2Window(file, component, request.Element, spec);
                    return sampler;
                }

                if (request.Span >= 2)
                {
                    if (request.Mode == Xas2ValueMode.Circle)
                        return Fail(out problem, $"a span of '{signal}' cannot be read as a point on the circle.");
                    if (valueType != ControlValueType.Float)
                        return Fail(out problem, $"a span of '{signal}' is a Float (the mean of its elements); the input is {ControlValueTypes.NameOf(valueType)}.");
                    int last = request.Element + request.Span - 1;
                    if (last >= component.Dimension)
                        return Fail(out problem,
                            $"'{signal}' has {component.Dimension} elements; elements {Math.Max(request.Element, component.Dimension)} to {last} do not exist.");
                    sampler._span = request.Span;
                }
                else if (request.Mode == Xas2ValueMode.Circle)
                {
                    if (valueType != ControlValueType.Vector2)
                        return Fail(out problem, $"'{signal}' as a point on the circle is a Vector2; the input is {ControlValueTypes.NameOf(valueType)}.");
                    if (request.Element >= component.Dimension)
                        return Fail(out problem, $"'{signal}' has {component.Dimension} elements; element {request.Element} does not exist.");
                }
                else
                {
                    if (valueType != ControlValueType.Float && valueType != ControlValueType.Vector2
                        && valueType != ControlValueType.Vector3 && valueType != ControlValueType.Color)
                        return Fail(out problem, $"'{signal}' cannot be read as {ControlValueTypes.NameOf(valueType)}.");
                    int available = component.Dimension - request.Element;
                    sampler._alphaOne = valueType == ControlValueType.Color && available == 3;
                    if (available < (sampler._alphaOne ? 3 : width))
                        return Fail(out problem,
                            $"'{signal}' has {component.Dimension} elements; a {ControlValueTypes.NameOf(valueType)} from element {request.Element} needs {width}.");
                }
                if (request.Offset.IsMusical)
                {
                    sampler._offsetPosition = file.GetPosition(request.Offset.Unit);
                    if (sampler._offsetPosition == null)
                        return Fail(out problem, MissingUnit(catalogue, request.Offset.Unit));
                    sampler._offsetAmount = request.Offset.Amount;
                    sampler._offsetBack = request.OffsetBack;
                }
                else
                {
                    sampler._offsetSeconds = (request.OffsetBack ? -1 : 1) * request.Offset.Amount * range.Speed;
                }
                return sampler;
            }

            // Requests over an event stream.
            if (!file.TryGetEvents(signal, out Xas2Events events))
                return Fail(out problem, catalogue.TryGetComponent(signal, out _)
                    ? $"'{signal}' is a continuous signal, not an event stream: use a value request."
                    : Absent(catalogue, signal, "event stream"));
            if (valueType != ControlValueType.Float)
                return Fail(out problem, $"'{Xas2Request.NameOf(request.Op)}' of '{signal}' is a Float; the input is {ControlValueTypes.NameOf(valueType)}.");
            Xas2EventStreamInfo info = events.Info;
            if (!Xas2EventFilter.TryCreate(info, request.Channels, request.Labels, request.Minimums,
                    out Xas2EventFilter filter, out string filterError))
                return Fail(out problem, filterError);
            Xas2EventView view = file.GetView(signal, filter);
            sampler._view = view;
            sampler._segments = view.IsSegments;
            sampler._unit = request.Unit;
            sampler._alignment = request.Alignment;
            // Points: records that start inside the range. Segments: also the
            // one already running where the range starts.
            sampler._low = view.IsSegments ? view.FirstPossiblyActive(range.Start) : view.CountBefore(range.Start);
            sampler._high = Math.Max(sampler._low,
                view.IsSegments ? view.CountBefore(range.End) : view.CountAtOrBefore(range.End));

            if (request.Unit != Xas2Unit.Seconds && file.GetPosition(request.Unit) == null)
                return Fail(out problem, MissingUnit(catalogue, request.Unit));
            if (!TryAttribute(info, request.Attribute, out sampler._attribute))
                return Fail(out problem, $"'{signal}' has no attribute '{request.Attribute}' (it has: {Listed(info.Attributes)}).");
            if (request.HasLabelMap && sampler._attribute == AttributeLabel)
                sampler._labelMap = LabelMap(info, request);

            switch (request.Op)
            {
                case Xas2RequestOp.Envelope:
                case Xas2RequestOp.Approach:
                {
                    Xas2EnvelopeSpec spec;
                    if (request.Op == Xas2RequestOp.Approach)
                    {
                        if (!Supported(file, request.Length, request.Release, default, default, out Xas2Unit missing))
                            return Fail(out problem, MissingUnit(catalogue, missing));
                        spec = Xas2EnvelopeSpec.Approach(Scaled(request.Length, range.Speed), request.Curve,
                            Scaled(request.Release, range.Speed), request.ReleaseCurve);
                    }
                    else
                    {
                        if (!Supported(file, request.Attack, request.Hold, request.Decay,
                                request.LeadIsAttack ? default : request.Lead, out Xas2Unit missing))
                            return Fail(out problem, MissingUnit(catalogue, missing));
                        spec = Xas2EnvelopeSpec.Default;
                        spec.Attack = Scaled(request.Attack, range.Speed);
                        spec.Hold = Scaled(request.Hold, range.Speed);
                        spec.Decay = Scaled(request.Decay, range.Speed);
                        spec.Lead = Scaled(request.Lead, range.Speed);
                        spec.LeadIsAttack = request.LeadIsAttack;
                        spec.AttackCurve = request.Rise;
                        spec.DecayCurve = request.Fall;
                        spec.Combine = request.Combine;
                        if (!string.IsNullOrEmpty(request.Scale))
                        {
                            spec.ScaleAttribute = info.AttributeIndex(request.Scale);
                            if (spec.ScaleAttribute < 0)
                                return Fail(out problem, $"'{signal}' has no attribute '{request.Scale}' to scale by (it has: {Listed(info.Attributes)}).");
                            spec.ScaleLow = request.ScaleLow;
                            spec.ScaleHigh = request.ScaleHigh;
                        }
                    }
                    sampler._envelope = new Xas2Envelope(file, view, spec);
                    int visited = sampler._envelope.MaximumVisited(sampler._low, sampler._high);
                    if (visited > EnvelopeVisitWarning)
                        sampler.Warning =
                            $"'{request.ToName()}' visits up to {visited} records per frame: its envelopes are long for how dense '{signal}' is.";
                    break;
                }
                case Xas2RequestOp.Rate:
                    if (request.Width.IsMusical && file.GetPosition(request.Width.Unit) == null)
                        return Fail(out problem, MissingUnit(catalogue, request.Width.Unit));
                    sampler._rateWidth = Scaled(request.Width, range.Speed);
                    break;
                case Xas2RequestOp.Trigger:
                    if (request.Lead.IsMusical && file.GetPosition(request.Lead.Unit) == null)
                        return Fail(out problem, MissingUnit(catalogue, request.Lead.Unit));
                    sampler.BuildFireTimes(request);
                    break;
                case Xas2RequestOp.Glide:
                {
                    if (request.Length.IsMusical && file.GetPosition(request.Length.Unit) == null)
                        return Fail(out problem, MissingUnit(catalogue, request.Length.Unit));
                    var values = new float[sampler._high - sampler._low];
                    for (int index = 0; index < values.Length; index++)
                        values[index] = sampler.AttributeOf(sampler._low + index);
                    sampler._part = request.Part;
                    sampler._glide = new Xas2Glide(file, view, sampler._low, sampler._high, values,
                        Scaled(request.Length, range.Speed), request.Curve, request.Placement, request.Wrap);
                    break;
                }
            }
            return sampler;
        }

        /// <summary>The number each label of a stream stands for: the map's, or <c>mapelse</c>. Names the stream lacks are a vocabulary, not an error.</summary>
        private static float[] LabelMap(Xas2EventStreamInfo info, Xas2Request request)
        {
            var map = new float[info.Labels.Length];
            for (int index = 0; index < map.Length; index++)
                map[index] = request.MapElse;
            foreach (System.Collections.Generic.KeyValuePair<string, float> entry in request.LabelMap)
            {
                int label = info.LabelIndex(entry.Key);
                if (label >= 0)
                    map[label] = entry.Value;
            }
            return map;
        }

        private static Xas2Sampler Fail(out string problem, string reason)
        {
            problem = reason;
            return null;
        }

        private static string MissingUnit(Xas2Catalogue catalogue, Xas2Unit unit) => catalogue.IsSubset
            ? $"'{Xas2Catalogue.PositionName(unit)}' is not in this subset ({SubsetText(catalogue)}), so durations and distances in {Xas2Duration.UnitName(unit)}s are not available. Write the selection again, or make the subset with musical time."
            : $"the file has no '{Xas2Catalogue.PositionName(unit)}' signal, so durations and distances in {Xas2Duration.UnitName(unit)}s are not available.";

        /// <summary>
        /// Why a file has no signal of a name. A subset may have left out a
        /// signal its full analysis has, which a new selection fixes; a full
        /// analysis that lacks it never had it.
        /// </summary>
        private static string Absent(Xas2Catalogue catalogue, string signal, string kind) => catalogue.IsSubset
            ? $"'{signal}' is not in this subset ({SubsetText(catalogue)}). Write the selection again and make the subset from the full analysis."
            : $"the file has no {kind} '{signal}'.";

        private static string SubsetText(Xas2Catalogue catalogue) => catalogue.Subset.Summary(catalogue.SignalCount);

        private static string Listed(string[] names) => names.Length == 0 ? "none" : string.Join(", ", names);

        private static Xas2Duration Scaled(Xas2Duration duration, double speed) =>
            duration.IsMusical ? duration : new Xas2Duration(duration.Amount * speed);

        private static bool Supported(Xas2File file, Xas2Duration a, Xas2Duration b, Xas2Duration c, Xas2Duration d,
            out Xas2Unit missing)
        {
            missing = Xas2Unit.Seconds;
            Span<Xas2Unit> units = stackalloc Xas2Unit[] { a.Unit, b.Unit, c.Unit, d.Unit };
            foreach (Xas2Unit unit in units)
            {
                if (unit != Xas2Unit.Seconds && file.GetPosition(unit) == null)
                {
                    missing = unit;
                    return false;
                }
            }
            return true;
        }

        private static bool TryAttribute(Xas2EventStreamInfo info, string name, out int attribute)
        {
            attribute = AttributeOne;
            if (string.IsNullOrEmpty(name))
                return true;
            if (name == Xas2Request.LabelAttribute)
            {
                attribute = AttributeLabel;
                return true;
            }
            if (name == Xas2Request.ChannelAttribute)
            {
                attribute = AttributeChannel;
                return true;
            }
            attribute = info.AttributeIndex(name);
            return attribute >= 0;
        }

        private void BuildFireTimes(Xas2Request request)
        {
            int count = _high - _low;
            _fireTimes = new double[count];
            _firePayloads = new float[count];
            Xas2Component position = request.Lead.IsMusical ? _file.GetPosition(request.Lead.Unit) : null;
            double leadSeconds = request.Lead.IsMusical ? 0 : request.Lead.Amount * _speed;
            bool sorted = true;
            for (int index = 0; index < count; index++)
            {
                int record = _low + index;
                double at = request.Edge == Xas2Edge.End ? _view.End(record) : _view.Start(record);
                double lead = position != null
                    ? Xas2Ops.Span(position, at, request.Lead.Amount, Xas2Direction.Back)
                    : leadSeconds;
                _fireTimes[index] = at - lead;
                _firePayloads[index] = AttributeOf(record);
                if (index > 0 && _fireTimes[index] < _fireTimes[index - 1])
                    sorted = false;
            }
            if (!sorted)
                Array.Sort(_fireTimes, _firePayloads);
        }

        // -------------------------------------------------------- evaluation

        private float AttributeOf(int index)
        {
            switch (_attribute)
            {
                case AttributeOne: return 1f;
                case AttributeLabel:
                {
                    int label = _view.Label(index);
                    if (_labelMap == null)
                        return label;
                    return (uint)label < (uint)_labelMap.Length ? _labelMap[label] : Request.MapElse;
                }
                case AttributeChannel: return _view.Channel(index);
                default: return _view.Attribute(index, _attribute);
            }
        }

        /// <summary>Last record of the range that starts at or before t, or -1.</summary>
        private int Previous(double t)
        {
            int index = Math.Min(_view.CountAtOrBefore(t, ref _cursor), _high) - 1;
            return index >= _low ? index : -1;
        }

        /// <summary>First record of the range that starts after t, or -1.</summary>
        private int Next(double t)
        {
            int index = Math.Max(_view.CountAtOrBefore(t, ref _cursor), _low);
            return index < _high ? index : -1;
        }

        /// <summary>The record of the range running at t (the last one started, if it has not ended), or -1.</summary>
        private int Running(double t)
        {
            int index = Previous(t);
            return index >= 0 && t < _view.End(index) ? index : -1;
        }

        private double Between(double from, double to) =>
            _unit == Xas2Unit.Seconds ? Math.Abs(to - from) / _speed : Xas2Ops.Distance(_file, _unit, from, to);

        private double TrackLength() =>
            _unit == Xas2Unit.Seconds ? _file.Duration / _speed : Xas2Ops.TrackLength(_file, _unit);

        /// <summary>
        /// The value of a continuous request at a source time. Writes
        /// <see cref="Width"/> floats.
        /// </summary>
        public void Evaluate(double t, Span<float> output)
        {
            switch (_op)
            {
                case Xas2RequestOp.Value:
                {
                    double at = t;
                    if (_offsetPosition != null)
                    {
                        double seconds = Xas2Ops.Span(_offsetPosition, t, _offsetAmount,
                            _offsetBack ? Xas2Direction.Back : Xas2Direction.Forward);
                        at = _offsetBack ? t - seconds : t + seconds;
                    }
                    else
                    {
                        at = t + _offsetSeconds;
                    }
                    Xas2Component component = _component;
                    if (_mode == Xas2ValueMode.Circle)
                    {
                        double period = component.Info.WrapPeriod > 0 ? component.Info.WrapPeriod : 1.0;
                        double angle = 2.0 * Math.PI * component.Sample(at, _element) / period;
                        output[0] = (float)Math.Cos(angle);
                        output[1] = (float)Math.Sin(angle);
                        return;
                    }
                    if (_span > 1)
                    {
                        double sum = 0;
                        for (int index = 0; index < _span; index++)
                            sum += component.Sample(at, _element + index);
                        double mean = sum / _span;
                        output[0] = (float)(_mode == Xas2ValueMode.Normalised ? component.Normalise(mean) : mean);
                        return;
                    }
                    int read = _alphaOne ? 3 : _width;
                    for (int index = 0; index < read; index++)
                    {
                        double value = component.Sample(at, _element + index);
                        output[index] = (float)(_mode == Xas2ValueMode.Normalised ? component.Normalise(value) : value);
                    }
                    if (_alphaOne)
                        output[3] = 1f;
                    return;
                }
                case Xas2RequestOp.Window:
                {
                    double value = _window.Evaluate(t);
                    if (Request.Statistic == Xas2Statistic.Slope)
                        value *= _speed;        // per Timeline second
                    else if (_mode == Xas2ValueMode.Normalised)
                        value = _component.Normalise(value);
                    output[0] = (float)value;
                    return;
                }
                case Xas2RequestOp.Metadata:
                    output[0] = (float)_constant;
                    return;
                case Xas2RequestOp.Since:
                {
                    int index = Previous(t);
                    output[0] = (float)(index < 0 ? TrackLength() : Between(_view.Start(index), t));
                    return;
                }
                case Xas2RequestOp.Until:
                {
                    int index = Next(t);
                    output[0] = (float)(index < 0 ? TrackLength() : Between(t, _view.Start(index)));
                    return;
                }
                case Xas2RequestOp.Previous:
                {
                    int index = Previous(t);
                    output[0] = index < 0 ? 0f : AttributeOf(index);
                    return;
                }
                case Xas2RequestOp.Next:
                {
                    int index = Next(t);
                    output[0] = index < 0 ? 0f : AttributeOf(index);
                    return;
                }
                case Xas2RequestOp.Count:
                    output[0] = Math.Min(Math.Max(_view.CountAtOrBefore(t, ref _cursor), _low), _high) - _low;
                    return;
                case Xas2RequestOp.Active:
                    output[0] = Active(t);
                    return;
                case Xas2RequestOp.Progress:
                {
                    int index = Running(t);
                    output[0] = index < 0 ? 0f : (float)Xas2Ops.Progress(_view, index, t);
                    return;
                }
                case Xas2RequestOp.Elapsed:
                {
                    int index = Running(t);
                    output[0] = index < 0 ? 0f : (float)Between(_view.Start(index), t);
                    return;
                }
                case Xas2RequestOp.Remaining:
                {
                    int index = Running(t);
                    output[0] = index < 0 ? 0f : (float)Between(t, _view.End(index));
                    return;
                }
                case Xas2RequestOp.Current:
                {
                    int index = Running(t);
                    output[0] = index < 0 ? 0f : AttributeOf(index);
                    return;
                }
                case Xas2RequestOp.Index:
                    output[0] = Running(t);
                    return;
                case Xas2RequestOp.Envelope:
                case Xas2RequestOp.Approach:
                    output[0] = (float)_envelope.Evaluate(t, _low, _high);
                    return;
                case Xas2RequestOp.Rate:
                    // Records per Timeline second.
                    output[0] = (float)(Xas2Ops.Rate(_file, _view, t, _rateWidth, _alignment, _low, _high) * _speed);
                    return;
                case Xas2RequestOp.Glide:
                    output[0] = (float)_glide.Evaluate(t, _part);
                    return;
                default:
                    output[0] = 0f;
                    return;
            }
        }

        private float Active(double t)
        {
            if (_segments)
            {
                int index = Running(t);
                return index < 0 ? 0f : AttributeOf(index);
            }
            // Points may overlap: the largest value among those sounding now.
            int first = Math.Max(_view.FirstPossiblyActive(t), _low);
            int last = Math.Min(_view.CountAtOrBefore(t, ref _cursor), _high);
            float best = 0f;
            bool any = false;
            for (int index = first; index < last; index++)
            {
                if (!(_view.End(index) > t))
                    continue;
                float value = AttributeOf(index);
                if (!any || value > best)
                    best = value;
                any = true;
            }
            return any ? best : 0f;
        }

        /// <summary>
        /// Adds the events of a trigger request that fire in
        /// (<paramref name="windowStart"/>, <paramref name="t"/>] (or from
        /// <paramref name="windowStart"/> inclusive), in source seconds.
        /// Offsets are exact, in Timeline seconds, clamped to
        /// [-<paramref name="maximumOffset"/>, 0].
        /// </summary>
        public int Fire(double t, double windowStart, bool inclusive, float maximumOffset,
            ControlSourceBinding binding, ControlInputHandle handle)
        {
            double[] times = _fireTimes;
            if (times == null || times.Length == 0)
                return 0;
            int first = inclusive ? LowerBound(times, windowStart) : UpperBound(times, windowStart);
            int last = UpperBound(times, t);
            for (int index = first; index < last; index++)
            {
                float offset = (float)((times[index] - t) / _speed);
                if (offset < -maximumOffset)
                    offset = -maximumOffset;
                if (offset > 0f)
                    offset = 0f;
                binding.AddEvent(handle, offset, _firePayloads[index]);
            }
            return Math.Max(last - first, 0);
        }

        /// <summary>Source times at which a trigger request fires, sorted. Empty for other requests.</summary>
        public ReadOnlySpan<double> FireTimes => _fireTimes;

        private static int UpperBound(double[] values, double t)
        {
            int low = 0, high = values.Length;
            while (low < high)
            {
                int middle = (low + high) >> 1;
                if (values[middle] <= t)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }

        private static int LowerBound(double[] values, double t)
        {
            int low = 0, high = values.Length;
            while (low < high)
            {
                int middle = (low + high) >> 1;
                if (values[middle] < t)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }
    }
}
