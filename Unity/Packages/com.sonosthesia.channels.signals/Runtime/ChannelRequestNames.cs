using System;
using Sonosthesia.Signals;

namespace Sonosthesia.Channels.Signals
{
    /// <summary>How a field is read over the live streams of a channel (Design §12.2).</summary>
    public enum ChannelReduce : byte
    {
        Max,
        Min,
        Sum,
        Mean,
        /// <summary>The value of the live stream that began last.</summary>
        Latest,
        /// <summary>The value of the live stream that began first.</summary>
        Oldest
    }

    /// <summary>What a request of the namespace <c>channel</c> asks for.</summary>
    public enum ChannelRequestKind : byte
    {
        /// <summary><c>count</c>: the number of live streams.</summary>
        Count,
        /// <summary><c>begun</c>: an event at each begin.</summary>
        Begun,
        /// <summary><c>ended</c>: an event at each end.</summary>
        Ended,
        /// <summary><c>refused</c>: begins refused since the last reset.</summary>
        Refused,
        /// <summary><c>stolen</c>: streams stolen since the last reset.</summary>
        Stolen,
        /// <summary>A field, with <c>reduce</c>.</summary>
        Reduced,
        /// <summary>A field or a built-in value (<c>gate</c>, <c>active</c>, <c>age</c>, <c>release</c>), with <c>strand</c>.</summary>
        StrandValue,
        /// <summary><c>begin</c>, with <c>strand</c>: the begins on one strand.</summary>
        StrandBegin,
        /// <summary><c>end</c>, with <c>strand</c>: the ends on one strand.</summary>
        StrandEnd
    }

    /// <summary>
    /// A graph input name of the namespace <c>channel</c>, read:
    /// <c>channel:&lt;channel&gt;.&lt;signal&gt;[;reduce=&lt;rule&gt;][;strand=&lt;k&gt;][;payload=&lt;field&gt;]</c>.
    /// The structure only: whether the channel, the field and the types exist is checked
    /// against a channel by <see cref="ChannelSignals"/>.
    /// </summary>
    public sealed class ChannelRequest
    {
        public string Name { get; internal set; }
        public string Channel { get; internal set; }
        /// <summary>The text after the dot: a signal, a field or a built-in value.</summary>
        public string Signal { get; internal set; }
        public ChannelRequestKind Kind { get; internal set; }
        public ChannelReduce Reduce { get; internal set; }
        /// <summary>The strand, or -1.</summary>
        public int Strand { get; internal set; } = -1;
        /// <summary>The float field carried by an event, or null for 1.</summary>
        public string Payload { get; internal set; }
        /// <summary>For <see cref="ChannelRequestKind.StrandValue"/>: true when <see cref="Signal"/> is a built-in value.</summary>
        public bool IsBuiltIn { get; internal set; }
        public StreamBuiltIn BuiltIn { get; internal set; }

        /// <summary>The signal's kind and value type in Control Signals, when they do not depend on a field.</summary>
        public bool IsEvent => Kind is ChannelRequestKind.Begun or ChannelRequestKind.Ended
            or ChannelRequestKind.StrandBegin or ChannelRequestKind.StrandEnd;

        public override string ToString() => Name;
    }

    /// <summary>
    /// The canonical request names of the namespace <c>channel</c> (Design §12.2), which the nodes
    /// write and graphs made in code use, and the reading of a name back. Setup only: these
    /// allocate.
    /// </summary>
    public static class ChannelRequestNames
    {
        public const string Namespace = "channel";
        public const string StreamNamespace = "stream";
        public const string ReduceKey = "reduce";
        public const string StrandKey = "strand";
        public const string PayloadKey = "payload";

        public const string CountSignal = "count";
        public const string BegunSignal = "begun";
        public const string EndedSignal = "ended";
        public const string RefusedSignal = "refused";
        public const string StolenSignal = "stolen";
        public const string BeginSignal = "begin";
        public const string EndSignal = "end";

        /// <summary>The largest strand a request may name: the limit of a channel's table.</summary>
        public const int MaximumStrand = ChannelSettings.StrandLimit - 1;

