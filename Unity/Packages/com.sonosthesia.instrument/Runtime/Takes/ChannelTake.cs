using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// A take (Design §10, D13): the streams of a channel as they were, so that they can be played
    /// again exactly. The schema's name and fields, then each stream with its begin, its end and
    /// its reason, and its row of values at each step, times in seconds from the take's start.
    /// Stored as JSON. Allocating: for tests, fixtures and the comparison scene.
    /// </summary>
    [Serializable]
    public sealed class ChannelTake
    {
        [Serializable]
        public sealed class Row
        {
            public double time;
            public float[] values;
        }

        [Serializable]
        public sealed class Stream
        {
            public double begin;
            /// <summary>−1 while not ended (the take stopped first).</summary>
            public double end = -1;
            public StreamEndReason reason;
            public List<Row> rows = new();

            public bool Ended => end >= 0;
        }

        public string schema;
        /// <summary>"name:type:mode" for each field, as a hub row spells them.</summary>
        public string[] fields = Array.Empty<string>();
        public int width;
        public double duration;
        public string notes = "";
        public List<Stream> streams = new();

        public static ChannelTake For(ChannelSchema channelSchema)
        {
            ChannelTake take = new() { schema = channelSchema.Name, width = channelSchema.Width };
            take.fields = new string[channelSchema.FieldCount];
            for (int i = 0; i < take.fields.Length; i++) take.fields[i] = channelSchema[i].ToString();
            return take;
        }

        /// <summary>Whether a schema has the fields of this take at the same places (it may have more after them).</summary>
        public bool Fits(ChannelSchema channelSchema, out string problem)
        {
            problem = null;
            if (channelSchema == null)
            {
                problem = "No schema.";
                return false;
            }
            if (channelSchema.FieldCount < fields.Length)
            {
                problem = $"The take has {fields.Length} fields and the channel '{channelSchema.Name}' {channelSchema.FieldCount}.";
                return false;
            }
            for (int i = 0; i < fields.Length; i++)
            {
                if (channelSchema[i].ToString() == fields[i]) continue;
                problem = $"Field {i + 1} of the take is '{fields[i]}', of the channel '{channelSchema[i]}'.";
                return false;
            }
            return true;
        }

        public string ToJson(bool pretty = false) => JsonUtility.ToJson(this, pretty);

        public static ChannelTake FromJson(string json) => string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<ChannelTake>(json);

        public static ChannelTake FromAsset(TextAsset asset) => asset != null ? FromJson(asset.text) : null;

        /// <summary>The time of the first begin and of the last end or row.</summary>
        public void Bounds(out double first, out double last)
        {
            first = double.MaxValue;
            last = 0;
            foreach (Stream s in streams)
            {
                first = Math.Min(first, s.begin);
                last = Math.Max(last, s.Ended ? s.end : s.begin);
                if (s.rows.Count > 0) last = Math.Max(last, s.rows[^1].time);
            }
            if (first == double.MaxValue) first = 0;
        }
    }
}
