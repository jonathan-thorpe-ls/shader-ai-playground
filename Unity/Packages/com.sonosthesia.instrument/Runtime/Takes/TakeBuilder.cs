using System;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// Writes a take in code (plan M5, M6): streams of a schema with their values set by field
    /// name, a row at the begin, one per frame while held and one at the end. For the tests and
    /// measurements that need the same contacts every time with one quantity changed.
    /// </summary>
    public sealed class TakeBuilder
    {
        /// <summary>The values of one row, set by field name.</summary>
        public readonly struct Values
        {
            private readonly ChannelSchema _schema;
            private readonly float[] _row;

            internal Values(ChannelSchema schema, float[] row)
            {
                _schema = schema;
                _row = row;
            }

            public Values Set(string field, float value)
            {
                ChannelFieldHandle h = Handle(field);
                _row[h.Offset] = value;
                return this;
            }

            public Values Set(string field, Vector2 value)
            {
                ChannelFieldHandle h = Handle(field);
                _row[h.Offset] = value.x;
                if (h.Width > 1) _row[h.Offset + 1] = value.y;
                return this;
            }

            public Values Set(string field, Vector3 value)
            {
                ChannelFieldHandle h = Handle(field);
                _row[h.Offset] = value.x;
                if (h.Width > 1) _row[h.Offset + 1] = value.y;
                if (h.Width > 2) _row[h.Offset + 2] = value.z;
                return this;
            }

            private ChannelFieldHandle Handle(string field)
            {
                ChannelFieldHandle h = _schema.GetHandle(field);
                if (!h.IsValid) throw new ArgumentException($"'{field}' is not a field of '{_schema.Name}'.");
                return h;
            }
        }

        private readonly ChannelSchema _schema;

        public TakeBuilder(ChannelSchema schema, double frame = 1.0 / 60.0)
        {
            _schema = schema ?? throw new ArgumentNullException(nameof(schema));
            Frame = frame;
            Take = ChannelTake.For(schema);
        }

        public ChannelTake Take { get; }
        public double Frame { get; }

        /// <summary>
        /// A stream from <paramref name="begin"/> to <paramref name="end"/> (seconds). <paramref name="fill"/>
        /// sets a row's values given the seconds since the begin and the row's index; each row starts
        /// as a copy of the one before, so set only what changes.
        /// </summary>
        public TakeBuilder Stream(double begin, double end, Action<double, Values> fill, StreamEndReason reason = StreamEndReason.Released)
        {
            ChannelTake.Stream stream = new() { begin = begin, end = end, reason = reason };
            float[] row = new float[_schema.Width];
            for (double t = begin;; t += Frame)
            {
                double at = Math.Min(t, end);
                fill?.Invoke(at - begin, new Values(_schema, row));
                stream.rows.Add(new ChannelTake.Row { time = at, values = (float[])row.Clone() });
                if (at >= end) break;
            }
            Take.streams.Add(stream);
            Take.duration = Math.Max(Take.duration, end);
            return this;
        }

        /// <summary>A stream that does not change while held.</summary>
        public TakeBuilder Hold(double begin, double seconds, Action<Values> fill) =>
            Stream(begin, begin + seconds, (t, v) => { if (t == 0) fill(v); });
    }
}
