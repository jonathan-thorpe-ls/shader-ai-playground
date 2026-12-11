using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Sonosthesia.Xas;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>Which record of a stream a text shows, relative to the playhead.</summary>
    public enum Xas2TextWhich
    {
        /// <summary>The last record started at or before the time that has not ended: the segment the playhead is in, a note still sounding.</summary>
        Current = 0,
        /// <summary>The last record started at or before the time, ended or not: the hit that just happened.</summary>
        Latest = 1,
        /// <summary>The first record that starts after the time.</summary>
        Next = 2,
        /// <summary>The record before <see cref="Latest"/>.</summary>
        Previous = 3
    }

    /// <summary>
    /// Text from the records of an event stream: which record the playhead
    /// is at, and that record written through a format such as
    /// <c>Section {label} · {bars:0} bars</c>. Built once per file, filter and
    /// format (it allocates); <see cref="PositionAt"/> allocates nothing, so a
    /// caller can ask every frame and format only when the position changes.
    /// Has no TextMesh Pro or Unity object, so tests and other consumers share it.
    /// </summary>
    public sealed class Xas2TextQuery
    {
        private enum PartKind : byte { Literal, Label, Channel, Number, Count, Start, Duration, Attribute }

        private readonly struct Part
        {
            public readonly PartKind Kind;
            public readonly string Text;     // literal text, or the numeric format
            public readonly int Attribute;

            public Part(PartKind kind, string text, int attribute = -1)
            {
                Kind = kind;
                Text = text;
                Attribute = attribute;
            }
        }

        public const string DefaultNumberFormat = "0.##";

        private Xas2EventView _view;
        private Xas2EventStreamInfo _info;
        private Xas2TextWhich _which;
        private int _low;
        private int _high;
        private double _leadSeconds;
        private double _leadAmount;
        private Xas2Component _leadPosition;
        private Part[] _parts;
        private int _cursor;
        private readonly StringBuilder _builder = new();

        public Xas2EventView View => _view;
        public Xas2EventStreamInfo Info => _info;
        public Xas2TextWhich Which => _which;
        /// <summary>The records the range keeps: positions <see cref="Low"/> to <see cref="High"/> − 1 of the view.</summary>
        public int Low => _low;
        public int High => _high;
        public int Count => _high - _low;

        private Xas2TextQuery() { }

        /// <summary>
        /// Setup: finds the stream, applies the filter and the clip range, and
        /// parses the format. Returns null and says why when the file cannot
        /// answer (no such stream, a name the filter or format does not know,
        /// a musical lead without its position signal). Never throws for a
        /// well-formed file. Allocates.
        /// </summary>
        public static Xas2TextQuery Create(Xas2File file, Xas2ClipRange range, string stream,
            string[] channels, string[] labels, KeyValuePair<string, float>[] minimums,
            Xas2TextWhich which, Xas2Duration lead, string format, out string problem)
        {
            problem = null;
            if (file == null)
            {
                problem = "no file.";
                return null;
            }
            if (string.IsNullOrEmpty(stream))
            {
                problem = "no stream: name an event stream such as 'structure.sections'.";
                return null;
            }
            Xas2Catalogue catalogue = file.Catalogue;
            if (!file.TryGetEvents(stream, out Xas2Events events))
            {
                problem = catalogue.TryGetComponent(stream, out _)
                    ? $"'{stream}' is a continuous signal, not an event stream: text reads the records of an event stream."
                    : catalogue.IsSubset
                        ? $"'{stream}' is not in this subset ({catalogue.Subset.Summary(catalogue.SignalCount)})."
                        : $"the file has no event stream '{stream}'.";
                return null;
            }
            Xas2EventStreamInfo info = events.Info;
            if (!Xas2EventFilter.TryCreate(info, channels, labels, minimums, out Xas2EventFilter filter, out string error))
            {
                problem = error;
                return null;
            }
            var query = new Xas2TextQuery { _info = info, _which = which };
            if (lead.IsMusical)
            {
                query._leadPosition = file.GetPosition(lead.Unit);
                if (query._leadPosition == null)
                {
                    problem = $"the file has no '{Xas2Catalogue.PositionName(lead.Unit)}' signal, so a lead in {Xas2Duration.UnitName(lead.Unit)}s is not available.";
                    return null;
                }
                query._leadAmount = Math.Max(0, lead.Amount);
            }
            else
            {
                // Timeline seconds, as for requests: the file plays faster when the clip does.
                query._leadSeconds = Math.Max(0, lead.Amount) * range.Speed;
            }
            if (!TryParseFormat(info, format ?? string.Empty, out query._parts, out problem))
                return null;

            Xas2EventView view = file.GetView(stream, filter);
            query._view = view;
            // As requests do: points that start inside the range; for
            // segments, also the one already running where it starts.
            query._low = view.IsSegments ? view.FirstPossiblyActive(range.Start) : view.CountBefore(range.Start);
            query._high = Math.Max(query._low,
                view.IsSegments ? view.CountBefore(range.End) : view.CountAtOrBefore(range.End));
            return query;
        }

        /// <summary>
        /// The position in the view of the record to show at a time in the
        /// file, or −1 for none. No allocation.
        /// </summary>
        public int PositionAt(double sourceTime)
        {
            double t = sourceTime + LeadAt(sourceTime);
            int started = _view.CountAtOrBefore(t, ref _cursor);
            if (started > _high)
                started = _high;
            int latest = started - 1;
            switch (_which)
            {
                case Xas2TextWhich.Latest:
                    return latest >= _low ? latest : -1;
                case Xas2TextWhich.Previous:
                    return latest - 1 >= _low ? latest - 1 : -1;
                case Xas2TextWhich.Next:
                {
                    int next = Math.Max(started, _low);
                    return next < _high ? next : -1;
                }
                default:
                    // The last record started that is still running; records
                    // before one whose running latest end is past cannot be.
                    for (int position = latest; position >= _low; position--)
                    {
                        if (_view.End(position) > t)
                            return position;
                        if (_view.MaxEnd(position) <= t)
                            break;
                    }
                    return -1;
            }
        }

        private double LeadAt(double t) => _leadPosition != null
            ? Xas2Ops.Span(_leadPosition, t, _leadAmount, Xas2Direction.Forward)
            : _leadSeconds;

        /// <summary>
        /// The record at a position written through the format; empty for −1.
        /// Allocates: call it when the position changes.
        /// </summary>
        public string TextAt(int position)
        {
            if (position < 0 || position >= _view.Count)
                return string.Empty;
            StringBuilder builder = _builder.Clear();
            CultureInfo invariant = CultureInfo.InvariantCulture;
            foreach (Part part in _parts)
            {
                switch (part.Kind)
                {
                    case PartKind.Literal:
                        builder.Append(part.Text);
                        break;
                    case PartKind.Label:
                    {
                        int label = _view.Label(position);
                        builder.Append(label < _info.Labels.Length ? _info.Labels[label] : label.ToString(invariant));
                        break;
                    }
                    case PartKind.Channel:
                    {
                        int channel = _view.Channel(position);
                        builder.Append(channel < _info.Channels.Length ? _info.Channels[channel] : channel.ToString(invariant));
                        break;
                    }
                    case PartKind.Number:
                        builder.Append((position - _low + 1).ToString(part.Text ?? "0", invariant));
                        break;
                    case PartKind.Count:
                        builder.Append((_high - _low).ToString(part.Text ?? "0", invariant));
                        break;
                    case PartKind.Start:
                        builder.Append(_view.Start(position).ToString(part.Text ?? DefaultNumberFormat, invariant));
                        break;
                    case PartKind.Duration:
                        builder.Append(_view.Duration(position).ToString(part.Text ?? DefaultNumberFormat, invariant));
                        break;
                    case PartKind.Attribute:
                        builder.Append(_view.Attribute(position, part.Attribute).ToString(part.Text ?? DefaultNumberFormat, invariant));
                        break;
                }
            }
            return builder.ToString();
        }

        /// <summary>The text at a time: <see cref="TextAt"/> of <see cref="PositionAt"/>. Allocates.</summary>
        public string TextAtTime(double sourceTime) => TextAt(PositionAt(sourceTime));

        // Literal text and {token} or {token:format}; {{ and }} are braces.
        private static bool TryParseFormat(Xas2EventStreamInfo info, string format, out Part[] parts, out string problem)
        {
            problem = null;
            var list = new List<Part>();
            var literal = new StringBuilder();
            int index = 0;
            while (index < format.Length)
            {
                char c = format[index];
                if (c == '{' && index + 1 < format.Length && format[index + 1] == '{')
                {
                    literal.Append('{');
                    index += 2;
                    continue;
                }
                if (c == '}' && index + 1 < format.Length && format[index + 1] == '}')
                {
                    literal.Append('}');
                    index += 2;
                    continue;
                }
                if (c != '{')
                {
                    literal.Append(c);
                    index++;
                    continue;
                }
                int close = format.IndexOf('}', index + 1);
                if (close < 0)
                {
                    parts = null;
                    problem = $"the format '{format}' has a '{{' that is not closed (write '{{{{' for a brace).";
                    return false;
                }
                string token = format.Substring(index + 1, close - index - 1);
                string name = token;
                string numberFormat = null;
                int colon = token.IndexOf(':');
                if (colon >= 0)
                {
                    name = token.Substring(0, colon);
                    numberFormat = token.Substring(colon + 1);
                }
                name = name.Trim();
                if (literal.Length > 0)
                {
                    list.Add(new Part(PartKind.Literal, literal.ToString()));
                    literal.Clear();
                }
                switch (name)
                {
                    case "label": list.Add(new Part(PartKind.Label, null)); break;
                    case "channel": list.Add(new Part(PartKind.Channel, null)); break;
                    case "number": list.Add(new Part(PartKind.Number, numberFormat)); break;
                    case "count": list.Add(new Part(PartKind.Count, numberFormat)); break;
                    case "start": list.Add(new Part(PartKind.Start, numberFormat)); break;
                    case "duration": list.Add(new Part(PartKind.Duration, numberFormat)); break;
                    default:
                    {
                        int attribute = info.AttributeIndex(name);
                        if (attribute < 0)
                        {
                            parts = null;
                            problem = $"'{info.Name}' has no attribute '{name}' (it has: {Listed(info.Attributes)}; "
                                      + "and every stream has label, channel, number, count, start, duration).";
                            return false;
                        }
                        list.Add(new Part(PartKind.Attribute, numberFormat, attribute));
                        break;
                    }
                }
                if (numberFormat != null && !TryFormat(numberFormat))
                {
                    parts = null;
                    problem = $"'{numberFormat}' in '{{{token}}}' is not a number format (for example 0, 0.0 or 00).";
                    return false;
                }
                index = close + 1;
            }
            if (literal.Length > 0)
                list.Add(new Part(PartKind.Literal, literal.ToString()));
            parts = list.ToArray();
            return true;
        }

        private static bool TryFormat(string numberFormat)
        {
            try
            {
                _ = 1.5.ToString(numberFormat, CultureInfo.InvariantCulture);
                _ = 1.ToString(numberFormat, CultureInfo.InvariantCulture);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private static string Listed(string[] names) => names.Length == 0 ? "none" : string.Join(", ", names);
    }
}
