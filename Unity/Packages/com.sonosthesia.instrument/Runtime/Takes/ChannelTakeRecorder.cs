using System;
using System.Collections.Generic;
using Sonosthesia.Channels;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// Records a channel into a <see cref="ChannelTake"/> (D13), as a listener: each begin with
    /// its values, the values of every live stream at each step, each end with its reason and its
    /// final values. Times are from the start of the recording. Allocates as it records: a tool,
    /// not a part of the path from a contact to a sound.
    /// </summary>
    public sealed class ChannelTakeRecorder : IChannelListener
    {
        private readonly Dictionary<int, ChannelTake.Stream> _byStrand = new();
        private ControlChannel _channel;
        private double _origin = double.NaN;

        public ChannelTake Take { get; private set; }
        public bool IsRecording => _channel != null;

        /// <summary>Starts recording a channel; the take's time 0 is the channel's next step, or <paramref name="origin"/>.</summary>
        public void Start(ControlChannel channel, double? origin = null)
        {
            Stop();
            _channel = channel ?? throw new ArgumentNullException(nameof(channel));
            Take = ChannelTake.For(channel.Schema);
            _origin = origin ?? double.NaN;
            _byStrand.Clear();
            channel.AddListener(this);
        }

        /// <summary>Stops recording; the take keeps the streams that did not end as not ended.</summary>
        public ChannelTake Stop()
        {
            if (_channel != null)
            {
                _channel.RemoveListener(this);
                if (Take != null && !double.IsNaN(_origin)) Take.duration = Math.Max(Take.duration, _channel.FrameTime - _origin);
            }
            _channel = null;
            _byStrand.Clear();
            return Take;
        }

        private double Time(double absolute)
        {
            if (double.IsNaN(_origin)) _origin = _channel.FrameTime;
            return absolute - _origin;
        }

        private void AddRow(ChannelTake.Stream stream, ControlChannel channel, int strand, double time)
        {
            ReadOnlySpan<float> values = channel.Values(strand);
            stream.rows.Add(new ChannelTake.Row { time = time, values = values.ToArray() });
        }

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            if (channel != _channel) return;
            StreamView view = channel.View(strand);
            ChannelTake.Stream stream = new() { begin = Time(view.BeginTime) };
            AddRow(stream, channel, strand, stream.begin);
            Take.streams.Add(stream);
            _byStrand[strand] = stream;
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            if (channel != _channel || !_byStrand.TryGetValue(strand, out ChannelTake.Stream stream)) return;
            StreamView view = channel.View(strand);
            stream.end = Time(view.EndTime);
            stream.reason = reason;
            AddRow(stream, channel, strand, stream.end);
            _byStrand.Remove(strand);
            Take.duration = Math.Max(Take.duration, stream.end);
        }

        void IChannelListener.OnFree(ControlChannel channel, int strand) { }

        void IChannelListener.OnStepped(ControlChannel channel)
        {
            if (channel != _channel) return;
            double time = Time(channel.FrameTime);
            foreach (KeyValuePair<int, ChannelTake.Stream> pair in _byStrand)
            {
                ChannelTake.Stream stream = pair.Value;
                if (stream.rows.Count > 0 && stream.rows[^1].time >= time) continue; // the row of the begin
                AddRow(stream, channel, pair.Key, time);
            }
            Take.duration = Math.Max(Take.duration, time);
        }
    }
}
