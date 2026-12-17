using System;
using System.Collections.Generic;
using R3;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Reactive;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos.Reactive
{
    /// <summary>
    /// A rule written with R3 (Control Channels Phase 3, scene <c>7 Double Tap</c>): two touches
    /// that begin on one pad within <see cref="window"/> seconds begin a stream on a second channel,
    /// which lasts as long as the second touch. It reads the touch channel through
    /// <c>ObserveStreams</c> and writes the second channel through <c>WriteStreams</c>, the
    /// adapter's two ends.
    /// <para>
    /// The window is measured on the channel's clock, the begin times of the streams, not on a
    /// timer: a test that drives the hub's manual clock is the rule's fake time, and the rule gives
    /// the same answer at any frame rate.
    /// </para>
    /// </summary>
    public sealed class DoubleTapRule : MonoBehaviour
    {
        [SerializeField] private string input = "touch";
        [SerializeField] private string output = "double";
        [SerializeField] private string valueField = "level";
        [Tooltip("Two begins on one pad this close (s) are a double tap.")]
        [SerializeField] private float window = 0.3f;

        private readonly ChannelBinding _input = new();
        private readonly ChannelBinding _output = new();
        private readonly Dictionary<int, double> _lastBegin = new();
        private IDisposable _subscription;
        private ChannelFieldHandle _source;

        public float Window => window;
        public int DoubleTaps { get; private set; }
        public bool IsConnected => _subscription != null;

        public void Configure(string inputChannel, string outputChannel, string field, float seconds)
        {
            input = inputChannel;
            output = outputChannel;
            valueField = field;
            window = seconds;
            Disconnect();
        }

        /// <summary>Subscribes once both channels are found; Play Mode calls it each frame until then, a test once.</summary>
        public bool Connect()
        {
            if (_subscription != null) return true;
            if (!_input.Refresh(this, input) || !_output.Refresh(this, output)) return false;
            ControlChannel touch = _input.Channel;
            _source = touch.Schema.TryGetHandle(ChannelSchemas.TouchFields.Source, out ChannelFieldHandle source) ? source : default;
            Observable<Observable<float>> doubles = touch.ObserveStreams()
                .Where(IsSecondTap)
                .Select(stream => Observable.Return(1f).Concat(stream.Updated.Select(_ => 1f)));
            _subscription = _output.Channel.WriteStreams(doubles, valueField);
            return true;
        }

        public void Disconnect()
        {
            _subscription?.Dispose();
            _subscription = null;
            _lastBegin.Clear();
        }

        private bool IsSecondTap(ChannelStream stream)
        {
            int pad = stream.View.GetId(_source);
            double time = stream.BeginTime;
            if (_lastBegin.TryGetValue(pad, out double last) && time - last <= window)
            {
                _lastBegin.Remove(pad); // a third tap starts a new pair
                DoubleTaps++;
                return true;
            }
            _lastBegin[pad] = time;
            return false;
        }

        private void Update()
        {
            if (_subscription == null) Connect();
        }

        private void OnDisable() => Disconnect();
    }
}
