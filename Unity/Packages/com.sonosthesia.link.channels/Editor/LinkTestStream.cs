using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// A test stream (plan of Phase 5, D13): one stream of a second on a channel, in Play Mode, to see
    /// and hear what follows it with no script. Its changing fields rise to the top of their range
    /// and fall back; its fixed ones have the values given, or the middle of their range.
    /// </summary>
    public sealed class LinkTestStream
    {
        public const double Seconds = 1.0;

        private static readonly List<LinkTestStream> s_running = new();

        private readonly ControlChannel _channel;
        private readonly LinkGraphSchema _schema;
        private readonly ChannelFieldHandle[] _handles;
        private readonly float[] _values = new float[4];
        private ChannelWriter _writer;
        private StreamId _id;
        private double _begin;

        private LinkTestStream(LinkSceneModel.Channel c)
        {
            _channel = c.Live;
            _schema = c.Schema;
            _handles = new ChannelFieldHandle[_schema.Fields.Count];
            for (int i = 0; i < _handles.Length; i++) _handles[i] = _channel.Schema[i].Handle;
        }

        /// <summary>Why a channel takes no test stream now, or null.</summary>
        public static string WhyNot(LinkSceneModel.Channel c) =>
            !Application.isPlaying ? "Enter Play Mode first: streams pass only there."
            : c.WriterOperation != null ? $"'{c.Name}' is written by '{c.WriterOperation.name}', and an operation is a channel's only writer. Send the test on the channel it reads."
            : null;

        /// <summary>Begins a test stream; <paramref name="fixedValues"/> gives the first number of a fixed field by its name.</summary>
        public static LinkTestStream Start(LinkSceneModel.Channel c, IReadOnlyDictionary<string, float> fixedValues = null)
        {
            if (WhyNot(c) is { } why) throw new InvalidOperationException(why);
            LinkTestStream t = new(c);
            t._writer = t._channel.CreateWriter(t);
            t._begin = t._channel.Now;
            t._id = t._writer.Begin();
            for (int i = 0; i < t._handles.Length; i++)
            {
                LinkGraphField f = t._schema.Fields[i];
                if (f.Mode != LinkGraphMode.Fixed) continue;
                float? given = fixedValues != null && fixedValues.TryGetValue(f.Name, out float v) ? v : null;
                t.Set(i, 0.5f, given);
            }
            t.Write(0.0);
            if (s_running.Count == 0) EditorApplication.update += TickAll;
            s_running.Add(t);
            return t;
        }

        /// <summary>The value a fixed field has when none is typed: the middle of its range, and 1 for an identifier.</summary>
        public static float DefaultOf(LinkGraphField f)
        {
            if (f.Type == LinkGraphType.Id) return 1f;
            LinkRange r = f.Range ?? LinkCompiledGraph.NoneDeclared;
            return (r.Least + r.Most) * 0.5f;
        }

        /// <summary>0 at the begin and the end, 1 half way.</summary>
        public static float Swell(double age) => age <= 0.0 || age >= Seconds ? 0f : (float)Math.Sin(Math.PI * age / Seconds);

        /// <summary>Moves the streams in flight on; each update of the Editor.</summary>
        public static void TickAll()
        {
            for (int i = s_running.Count - 1; i >= 0; i--)
                if (!s_running[i].Tick())
                    s_running.RemoveAt(i);
            if (s_running.Count == 0) EditorApplication.update -= TickAll;
        }

        private bool Tick()
        {
            double age = _channel.Now - _begin;
            // Play Mode ended, the channel was made again, or the clock went back.
            if (!Application.isPlaying || age < 0.0)
            {
                _writer.Release(StreamEndReason.SourceLost);
                return false;
            }
            if (age < Seconds)
            {
                if (_writer.IsLive(_id)) Write(age);
                return true;
            }
            Write(Seconds);
            for (int i = 0; i < _handles.Length; i++)
                if (_schema.Fields[i].Mode == LinkGraphMode.Final)
                    Set(i, 0.5f, null);
            _writer.End(_id);
            _writer.Release(StreamEndReason.Released);
            return false;
        }

        private void Write(double age)
        {
            float level = Swell(age);
            for (int i = 0; i < _handles.Length; i++)
                if (_schema.Fields[i].Mode == LinkGraphMode.Changing)
                    Set(i, level, null);
        }

        private void Set(int field, float level, float? given)
        {
            LinkGraphField f = _schema.Fields[field];
            LinkRange r = f.Range ?? LinkCompiledGraph.NoneDeclared;
            float v = given ?? (f.Type == LinkGraphType.Id ? DefaultOf(f) : r.Least + (r.Most - r.Least) * level);
            for (int k = 0; k < f.Width; k++) _values[k] = v;
            if (f.Type == LinkGraphType.Quaternion) (_values[0], _values[1], _values[2], _values[3]) = (0f, 0f, 0f, 1f);
            else if (f.Type == LinkGraphType.Colour) _values[3] = 1f;
            _writer.Set(_id, _handles[field], _values.AsSpan(0, f.Width));
        }
    }
}