        // ---------------------------------------------------------------- writing

        public static string Count(string channel) => Make(channel, CountSignal).ToString();
        public static string Refused(string channel) => Make(channel, RefusedSignal).ToString();
        public static string Stolen(string channel) => Make(channel, StolenSignal).ToString();

        /// <summary>An event at each begin; its payload is 1, or the float field <paramref name="payload"/>.</summary>
        public static string Begun(string channel, string payload = null) =>
            Make(channel, BegunSignal).With(PayloadKey, Blank(payload)).ToString();

        /// <summary>An event at each end; its payload is 1, or the float field <paramref name="payload"/>.</summary>
        public static string Ended(string channel, string payload = null) =>
            Make(channel, EndedSignal).With(PayloadKey, Blank(payload)).ToString();

        /// <summary>A field over the live streams.</summary>
        public static string Reduced(string channel, string field, ChannelReduce rule) =>
            Make(channel, field).With(ReduceKey, TextOf(rule)).ToString();

        /// <summary>A field or a built-in value (<c>gate</c>, <c>active</c>, <c>age</c>, <c>release</c>) on one strand.</summary>
        public static string Strand(string channel, string fieldOrBuiltIn, int strand) =>
            Make(channel, fieldOrBuiltIn).With(StrandKey, strand.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToString();

        /// <summary>The begins on one strand.</summary>
        public static string StrandBegin(string channel, int strand, string payload = null) =>
            Make(channel, BeginSignal).With(StrandKey, strand.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .With(PayloadKey, Blank(payload)).ToString();

        /// <summary>The ends on one strand.</summary>
        public static string StrandEnd(string channel, int strand, string payload = null) =>
            Make(channel, EndSignal).With(StrandKey, strand.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .With(PayloadKey, Blank(payload)).ToString();

        /// <summary>
        /// A value of the stream of a pooled object, read by <see cref="StreamSignals"/>:
        /// <c>stream:&lt;signal&gt;[;payload=&lt;field&gt;]</c>, where the signal is a field, a built-in
        /// value, or the event <c>begin</c> or <c>end</c>, which alone take a payload.
        /// </summary>
        public static string Stream(string signal, string payload = null) =>
            new ControlRequestName(StreamNamespace, (signal ?? string.Empty).Trim()).With(PayloadKey, Blank(payload)).ToString();

        /// <summary>
        /// Reads a name of the namespace <c>stream</c>: its signal and its payload (or null). False,
        /// with the reason, when it is malformed, has a key other than <c>payload</c>, or gives a
        /// payload to a value that is not an event.
        /// </summary>
        public static bool TryParseStream(string name, out string signal, out string payload, out string error)
        {
            signal = null;
            payload = null;
            if (!ControlRequestName.IsIn(name, StreamNamespace))
            {
                error = $"'{name}' is not in the namespace '{StreamNamespace}'.";
                return false;
            }
            if (!ControlRequestName.TryParse(name, out ControlRequestName parsed, out error))
                return false;
            for (int i = 0; i < parsed.Count; i++)
            {
                if (parsed.KeyAt(i) == PayloadKey)
                {
                    payload = parsed.ValueAt(i);
                    continue;
                }
                error = $"'{name}': unknown key '{parsed.KeyAt(i)}' (expected {PayloadKey}).";
                return false;
            }
            signal = parsed.Signal;
            if (payload != null && signal != BeginSignal && signal != EndSignal)
            {
                error = $"'{name}': only '{BeginSignal}' and '{EndSignal}' take '{PayloadKey}'.";
                return false;
            }
            if (signal != BeginSignal && signal != EndSignal && !TryParseBuiltIn(signal, out _) && !ChannelSchema.IsValidFieldName(signal))
            {
                error = $"'{name}': '{signal}' is not a field name, a built-in value (gate, active, age, release), begin or end.";
                return false;
            }
            error = null;
            return true;
        }

        public static string TextOf(ChannelReduce rule) => rule switch
        {
            ChannelReduce.Max => "max",
            ChannelReduce.Min => "min",
            ChannelReduce.Sum => "sum",
            ChannelReduce.Mean => "mean",
            ChannelReduce.Latest => "latest",
            ChannelReduce.Oldest => "oldest",
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, null)
        };

        public static bool TryParseReduce(string text, out ChannelReduce rule)
        {
            for (ChannelReduce candidate = ChannelReduce.Max; candidate <= ChannelReduce.Oldest; candidate++)
            {
                if (string.Equals(text, TextOf(candidate), StringComparison.OrdinalIgnoreCase))
                {
                    rule = candidate;
                    return true;
                }
            }
            rule = default;
            return false;
        }

        public static string TextOf(StreamBuiltIn value) => value switch
        {
            StreamBuiltIn.Gate => "gate",
            StreamBuiltIn.Active => "active",
            StreamBuiltIn.Age => "age",
            StreamBuiltIn.Release => "release",
            _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
        };

        public static bool TryParseBuiltIn(string text, out StreamBuiltIn value)
        {
            for (StreamBuiltIn candidate = StreamBuiltIn.Gate; candidate <= StreamBuiltIn.Release; candidate++)
            {
                if (text == TextOf(candidate))
                {
                    value = candidate;
                    return true;
                }
            }
            value = default;
            return false;
        }

        // ---------------------------------------------------------------- types

        /// <summary>The Control Signals value type of a field type (D11): the type of the same name; an identifier is a float.</summary>
        public static int ValueTypeOf(ChannelFieldType type) => type switch
        {
            ChannelFieldType.Float => ControlValueType.Float,
            ChannelFieldType.Vector2 => ControlValueType.Vector2,
            ChannelFieldType.Vector3 => ControlValueType.Vector3,
            ChannelFieldType.Quaternion => ControlValueType.Quaternion,
            ChannelFieldType.Color => ControlValueType.Color,
            ChannelFieldType.Id => ControlValueType.Float,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };

        /// <summary>
        /// Whether a rule fits a field type: <c>max</c>, <c>min</c>, <c>sum</c> and <c>mean</c> are per
        /// component and do not fit a rotation, and only <c>max</c> and <c>min</c> fit an identifier;
        /// <c>latest</c> and <c>oldest</c> fit every type.
        /// </summary>
        public static bool Fits(ChannelReduce rule, ChannelFieldType type) => rule switch
        {
            ChannelReduce.Latest or ChannelReduce.Oldest => true,
            ChannelReduce.Max or ChannelReduce.Min => type != ChannelFieldType.Quaternion,
            _ => type != ChannelFieldType.Quaternion && type != ChannelFieldType.Id
        };

        /// <summary>Whether a field type can be the payload of an event: a float or an identifier.</summary>
        public static bool IsPayloadType(ChannelFieldType type) => type is ChannelFieldType.Float or ChannelFieldType.Id;

        // ---------------------------------------------------------------- reading

        /// <summary>
        /// Reads a name of the namespace <c>channel</c>. False, with the reason, when it is not one
        /// or is malformed: no dot, an unknown key, a key that does not fit the signal, both
        /// <c>reduce</c> and <c>strand</c>, a field with neither.
        /// </summary>
        public static bool TryParse(string name, out ChannelRequest request, out string error)
        {
            request = null;
            if (!ControlRequestName.IsIn(name, Namespace))
            {
                error = $"'{name}' is not in the namespace '{Namespace}'.";
                return false;
            }
            if (!ControlRequestName.TryParse(name, out ControlRequestName parsed, out error))
                return false;
            string text = parsed.Signal;
            int dot = text.IndexOf('.');
            if (dot <= 0 || dot == text.Length - 1)
            {
                error = $"'{name}': expected '{Namespace}:<channel>.<signal>'.";
                return false;
            }
            ChannelRequest result = new()
            {
                Name = name,
                Channel = text.Substring(0, dot),
                Signal = text.Substring(dot + 1)
            };
            if (!ChannelSchema.IsValidChannelName(result.Channel))
            {
                error = $"'{name}': '{result.Channel}' is not a valid channel name.";
                return false;
            }

            bool hasReduce = false;
            for (int i = 0; i < parsed.Count; i++)
            {
                string key = parsed.KeyAt(i);
                string value = parsed.ValueAt(i);
                switch (key)
                {
                    case ReduceKey:
                        if (!TryParseReduce(value, out ChannelReduce rule))
                        {
                            error = $"'{name}': '{value}' is not a rule (max, min, sum, mean, latest, oldest).";
                            return false;
                        }
                        result.Reduce = rule;
                        hasReduce = true;
                        break;
                    case StrandKey:
                        if (!int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int strand)
                            || strand > MaximumStrand)
                        {
                            error = $"'{name}': '{value}' is not a strand (a whole number from 0 to {MaximumStrand}).";
                            return false;
                        }
                        result.Strand = strand;
                        break;
                    case PayloadKey:
                        result.Payload = value;
                        break;
                    default:
                        error = $"'{name}': unknown key '{key}' (expected {ReduceKey}, {StrandKey} or {PayloadKey}).";
                        return false;
                }
            }
            bool hasStrand = result.Strand >= 0;
            if (hasReduce && hasStrand)
            {
                error = $"'{name}': give '{ReduceKey}' or '{StrandKey}', not both.";
                return false;
            }

            switch (result.Signal)
            {
                case CountSignal: result.Kind = ChannelRequestKind.Count; break;
                case RefusedSignal: result.Kind = ChannelRequestKind.Refused; break;
                case StolenSignal: result.Kind = ChannelRequestKind.Stolen; break;
                case BegunSignal: result.Kind = ChannelRequestKind.Begun; break;
                case EndedSignal: result.Kind = ChannelRequestKind.Ended; break;
                case BeginSignal: result.Kind = ChannelRequestKind.StrandBegin; break;
                case EndSignal: result.Kind = ChannelRequestKind.StrandEnd; break;
                default:
                    if (TryParseBuiltIn(result.Signal, out StreamBuiltIn builtIn))
                    {
                        result.Kind = ChannelRequestKind.StrandValue;
                        result.IsBuiltIn = true;
                        result.BuiltIn = builtIn;
                        if (!hasStrand)
                        {
                            error = $"'{name}': the built-in value '{result.Signal}' is read on one strand: add '{StrandKey}=<k>'.";
                            return false;
                        }
                    }
                    else if (hasReduce)
                    {
                        result.Kind = ChannelRequestKind.Reduced;
                    }
                    else if (hasStrand)
                    {
                        result.Kind = ChannelRequestKind.StrandValue;
                    }
                    else
                    {
                        error = $"'{name}': a field is read with '{ReduceKey}=<rule>' over the live streams, or with '{StrandKey}=<k>' on one strand.";
                        return false;
                    }
                    break;
            }

            bool channelWide = result.Kind is ChannelRequestKind.Count or ChannelRequestKind.Refused or ChannelRequestKind.Stolen
                or ChannelRequestKind.Begun or ChannelRequestKind.Ended;
            if (channelWide && (hasReduce || hasStrand))
            {
                error = $"'{name}': '{result.Signal}' takes no '{(hasReduce ? ReduceKey : StrandKey)}'.";
                return false;
            }
            bool strandEvent = result.Kind is ChannelRequestKind.StrandBegin or ChannelRequestKind.StrandEnd;
            if (strandEvent && !hasStrand)
            {
                error = $"'{name}': '{result.Signal}' is the event of one strand: add '{StrandKey}=<k>' (or use '{(result.Kind == ChannelRequestKind.StrandBegin ? BegunSignal : EndedSignal)}').";
                return false;
            }
            if (result.Payload != null && !result.IsEvent)
            {
                error = $"'{name}': only an event takes '{PayloadKey}'.";
                return false;
            }
            error = null;
            request = result;
            return true;
        }

        private static ControlRequestName Make(string channel, string signal) =>
            new(Namespace, (channel ?? string.Empty).Trim() + "." + (signal ?? string.Empty).Trim());

        private static string Blank(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
