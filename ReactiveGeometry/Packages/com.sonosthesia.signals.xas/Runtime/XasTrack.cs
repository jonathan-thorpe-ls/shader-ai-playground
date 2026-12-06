using System;
using System.Collections.Generic;
using Sonosthesia.Xas;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas
{
    [TrackColor(0.18f, 0.62f, 0.88f)]
    [TrackClipType(typeof(XasPlayableAsset))]
    [TrackBindingType(typeof(ControlSignalTarget))]
    public sealed class XasTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            return ScriptPlayable<XasTrackMixerBehaviour>.Create(graph, inputCount);
        }
    }

    /// <summary>
    /// XAS source. Blends continuous values across clips with the Timeline
    /// weights (clip gain scales values), reports peak starts as events with
    /// sub-frame offsets, and shares one reader per XAS asset.
    /// </summary>
    public sealed class XasTrackMixerBehaviour : PlayableBehaviour, IControlSource
    {
        private const int EventBufferCapacity = 2048;

        private readonly Dictionary<XasAnalysisAsset, XasReader> _readers = new();
        private readonly HashSet<XasAnalysisAsset> _failedAssets = new();
        private readonly XasPeakEvent[] _events = new XasPeakEvent[EventBufferCapacity];
        private readonly float[] _active = new float[XasControlSignals.ChannelCount];
        private readonly ControlInputHandle[] _handles =
            new ControlInputHandle[XasControlSignals.ContinuousCount + XasControlSignals.ChannelCount * XasControlSignals.EntriesPerChannel];

        private ControlSignalTarget _target;
        private ControlSourceBinding _binding;
        private ControlPlaybackTracker _tracker;

        public ReadOnlySpan<ControlInputDescriptor> Schema => XasControlSignals.Schema;
        public ControlSourceBinding Binding => _binding;
        public int ReaderCount => _readers.Count;

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var target = playerData as ControlSignalTarget;
            if (target != _target)
                Bind(target);
            if (_binding == null)
                return;

            ControlFrameHeader header = _tracker.Advance(playable.GetTime(), info.deltaTime);
            _binding.BeginFrame();
            int inputCount = playable.GetInputCount();
            for (int inputIndex = 0; inputIndex < inputCount; inputIndex++)
            {
                Playable input = playable.GetInput(inputIndex);
                var clipPlayable = (ScriptPlayable<XasPlayableBehaviour>)input;
                XasPlayableBehaviour behaviour = clipPlayable.GetBehaviour();
                float weight = playable.GetInputWeight(inputIndex);
                if (behaviour == null || behaviour.Clip == null || weight <= 0f)
                {
                    behaviour?.ResetPlayback();
                    continue;
                }
                Sample(behaviour, input.GetTime(), weight, header);
            }

            _binding.Submit(header);
        }

        private bool Sample(XasPlayableBehaviour behaviour, double clipTime, float weight, in ControlFrameHeader header)
        {
            XasPlayableAsset clip = behaviour.Clip;
            XasReader reader = GetReader(clip.Source, behaviour);
            if (reader == null)
                return false;

            double speed = Math.Max(clip.PlaybackSpeed, 0.001);
            double sourceTime = clip.SourceTrimSeconds + clipTime * speed;
            float gain = clip.Gain;

            try
            {
                if (reader.TryEvaluateContinuous(sourceTime, out XasContinuousFrame frame))
                {
                    _binding.SetContinuous(_handles[0], frame.Rms * gain, weight);
                    _binding.SetContinuous(_handles[1], frame.Lows * gain, weight);
                    _binding.SetContinuous(_handles[2], frame.Mids * gain, weight);
                    _binding.SetContinuous(_handles[3], frame.Highs * gain, weight);
                    _binding.SetContinuous(_handles[4], frame.Centroid * gain, weight);
                }

                if (clip.IncludeEvents)
                    SampleEvents(reader, behaviour, sourceTime, speed, gain, weight, header);
            }
            catch (Exception exception)
            {
                if (!behaviour.ErrorLogged)
                {
                    behaviour.ErrorLogged = true;
                    Debug.LogError($"Failed to sample XAS asset '{clip.Source.DisplayName}': {exception.Message}");
                }
                return false;
            }

            behaviour.PreviousSourceTime = sourceTime;
            behaviour.HasPrevious = true;
            return true;
        }

        private void SampleEvents(
            XasReader reader,
            XasPlayableBehaviour behaviour,
            double sourceTime,
            double speed,
            float gain,
            float weight,
            in ControlFrameHeader header)
        {
            // Start detection window. Forward, continuous: (previous, time].
            // Discontinuity: [time, time] inclusive, so events at clip start,
            // t = 0 and the first frame after a loop fire (review B7).
            bool forward = header.Direction == ControlPlaybackDirection.Forward;
            bool detectStarts;
            bool inclusive;
            double windowStart;
            if (header.IsDiscontinuous)
            {
                detectStarts = true;
                inclusive = true;
                windowStart = sourceTime;
            }
            else if (!forward)
            {
                detectStarts = false;
                inclusive = false;
                windowStart = sourceTime;
            }
            else if (behaviour.HasPrevious)
            {
                detectStarts = true;
                inclusive = false;
                windowStart = behaviour.PreviousSourceTime;
            }
            else
            {
                // The clip became active during forward playback.
                detectStarts = true;
                inclusive = true;
                windowStart = Math.Max(behaviour.Clip.SourceTrimSeconds, sourceTime - header.DeltaTime * speed);
            }

            double queryStart = Math.Min(windowStart, sourceTime);
            int count = reader.GetEventsOverlapping(queryStart, sourceTime, _events);
            Array.Clear(_active, 0, _active.Length);
            float maximumOffset = (float)Math.Max(header.DeltaTime, 0);
            for (int index = 0; index < count; index++)
            {
                XasPeakEvent peak = _events[index];
                int channel = (int)peak.Channel;
                if ((uint)channel >= XasControlSignals.ChannelCount)
                    continue;
                if (peak.StartSeconds <= sourceTime && peak.EndSeconds > sourceTime)
                    _active[channel] = Math.Max(_active[channel], peak.Strength * gain);

                if (!detectStarts || peak.StartSeconds > sourceTime)
                    continue;
                bool started = inclusive ? peak.StartSeconds >= windowStart : peak.StartSeconds > windowStart;
                if (!started)
                    continue;
                // A started event's payload comes only from that event (review B6).
                float offset = Mathf.Clamp((float)((peak.StartSeconds - sourceTime) / speed), -maximumOffset, 0f);
                int entry = XasControlSignals.FirstChannelEntry + channel * XasControlSignals.EntriesPerChannel;
                _binding.AddEvent(_handles[entry], offset, peak.Strength * gain);
                _binding.AddEvent(_handles[entry + 1], offset, peak.Magnitude);
            }

            for (int channel = 0; channel < XasControlSignals.ChannelCount; channel++)
            {
                int entry = XasControlSignals.FirstChannelEntry + channel * XasControlSignals.EntriesPerChannel;
                _binding.SetContinuous(_handles[entry + 2], _active[channel], weight);
            }
        }

        private XasReader GetReader(XasAnalysisAsset asset, XasPlayableBehaviour behaviour)
        {
            if (asset == null || !asset.IsValid())
                return null;
            if (_readers.TryGetValue(asset, out XasReader reader))
                return reader;
            if (_failedAssets.Contains(asset))
                return null;
            try
            {
                reader = new XasReader(asset.ResolvePath());
                _readers.Add(asset, reader);
                return reader;
            }
            catch (Exception exception)
            {
                // Read errors are latched: one message per asset per graph.
                _failedAssets.Add(asset);
                behaviour.ErrorLogged = true;
                Debug.LogError($"Failed to open XAS asset '{asset.DisplayName}': {exception.Message}");
                return null;
            }
        }

        private void Bind(ControlSignalTarget target)
        {
            _binding?.Dispose();
            _binding = null;
            _target = target;
            _tracker.Clear();
            if (target == null)
                return;
            _binding = target.Bind(this);
            for (int entry = 0; entry < _handles.Length; entry++)
                _binding.TryGetHandle(XasControlSignals.Schema[entry].Id, out _handles[entry]);
        }

        public override void OnGraphStop(Playable playable)
        {
            _binding?.Clear();
            _tracker.Clear();
        }

        public override void OnPlayableDestroy(Playable playable)
        {
            _binding?.Dispose();
            _binding = null;
            _target = null;
            foreach (XasReader reader in _readers.Values)
                reader.Dispose();
            _readers.Clear();
            _failedAssets.Clear();
        }
    }
}
