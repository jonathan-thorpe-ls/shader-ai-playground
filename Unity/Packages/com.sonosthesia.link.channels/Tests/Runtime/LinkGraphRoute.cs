using System;
using System.Collections.Generic;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Tests;

namespace Sonosthesia.Link.Channels.Tests
{
    /// <summary>
    /// A mapping graph as the work of a route of the <see cref="ScriptedHub"/> (Link Phase 4 M8):
    /// the hub's engine, ported (<see cref="LinkGraphRun"/>), between two channel feeds, so that a
    /// test sees what a graph in the hub would send. Here rather than beside the scripted hub,
    /// which refers to the client and the MIDI core alone.
    /// </summary>
    public sealed class LinkGraphRoute : ILinkRouteWork
    {
        private readonly LinkGraphRecords _records = new();
        private readonly Dictionary<uint, float[]> _rows = new();
        private readonly float[] _defaults;

        public LinkGraphRun Run { get; }
        public LinkGraphSchema From { get; }
        public LinkGraphSchema To { get; }

        public LinkGraphRoute(LinkGraph graph, LinkChannelDescription from, LinkChannelDescription to, LinkGraphRouteSettings settings = null)
        {
            From = SchemaOf(from);
            To = SchemaOf(to);
            Run = new LinkGraphRun(graph, From, To, settings);
            _defaults = new float[From.Width];
            From.WriteDefaults(_defaults);
        }

        /// <summary>A route of <paramref name="hub"/> from one channel feed to another, worked by a graph.</summary>
        public static LinkGraphRoute Add(ScriptedHub hub, ScriptedHub.Feed from, ScriptedHub.Feed to, LinkGraph graph, LinkGraphRouteSettings settings = null, string name = null)
        {
            LinkGraphRoute work = new(graph, from.Channel, to.Channel, settings);
            hub.AddRoute(from, to, work, name);
            return work;
        }

        /// <summary>A channel's description as a graph sees it: its fields, and the ranges it declares, else the table's.</summary>
        public static LinkGraphSchema SchemaOf(LinkChannelDescription d)
        {
            List<(string, LinkGraphType, LinkGraphMode)> fields = new();
            foreach (LinkChannelField f in d.Fields) fields.Add((f.Name, (LinkGraphType)(byte)f.Type, (LinkGraphMode)(byte)f.Mode));
            LinkGraphSchema s = new(d.Schema, fields);
            for (int i = 0; i < d.Fields.Count; i++)
                if (d.TryGetRange(i, out float least, out float most))
                    s.Fields[i].Range = new LinkRange(least, most);
            return LinkSchemaRanges.Apply(s);
        }

        public void OnStreams(LinkStreams input, LinkStreams output)
        {
            _records.Clear();
            foreach (LinkStreamRecord rec in input.Records)
            {
                long time = input.BaseTime + rec.Offset;
                if (rec.Kind == LinkStreamKind.Begin) _rows[rec.Stream] = (float[])_defaults.Clone();
                if (!_rows.TryGetValue(rec.Stream, out float[] row)) continue;
                foreach (LinkStreamField f in rec.Fields)
                {
                    if (f.Index >= From.Fields.Count || f.Values == null) continue;
                    LinkGraphField field = From.Fields[f.Index];
                    Array.Copy(f.Values, 0, row, field.Offset, Math.Min(field.Width, f.Values.Length));
                }
                switch (rec.Kind)
                {
                    case LinkStreamKind.Begin:
                        Run.OnBegin(rec.Stream, time, row, _records);
                        break;
                    case LinkStreamKind.Set:
                        Run.OnSet(rec.Stream, time, row, _records);
                        break;
                    case LinkStreamKind.End:
                        Run.OnEnd(rec.Stream, time, row, rec.Reason, _records);
                        _rows.Remove(rec.Stream);
                        break;
                }
            }
            Give(output);
        }

        public void OnTick(long now, LinkStreams output)
        {
            if (!Run.TickDue(now)) return;
            _records.Clear();
            Run.OnTick(now, _records);
            Give(output);
        }

        public void EndAll(long now, byte reason, LinkStreams output)
        {
            _records.Clear();
            Run.EndAll(now, reason, _records);
            _rows.Clear();
            Give(output);
        }

        private void Give(LinkStreams output)
        {
            foreach (LinkGraphRecord r in _records.Records)
            {
                LinkStreamRecord o = new()
                {
                    Kind = (byte)r.Kind,
                    Stream = r.Stream,
                    Offset = (uint)Math.Max(0, r.Time - output.BaseTime),
                    Reason = r.Reason
                };
                for (int k = 0; k < r.FieldCount; k++)
                {
                    LinkGraphRecordField f = _records.FieldOf(r, k);
                    float[] v = new float[f.Width];
                    for (int q = 0; q < f.Width; q++) v[q] = _records.Value(f, q);
                    o.Fields.Add(new LinkStreamField { Index = (byte)f.Index, Values = v });
                }
                output.Records.Add(o);
            }
            _records.Clear();
        }
    }
}
