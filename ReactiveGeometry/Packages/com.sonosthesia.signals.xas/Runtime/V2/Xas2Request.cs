using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Xas;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>What a request computes. The text of each is its <c>op</c> value in a request name.</summary>
    public enum Xas2RequestOp : byte
    {
        /// <summary>A continuous component, sampled (no <c>op</c> key).</summary>
        Value = 0,
        Window = 1,
        Trigger = 2,
        Since = 3,
        Until = 4,
        Previous = 5,
        Next = 6,
        Count = 7,
        Active = 8,
        Progress = 9,
        Elapsed = 10,
        Remaining = 11,
        Current = 12,
        Index = 13,
        Envelope = 14,
        Approach = 15,
        Rate = 16,
        Metadata = 17
    }

    public enum Xas2ValueMode : byte
    {
        Raw = 0,
        /// <summary>Through the component's range to 0..1.</summary>
        Normalised = 1,
        /// <summary>A wrapping component as a point on the unit circle (a Vector2 input).</summary>
        Circle = 2
    }

    public enum Xas2Edge : byte
    {
        Start = 0,
        End = 1
    }

    /// <summary>
    /// One request to an XAS version 2 track, independent of any file: what a
    /// graph input named <c>&lt;namespace&gt;:&lt;signal&gt;[;key=value]...</c>
    /// asks for. <see cref="ToName"/> writes the canonical name (keys in a
    /// fixed order, defaults left out), so two nodes with the same settings
    /// share one input; <see cref="TryParse"/> reads any order.
    /// <para>
    /// Keys: <c>channel</c>, <c>label</c> (lists), <c>min.&lt;attribute&gt;</c>,
    /// <c>op</c>, then per operation: value <c>mode element offset</c>;
    /// window <c>width align shape stat offset element mode</c>; trigger
    /// <c>attr lead edge</c>; since, until, elapsed, remaining <c>unit</c>;
    /// previous, next, current, active <c>attr</c>; envelope <c>attack hold
    /// decay lead rise fall scale scalelo scalehi combine</c>; approach
    /// <c>length curve release releasecurve</c>; rate <c>width align</c>.
    /// </para>
    /// </summary>
    public sealed class Xas2Request
    {
        public const string DefaultNamespace = "xas";
        /// <summary>As an attribute: the index of the record's label.</summary>
        public const string LabelAttribute = "@label";
        /// <summary>As an attribute: the index of the record's channel.</summary>
        public const string ChannelAttribute = "@channel";

        public string Namespace = DefaultNamespace;
        public string Signal = string.Empty;
        public Xas2RequestOp Op;

        // Event filter.
        public string[] Channels = Array.Empty<string>();
        public string[] Labels = Array.Empty<string>();
        public KeyValuePair<string, float>[] Minimums = Array.Empty<KeyValuePair<string, float>>();

        // Value and window.
        public Xas2ValueMode Mode;
        public int Element;
        /// <summary>How far from the playhead to read; with <see cref="OffsetBack"/> it reads the past.</summary>
        public Xas2Duration Offset;
        public bool OffsetBack;
        public Xas2Duration Width = new(1.0);
        public Xas2Alignment Alignment;
        public Xas2Shape Shape;
        public Xas2Statistic Statistic;

        // Events and segments.
        public Xas2Unit Unit;
        /// <summary>Attribute name, <see cref="LabelAttribute"/>, <see cref="ChannelAttribute"/>, or empty for 1.</summary>
        public string Attribute = string.Empty;
        public Xas2Duration Lead;
        public Xas2Edge Edge;

        // Envelope.
        public Xas2Duration Attack;
        public Xas2Duration Hold;
        public Xas2Duration Decay = new(0.2);
        public bool LeadIsAttack;
        public Xas2Curve Rise;
        public Xas2Curve Fall;
        public string Scale = string.Empty;
        public double ScaleLow;
        public double ScaleHigh = 1;
        public Xas2Combine Combine;

        // Approach.
        public Xas2Duration Length = new(1, Xas2Unit.Bar);
        public Xas2Curve Curve;
        public Xas2Duration Release;
        public Xas2Curve ReleaseCurve;

        /// <summary>The kind of graph input this request feeds.</summary>
        public ControlSignalKind Kind => Op == Xas2RequestOp.Trigger ? ControlSignalKind.Event : ControlSignalKind.Continuous;

        /// <summary>True for requests over an event stream (as opposed to a continuous component or metadata).</summary>
        public bool OverEvents => Op != Xas2RequestOp.Value && Op != Xas2RequestOp.Window && Op != Xas2RequestOp.Metadata;

        public bool HasFilter => Channels.Length > 0 || Labels.Length > 0 || Minimums.Length > 0;

        // ----------------------------------------------------------- signals

        /// <summary>
        /// Adds the names of the signals a file needs to answer this request:
        /// its signal, and the position signal of each musical unit it
        /// measures or shapes in. Metadata is not a signal and adds nothing.
        /// The namespace is not part of a name.
        /// </summary>
        public void CollectSignals(ICollection<string> names)
        {
            if (Op == Xas2RequestOp.Metadata || string.IsNullOrEmpty(Signal))
                return;
            Add(names, Signal);
            switch (Op)
            {
                case Xas2RequestOp.Value:
                    AddUnit(names, Offset);
                    break;
                case Xas2RequestOp.Window:
                case Xas2RequestOp.Rate:
                    AddUnit(names, Width);
                    AddUnit(names, Offset);
                    break;
                case Xas2RequestOp.Trigger:
                    AddUnit(names, Lead);
                    break;
                case Xas2RequestOp.Since:
                case Xas2RequestOp.Until:
                case Xas2RequestOp.Elapsed:
                case Xas2RequestOp.Remaining:
                    AddUnit(names, Unit);
                    break;
                case Xas2RequestOp.Envelope:
                    AddUnit(names, Attack);
                    AddUnit(names, Hold);
                    AddUnit(names, Decay);
                    if (!LeadIsAttack)
                        AddUnit(names, Lead);
                    break;
                case Xas2RequestOp.Approach:
                    AddUnit(names, Length);
                    AddUnit(names, Release);
                    break;
            }
        }

        private static void AddUnit(ICollection<string> names, Xas2Duration duration)
        {
            if (duration.IsMusical)
                AddUnit(names, duration.Unit);
        }

        private static void AddUnit(ICollection<string> names, Xas2Unit unit)
        {
            string position = Xas2Catalogue.PositionName(unit);
            if (position != null)
                Add(names, position);
        }

        private static void Add(ICollection<string> names, string name)
        {
            if (!names.Contains(name))
                names.Add(name);
        }

        // ------------------------------------------------------------- names

        private static readonly string[] OpNames =
        {
            "value", "window", "trigger", "since", "until", "previous", "next", "count", "active", "progress",
            "elapsed", "remaining", "current", "index", "envelope", "approach", "rate", "metadata"
        };

        public static string NameOf(Xas2RequestOp op) => OpNames[(int)op];

        public static bool TryParseOp(string text, out Xas2RequestOp op)
        {
            int index = Array.IndexOf(OpNames, text);
            op = index >= 0 ? (Xas2RequestOp)index : Xas2RequestOp.Value;
            return index >= 0;
        }

        private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static string DurationOrNull(Xas2Duration duration, Xas2Duration fallback) =>
            duration.Equals(fallback) ? null : duration.ToString();

        /// <summary>The canonical name of this request.</summary>
        public string ToName()
        {
            var name = new ControlRequestName(string.IsNullOrEmpty(Namespace) ? DefaultNamespace : Namespace, Signal);
            if (OverEvents)
            {
                name.With("channel", Sorted(Channels));
                name.With("label", Sorted(Labels));
                var minimums = new List<KeyValuePair<string, float>>(Minimums);
                minimums.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
                foreach (KeyValuePair<string, float> minimum in minimums)
                    name.With("min." + minimum.Key, Number(minimum.Value));
            }
            if (Op != Xas2RequestOp.Value)
                name.With("op", NameOf(Op));
            switch (Op)
            {
                case Xas2RequestOp.Value:
                    name.With("mode", ModeName(Mode));
                    name.With("element", Element != 0 ? Element.ToString(CultureInfo.InvariantCulture) : null);
                    name.With("offset", OffsetText());
                    break;
                case Xas2RequestOp.Window:
                    name.With("width", DurationOrNull(Width, new Xas2Duration(1.0)));
                    name.With("align", Alignment != Xas2Alignment.Trailing ? Xas2Ops.Name(Alignment) : null);
                    name.With("shape", Shape != Xas2Shape.Box ? Xas2Ops.Name(Shape) : null);
                    name.With("stat", Statistic != Xas2Statistic.Mean ? Xas2Ops.Name(Statistic) : null);
                    name.With("offset", OffsetText());
                    name.With("element", Element != 0 ? Element.ToString(CultureInfo.InvariantCulture) : null);
                    name.With("mode", ModeName(Mode));
                    break;
                case Xas2RequestOp.Trigger:
                    name.With("attr", Attribute);
                    name.With("lead", DurationOrNull(Lead, Xas2Duration.Zero));
                    name.With("edge", Edge == Xas2Edge.End ? "end" : null);
                    break;
                case Xas2RequestOp.Since:
                case Xas2RequestOp.Until:
                case Xas2RequestOp.Elapsed:
                case Xas2RequestOp.Remaining:
                    name.With("unit", Unit != Xas2Unit.Seconds ? Xas2Duration.UnitName(Unit) : null);
                    break;
                case Xas2RequestOp.Previous:
                case Xas2RequestOp.Next:
                case Xas2RequestOp.Current:
                case Xas2RequestOp.Active:
                    name.With("attr", Attribute);
                    break;
                case Xas2RequestOp.Envelope:
                    name.With("attack", DurationOrNull(Attack, Xas2Duration.Zero));
                    name.With("hold", DurationOrNull(Hold, Xas2Duration.Zero));
                    name.With("decay", DurationOrNull(Decay, new Xas2Duration(0.2)));
                    name.With("lead", LeadIsAttack ? "attack" : DurationOrNull(Lead, Xas2Duration.Zero));
                    name.With("rise", Rise != Xas2Curve.Linear ? Xas2Ops.Name(Rise) : null);
                    name.With("fall", Fall != Xas2Curve.Linear ? Xas2Ops.Name(Fall) : null);
                    name.With("scale", Scale);
                    if (!string.IsNullOrEmpty(Scale))
                    {
                        name.With("scalelo", ScaleLow != 0 ? Number(ScaleLow) : null);
                        name.With("scalehi", ScaleHigh != 1 ? Number(ScaleHigh) : null);
                    }
                    name.With("combine", Combine != Xas2Combine.Maximum ? Xas2Ops.Name(Combine) : null);
                    break;
                case Xas2RequestOp.Approach:
                    name.With("length", DurationOrNull(Length, new Xas2Duration(1, Xas2Unit.Bar)));
                    name.With("curve", Curve != Xas2Curve.Linear ? Xas2Ops.Name(Curve) : null);
                    name.With("release", DurationOrNull(Release, Xas2Duration.Zero));
                    name.With("releasecurve", ReleaseCurve != Curve ? Xas2Ops.Name(ReleaseCurve) : null);
                    break;
                case Xas2RequestOp.Rate:
                    name.With("width", DurationOrNull(Width, new Xas2Duration(1.0)));
                    name.With("align", Alignment != Xas2Alignment.Trailing ? Xas2Ops.Name(Alignment) : null);
                    break;
            }
            return name.ToString();
        }

        private string OffsetText() => Offset.IsZero ? null : (OffsetBack ? "-" : string.Empty) + Offset;

        private static string ModeName(Xas2ValueMode mode) =>
            mode == Xas2ValueMode.Normalised ? "normalised" : mode == Xas2ValueMode.Circle ? "circle" : null;

        private static string[] Sorted(string[] names)
        {
            if (names.Length < 2)
                return names;
            var sorted = (string[])names.Clone();
            Array.Sort(sorted, StringComparer.Ordinal);
            return sorted;
        }

        // ----------------------------------------------------------- parsing

        /// <summary>
        /// Reads a request from a graph input name. False with a reason when
        /// the name is not a well-formed request; never throws.
        /// </summary>
        public static bool TryParse(string name, out Xas2Request request, out string error)
        {
            request = null;
            if (!ControlRequestName.TryParse(name, out ControlRequestName parsed, out error))
                return false;
            var result = new Xas2Request { Namespace = parsed.Namespace, Signal = parsed.Signal };
            if (parsed.TryGet("op", out string opText) && !TryParseOp(opText, out result.Op))
            {
                error = $"'{name}': unknown op '{opText}' (one of: {string.Join(", ", OpNames)}).";
                return false;
            }

            var minimums = new List<KeyValuePair<string, float>>();
            bool releaseCurveGiven = false;
            for (int index = 0; index < parsed.Count; index++)
            {
                string key = parsed.KeyAt(index);
                string value = parsed.ValueAt(index);
                bool ok = true;
                bool known = true;
                if (key == "op")
                    continue;
                if (key == "channel" && result.OverEvents)
                    result.Channels = ToArray(parsed.ListAt(index));
                else if (key == "label" && result.OverEvents)
                    result.Labels = ToArray(parsed.ListAt(index));
                else if (key.StartsWith("min.", StringComparison.Ordinal) && key.Length > 4 && result.OverEvents)
                {
                    ok = float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float least);
                    minimums.Add(new KeyValuePair<string, float>(key.Substring(4), least));
                }
                else
                {
                    switch (result.Op)
                    {
                        case Xas2RequestOp.Value:
                            if (key == "mode") ok = TryMode(value, out result.Mode);
                            else if (key == "element") ok = TryIndex(value, out result.Element);
                            else if (key == "offset") ok = TryOffset(value, out result.Offset, out result.OffsetBack);
                            else known = false;
                            break;
                        case Xas2RequestOp.Window:
                            if (key == "width") ok = Xas2Duration.TryParse(value, out result.Width);
                            else if (key == "align") ok = Xas2Ops.TryParse(value, out result.Alignment);
                            else if (key == "shape") ok = Xas2Ops.TryParse(value, out result.Shape);
                            else if (key == "stat") ok = Xas2Ops.TryParse(value, out result.Statistic);
                            else if (key == "offset")
                                ok = TryOffset(value, out result.Offset, out result.OffsetBack) && !result.Offset.IsMusical;
                            else if (key == "element") ok = TryIndex(value, out result.Element);
                            else if (key == "mode") ok = TryMode(value, out result.Mode) && result.Mode != Xas2ValueMode.Circle;
                            else known = false;
                            break;
                        case Xas2RequestOp.Trigger:
                            if (key == "attr") result.Attribute = value;
                            else if (key == "lead") ok = Xas2Duration.TryParse(value, out result.Lead);
                            else if (key == "edge")
                            {
                                ok = value == "start" || value == "end";
                                result.Edge = value == "end" ? Xas2Edge.End : Xas2Edge.Start;
                            }
                            else known = false;
                            break;
                        case Xas2RequestOp.Since:
                        case Xas2RequestOp.Until:
                        case Xas2RequestOp.Elapsed:
                        case Xas2RequestOp.Remaining:
                            if (key == "unit") ok = Xas2Duration.TryParseUnit(value, out result.Unit);
                            else known = false;
                            break;
                        case Xas2RequestOp.Previous:
                        case Xas2RequestOp.Next:
                        case Xas2RequestOp.Current:
                        case Xas2RequestOp.Active:
                            if (key == "attr") result.Attribute = value;
                            else known = false;
                            break;
                        case Xas2RequestOp.Envelope:
                            if (key == "attack") ok = Xas2Duration.TryParse(value, out result.Attack);
                            else if (key == "hold") ok = Xas2Duration.TryParse(value, out result.Hold);
                            else if (key == "decay") ok = Xas2Duration.TryParse(value, out result.Decay);
                            else if (key == "lead")
                            {
                                result.LeadIsAttack = value == "attack";
                                ok = result.LeadIsAttack || Xas2Duration.TryParse(value, out result.Lead);
                            }
                            else if (key == "rise") ok = Xas2Ops.TryParse(value, out result.Rise);
                            else if (key == "fall") ok = Xas2Ops.TryParse(value, out result.Fall);
                            else if (key == "scale") result.Scale = value;
                            else if (key == "scalelo") ok = TryNumber(value, out result.ScaleLow);
                            else if (key == "scalehi") ok = TryNumber(value, out result.ScaleHigh);
                            else if (key == "combine") ok = Xas2Ops.TryParse(value, out result.Combine);
                            else known = false;
                            break;
                        case Xas2RequestOp.Approach:
                            if (key == "length") ok = Xas2Duration.TryParse(value, out result.Length);
                            else if (key == "curve") ok = Xas2Ops.TryParse(value, out result.Curve);
                            else if (key == "release") ok = Xas2Duration.TryParse(value, out result.Release);
                            else if (key == "releasecurve")
                            {
                                ok = Xas2Ops.TryParse(value, out result.ReleaseCurve);
                                releaseCurveGiven = true;
                            }
                            else known = false;
                            break;
                        case Xas2RequestOp.Rate:
                            if (key == "width") ok = Xas2Duration.TryParse(value, out result.Width);
                            else if (key == "align") ok = Xas2Ops.TryParse(value, out result.Alignment);
                            else known = false;
                            break;
                        default:
                            known = false;
                            break;
                    }
                }
                if (!known)
                {
                    error = $"'{name}': the key '{key}' does not apply to op '{NameOf(result.Op)}'.";
                    return false;
                }
                if (!ok)
                {
                    error = $"'{name}': cannot read '{value}' for '{key}'.";
                    return false;
                }
            }
            result.Minimums = minimums.ToArray();
            if (result.Op == Xas2RequestOp.Approach && !releaseCurveGiven)
                result.ReleaseCurve = result.Curve;
            if ((result.Op == Xas2RequestOp.Previous || result.Op == Xas2RequestOp.Next
                 || result.Op == Xas2RequestOp.Current) && string.IsNullOrEmpty(result.Attribute))
            {
                error = $"'{name}': op '{NameOf(result.Op)}' needs 'attr' (an attribute, {LabelAttribute} or {ChannelAttribute}).";
                return false;
            }
            request = result;
            error = null;
            return true;
        }

        private static string[] ToArray(IReadOnlyList<string> items)
        {
            var array = new string[items.Count];
            for (int index = 0; index < array.Length; index++)
                array[index] = items[index];
            return array;
        }

        private static bool TryMode(string text, out Xas2ValueMode mode)
        {
            switch (text)
            {
                case "raw": mode = Xas2ValueMode.Raw; return true;
                case "normalised":
                case "normalized": mode = Xas2ValueMode.Normalised; return true;
                case "circle": mode = Xas2ValueMode.Circle; return true;
                default: mode = Xas2ValueMode.Raw; return false;
            }
        }

        private static bool TryIndex(string text, out int index) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out index);

        private static bool TryNumber(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value) && !double.IsInfinity(value);

        /// <summary>A duration with an optional sign: "-0.5s" reads the past, "2 bars" reads ahead.</summary>
        public static bool TryOffset(string text, out Xas2Duration offset, out bool back)
        {
            string trimmed = (text ?? string.Empty).Trim();
            back = trimmed.StartsWith("-", StringComparison.Ordinal);
            if (back || trimmed.StartsWith("+", StringComparison.Ordinal))
                trimmed = trimmed.Substring(1);
            if (trimmed.Length == 0)
            {
                offset = default;
                back = false;
                return true;
            }
            bool ok = Xas2Duration.TryParse(trimmed, out offset);
            if (offset.IsZero)
                back = false;
            return ok;
        }

        public override string ToString() => ToName();
    }
}
