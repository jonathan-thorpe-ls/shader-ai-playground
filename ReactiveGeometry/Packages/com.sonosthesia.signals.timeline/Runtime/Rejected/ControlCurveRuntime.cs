using System;
using System.Collections.Generic;
using Sonosthesia.Signals;
using UnityEngine.Playables;

namespace Sonosthesia.Signals.Timeline.Experimental
{
    public sealed class ControlCurveRuntime
    {
        private static readonly float[] EmptyFloats = Array.Empty<float>();
        private static readonly byte[] EmptyBytes = Array.Empty<byte>();

        private readonly Dictionary<ControlSignalId, int> _outputIndices = new();
        private readonly List<ControlSignalDescriptor> _descriptors = new();
        private readonly int[] _outputByChannel =
            new int[ControlCurveValues.ChannelCount];
        private float[] _values;
        private float[] _weights;
        private byte[] _available;
        private double _previousTime = double.NaN;
        private ControlPlaybackDirection _previousDirection =
            ControlPlaybackDirection.Stationary;

        public ControlSignalProfile Profile { get; private set; }
        public string ValidationError { get; private set; }

        public bool Initialize(
            string displayName,
            ControlCurveBinding[] bindings)
        {
            _outputIndices.Clear();
            _descriptors.Clear();
            Array.Fill(_outputByChannel, -1);
            ValidationError = null;

            for (int index = 0;
                 index < (bindings?.Length ?? 0);
                 index++)
            {
                ControlCurveBinding binding = bindings[index];
                if (binding == null || !binding.Enabled)
                    continue;
                if (binding.Channel < 0
                    || binding.Channel >= ControlCurveValues.ChannelCount)
                {
                    ValidationError =
                        $"Control curve channel {binding.Channel} is outside the " +
                        $"supported 0-{ControlCurveValues.ChannelCount - 1} range.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(binding.SignalName))
                {
                    ValidationError =
                        $"Control curve channel {binding.Channel} has no signal name.";
                    return false;
                }
                if (_outputByChannel[binding.Channel] >= 0)
                {
                    ValidationError =
                        $"Control curve channel {binding.Channel} has multiple bindings.";
                    return false;
                }

                ControlSignalId id = ControlSignalId.FromString(binding.SignalName);
                if (_outputIndices.ContainsKey(id))
                {
                    ValidationError =
                        $"Control signal '{binding.SignalName}' has multiple bindings.";
                    return false;
                }

                int outputIndex = _descriptors.Count;
                _outputIndices.Add(id, outputIndex);
                _descriptors.Add(new ControlSignalDescriptor
                {
                    Name = binding.SignalName,
                    Type = ControlSignalType.Continuous
                });
                _outputByChannel[binding.Channel] = outputIndex;
            }

            Profile = new ControlSignalProfile(
                displayName,
                _descriptors.ToArray(),
                Array.Empty<ControlSignalDescriptor>());
            _values = new float[_descriptors.Count];
            _weights = new float[_descriptors.Count];
            _available = new byte[_descriptors.Count];
            ResetFrame();
            return true;
        }

        public void ResetFrame()
        {
            if (_values == null)
                return;
            Array.Clear(_values, 0, _values.Length);
            Array.Clear(_weights, 0, _weights.Length);
            Array.Clear(_available, 0, _available.Length);
        }

        public void Add(IControlCurveValueSource source, float weight)
        {
            if (source == null || weight <= 0f)
                return;
            for (int channel = 0;
                 channel < ControlCurveValues.ChannelCount;
                 channel++)
            {
                int outputIndex = _outputByChannel[channel];
                if (outputIndex < 0 || !source.TryGet(channel, out float value))
                    continue;
                _values[outputIndex] += value * weight;
                _weights[outputIndex] += weight;
            }
        }

        public void Add(
            IControlCurveValueSource source,
            ControlCurveBinding[] bindings,
            float weight)
        {
            if (source == null || weight <= 0f)
                return;
            for (int index = 0; index < (bindings?.Length ?? 0); index++)
            {
                ControlCurveBinding binding = bindings[index];
                if (binding == null || !binding.Enabled
                    || !source.TryGet(binding.Channel, out float value))
                {
                    continue;
                }
                Set(binding.Channel, value, weight);
            }
        }

        public void Set(int channel, float value, float weight = 1f)
        {
            if ((uint)channel >= (uint)_outputByChannel.Length || weight <= 0f)
                return;
            int outputIndex = _outputByChannel[channel];
            if (outputIndex < 0)
                return;
            _values[outputIndex] += value * weight;
            _weights[outputIndex] += weight;
        }

        public ControlSignalFrame Finish(
            double timelineTime,
            double deltaTime)
        {
            for (int index = 0; index < _values.Length; index++)
            {
                if (_weights[index] <= 0f)
                    continue;
                _values[index] /= _weights[index];
                _available[index] = 1;
            }

            double delta = double.IsNaN(_previousTime)
                ? deltaTime
                : timelineTime - _previousTime;
            ControlPlaybackDirection direction = delta > 0
                ? ControlPlaybackDirection.Forward
                : delta < 0
                    ? ControlPlaybackDirection.Reverse
                    : ControlPlaybackDirection.Stationary;
            bool discontinuous = double.IsNaN(_previousTime)
                                 || Math.Abs(delta) > Math.Max(
                                     Math.Abs(deltaTime) * 4,
                                     0.05)
                                 || (_previousDirection == ControlPlaybackDirection.Forward
                                     && direction == ControlPlaybackDirection.Reverse)
                                 || (_previousDirection == ControlPlaybackDirection.Reverse
                                     && direction == ControlPlaybackDirection.Forward);
            _previousTime = timelineTime;
            _previousDirection = direction;

            return new ControlSignalFrame(
                Profile,
                timelineTime,
                delta,
                discontinuous ? ControlPlaybackDirection.Discontinuous
                    : direction,
                discontinuous,
                _values,
                _available,
                EmptyFloats,
                EmptyFloats,
                EmptyBytes);
        }

        public void ResetEvaluationState()
        {
            _previousTime = double.NaN;
            _previousDirection = ControlPlaybackDirection.Stationary;
            ResetFrame();
        }
    }
}
