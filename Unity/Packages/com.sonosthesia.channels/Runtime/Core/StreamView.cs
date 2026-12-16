using System;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// One stream of a channel, read in place (Design §7): its identifier, phase, built-in values
    /// and fields by handle. Handlers and listeners are given one. Valid until the channel's next
    /// step.
    /// </summary>
    public readonly struct StreamView
    {
        private readonly ControlChannel _channel;
        private readonly int _strand;

        public StreamView(ControlChannel channel, int strand)
        {
            _channel = channel;
            _strand = strand;
        }

        public ControlChannel Channel => _channel;
        public int Strand => _strand;
        public bool IsValid => _channel != null && _strand >= 0 && _strand < _channel.Capacity;

        private ref readonly StrandState State => ref _channel.StrandAt(_strand);

        public StreamId Id => State.Id;
        public StreamId Parent => State.Parent;
        public StrandPhase Phase => State.Phase;
        public double BeginTime => State.BeginTime;
        public double EndTime => State.EndTime;
        public StreamEndReason EndReason => State.EndReason;
        public int Generation => State.Generation;
        public bool IsLive => State.Phase == StrandPhase.Live;
        public bool IsReleased => State.Phase == StrandPhase.Released;

        /// <summary>1 while live.</summary>
        public float Gate => State.Phase == StrandPhase.Live ? 1f : 0f;
        /// <summary>1 while live or released.</summary>
        public float Active => State.Phase != StrandPhase.Free ? 1f : 0f;
        /// <summary>Seconds from the begin to the channel's last step.</summary>
        public float Age => State.Phase == StrandPhase.Free ? 0f : (float)Math.Max(0.0, _channel.FrameTime - State.BeginTime);
        /// <summary>Seconds from the end to the channel's last step; 0 before the end.</summary>
        public float Release => State.Phase == StrandPhase.Released ? (float)Math.Max(0.0, _channel.FrameTime - State.EndTime) : 0f;
        /// <summary>The length of this stream's tail.</summary>
        public float Tail => (float)_channel.TailOf(_strand);
        /// <summary>How far the tail has run, 0 to 1; 0 while live, 1 at once for a stream with no tail.</summary>
        public float TailProgress
        {
            get
            {
                if (State.Phase != StrandPhase.Released) return 0f;
                float tail = Tail;
                return tail <= 0f ? 1f : Mathf.Clamp01(Release / tail);
            }
        }

        public float GetBuiltIn(StreamBuiltIn value) => value switch
        {
            StreamBuiltIn.Gate => Gate,
            StreamBuiltIn.Active => Active,
            StreamBuiltIn.Age => Age,
            StreamBuiltIn.Release => Release,
            _ => 0f
        };

        public ReadOnlySpan<float> Values => _channel.Values(_strand);

        /// <summary>The floats of one field, as many as it is wide; empty for a handle that does not fit.</summary>
        public ReadOnlySpan<float> Field(ChannelFieldHandle field) =>
            field.IsValid && field.Offset + field.Width <= _channel.Width ? Values.Slice(field.Offset, field.Width) : default;

        /// <summary>The begin's time relative to the channel's last step (≤ 0 in the frame of the begin).</summary>
        public double BeginOffset => State.BeginTime - _channel.FrameTime;

        /// <summary>The end's time relative to the channel's last step; meaningful once released.</summary>
        public double EndOffset => State.EndTime - _channel.FrameTime;

        public float GetFloat(ChannelFieldHandle field) =>
            field.IsValid && field.Offset < _channel.Width ? Values[field.Offset] : 0f;

        public int GetId(ChannelFieldHandle field) => (int)GetFloat(field);

        public Vector2 GetVector2(ChannelFieldHandle field)
        {
            if (!Fits(field, 2)) return default;
            ReadOnlySpan<float> v = Values.Slice(field.Offset, 2);
            return new Vector2(v[0], v[1]);
        }

        public Vector3 GetVector3(ChannelFieldHandle field)
        {
            if (!Fits(field, 3)) return default;
            ReadOnlySpan<float> v = Values.Slice(field.Offset, 3);
            return new Vector3(v[0], v[1], v[2]);
        }

        public Quaternion GetQuaternion(ChannelFieldHandle field)
        {
            if (!Fits(field, 4)) return Quaternion.identity;
            ReadOnlySpan<float> v = Values.Slice(field.Offset, 4);
            return new Quaternion(v[0], v[1], v[2], v[3]);
        }

        public Color GetColor(ChannelFieldHandle field)
        {
            if (!Fits(field, 4)) return default;
            ReadOnlySpan<float> v = Values.Slice(field.Offset, 4);
            return new Color(v[0], v[1], v[2], v[3]);
        }

        private bool Fits(ChannelFieldHandle field, int width) =>
            field.IsValid && field.Width >= width && field.Offset + width <= _channel.Width;

        public override string ToString() =>
            _channel == null ? "no stream" : $"{_channel.Name}[{_strand}] {Id} {Phase}";
    }
}
