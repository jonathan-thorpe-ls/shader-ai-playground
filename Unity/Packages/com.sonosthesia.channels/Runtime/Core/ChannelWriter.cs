using System;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// What a source writes through (Design §7): begin, set, end. A struct holding the channel and
    /// an owner tag, made by <see cref="ControlChannel.CreateWriter"/>. Commands are stamped with
    /// the channel's clock, plus an optional offset (≤ 0) when the source knows the time better.
    /// For the main thread only.
    /// </summary>
    public readonly struct ChannelWriter
    {
        private readonly ControlChannel _channel;
        private readonly int _owner;

        internal ChannelWriter(ControlChannel channel, int owner)
        {
            _channel = channel;
            _owner = owner;
        }

        public ControlChannel Channel => _channel;
        public bool IsValid => _channel != null;

        /// <summary>
        /// Begins a stream and returns its identifier at once; the strand is found at the next
        /// step. Values set before that step are the stream's initial values.
        /// </summary>
        public StreamId Begin(double timeOffset = 0, StreamId parent = default) =>
            _channel?.Begin(_owner, timeOffset, parent) ?? StreamId.None;

        public void Set(StreamId id, ChannelFieldHandle field, float value)
        {
            if (_channel == null) return;
            Span<float> values = stackalloc float[1];
            values[0] = value;
            _channel.Set(id, field, values);
        }

        /// <summary>Sets an <see cref="ChannelFieldType.Id"/> field.</summary>
        public void SetId(StreamId id, ChannelFieldHandle field, int value) => Set(id, field, (float)value);

        public void Set(StreamId id, ChannelFieldHandle field, Vector2 value)
        {
            if (_channel == null) return;
            Span<float> values = stackalloc float[2];
            values[0] = value.x;
            values[1] = value.y;
            _channel.Set(id, field, values);
        }

        public void Set(StreamId id, ChannelFieldHandle field, Vector3 value)
        {
            if (_channel == null) return;
            Span<float> values = stackalloc float[3];
            values[0] = value.x;
            values[1] = value.y;
            values[2] = value.z;
            _channel.Set(id, field, values);
        }

        public void Set(StreamId id, ChannelFieldHandle field, Quaternion value)
        {
            if (_channel == null) return;
            Span<float> values = stackalloc float[4];
            values[0] = value.x;
            values[1] = value.y;
            values[2] = value.z;
            values[3] = value.w;
            _channel.Set(id, field, values);
        }

        public void Set(StreamId id, ChannelFieldHandle field, Color value)
        {
            if (_channel == null) return;
            Span<float> values = stackalloc float[4];
            values[0] = value.r;
            values[1] = value.g;
            values[2] = value.b;
            values[3] = value.a;
            _channel.Set(id, field, values);
        }

        /// <summary>Sets a field from raw floats, as many as the field is wide.</summary>
        public void Set(StreamId id, ChannelFieldHandle field, ReadOnlySpan<float> values) =>
            _channel?.Set(id, field, values);

        /// <summary>Ends a stream. An end for a live stream always applies (Design §5.5).</summary>
        public void End(StreamId id, StreamEndReason reason = StreamEndReason.Released, double timeOffset = 0) =>
            _channel?.End(id, reason, timeOffset);

        /// <summary>Ends every stream this writer began that is pending or live (1.x defects 8 and 13).</summary>
        public void EndAll(StreamEndReason reason = StreamEndReason.SourceLost) => _channel?.EndAll(_owner, reason);

        /// <summary>
        /// Ends every stream this writer began that is pending or live, and tells the channel that
        /// this owner no longer writes it. A source calls it when it changes channel or is
        /// disabled, so that a hub does not count it as a writer of that channel (D2).
        /// </summary>
        public void Release(StreamEndReason reason = StreamEndReason.SourceLost) => _channel?.ReleaseWriter(_owner, reason);

        /// <summary>True while the stream is pending or live: false once it ended, was refused or was stolen.</summary>
        public bool IsLive(StreamId id) => _channel != null && _channel.IsLive(id);

        /// <summary>See <see cref="ControlChannel.ExtendTail"/>.</summary>
        public void ExtendTail(StreamId id, double seconds) => _channel?.ExtendTail(id, seconds);
    }

    /// <summary>
    /// A consumer that is told (Design §7, §11.2). Called from the step, in the order the
    /// commands applied: <see cref="OnCapacityChanged"/> if the table grew, <see cref="OnFree"/>
    /// for the tails that ended, each <see cref="OnEnd"/> and <see cref="OnBegin"/> in time order
    /// (with <see cref="OnFree"/> after the end of a stolen strand or of a stream with no tail),
    /// then <see cref="OnStepped"/> once.
    /// </summary>
    public interface IChannelListener
    {
        void OnCapacityChanged(ControlChannel channel, int capacity);
        void OnBegin(ControlChannel channel, int strand);
        void OnEnd(ControlChannel channel, int strand, StreamEndReason reason);
        void OnFree(ControlChannel channel, int strand);
        void OnStepped(ControlChannel channel);
    }
}
