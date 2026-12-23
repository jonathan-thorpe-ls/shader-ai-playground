using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Phase4.Spikes
{
    /// <summary>
    /// Link Phase 4, spike S6 (plan §5.13): an operation outside Control Channels, on
    /// <see cref="FollowOperation"/>'s public and protected members only, that keeps a row of state
    /// for each stream and writes through a tail it lengthens until it lets go, as
    /// <c>LinkGraphMap</c> will.
    /// <para>
    /// Its level attacks linearly to the amplitude (a float field of the input, read at the begin),
    /// holds while the stream lives, and after the input's end decays exponentially from the level
    /// reached. When the decay lets go (below <see cref="Floor"/>) is not known at the end, as it is
    /// not for a graph with a smoothing filter: so <see cref="FollowOperation.KeepUntil"/> asks only
    /// for <see cref="Margin"/> after the end, and each step of the tail asks again for the margin
    /// past the step until the level is under the floor, through the writer's public
    /// <see cref="ChannelWriter.ExtendTail"/>. A tail is never shortened (the channel keeps the
    /// longest asked), so the output is freed within one margin of letting go.
    /// </para>
    /// </summary>
    [AddComponentMenu("")]
    public sealed class SpikeTrackedEnvelope : FollowOperation
    {
        public const float Floor = 1e-3f;

        [SerializeField] private string input = "input";
        [SerializeField] private string output = "output";
        [SerializeField] private float attack = 0.05f;
        [SerializeField] private float decay = 0.1f;
        [SerializeField] private double margin = 0.05;

        public double Margin => margin;

        private ChannelFieldHandle _level;
        private int _amplitudeOffset = -1;

        // The row of state per stream, sized by OnSlotCapacityChanged.
        private float[] _amplitude = Array.Empty<float>();
        private float[] _levelAtEnd = Array.Empty<float>();
        private double[] _letGoAt = Array.Empty<double>();
        private bool[] _released = Array.Empty<bool>();

        /// <summary>Times the tail was lengthened during a step, and streams let go, since enabled.</summary>
        public long Extensions { get; private set; }
        public long LetGo { get; private set; }

        public void Configure(string inputChannel, string outputChannel, float attackSeconds, float decaySeconds, double marginSeconds)
        {
            input = inputChannel;
            output = outputChannel;
            attack = attackSeconds;
            decay = decaySeconds;
            margin = marginSeconds;
            MarkChanged();
        }

        /// <summary>For S6d: how many times this object was enabled, and what the last enable threw.</summary>
        [NonSerialized] public int Enables;
        [NonSerialized] public string LastEnableError;

        protected override void OnEnable()
        {
            Enables++;
            LastEnableError = null;
            try
            {
                base.OnEnable();
            }
            catch (Exception e)
            {
                LastEnableError = $"{e.GetType().Name} in {e.TargetSite?.Name}";
                throw;
            }
        }

        /// <summary>The time the slot's level went under the floor, or NaN while it has not.</summary>
        public double LetGoTime(int slot) => slot < _letGoAt.Length ? _letGoAt[slot] : double.NaN;

        protected override void DeclareChannels(List<string> inputs, List<string> outputs)
        {
            inputs.Add(input);
            outputs.Add(output);
        }

        protected override void OnConfigureFollow(List<string> problems)
        {
            ChannelSchema destination = GetOutput(0).Schema;
            _level = default;
            if (destination.TryGetHandle("level", out ChannelFieldHandle level) && level.Type == ChannelFieldType.Float)
            {
                _level = level;
                ExcludeFromCopy(0, level);
            }
            else problems.Add("The output needs a float field 'level'.");
            _amplitudeOffset = GetInput(0).Schema.TryGetHandle("amplitude", out ChannelFieldHandle a) ? a.Offset : -1;
            OnSlotCapacityChanged(SlotCapacity);
        }

        protected override void OnSlotCapacityChanged(int capacity)
        {
            if (_amplitude.Length >= capacity) return;
            Array.Resize(ref _amplitude, capacity);
            Array.Resize(ref _levelAtEnd, capacity);
            Array.Resize(ref _letGoAt, capacity);
            Array.Resize(ref _released, capacity);
        }

        private float Live(int slot, double time)
        {
            double since = time - BeginTimeOf(slot);
            float shape = attack > 0 ? (float)Math.Min(1.0, Math.Max(0.0, since / attack)) : 1f;
            return shape * _amplitude[slot];
        }

        private float LevelAt(int slot, double time)
        {
            if (!HasEnded(slot)) return Live(slot, time);
            double since = Math.Max(0.0, time - EndTimeOf(slot));
            return _levelAtEnd[slot] * (float)Math.Exp(-since / decay);
        }

        protected override void OnFollowBegin(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            base.OnFollowBegin(slot, stream, writer, id);
            // The row is reset here: the base gives no call when a slot is let go.
            _amplitude[slot] = _amplitudeOffset >= 0 && stream.IsValid ? stream.Values[_amplitudeOffset] : 1f;
            _levelAtEnd[slot] = 0f;
            _letGoAt[slot] = double.NaN;
            _released[slot] = false;
            if (_level.IsValid) writer.Set(id, _level, Live(slot, GetOutput(0).Now));
        }

        protected override void OnFollowEnd(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            base.OnFollowEnd(slot, stream, writer, id);
            _levelAtEnd[slot] = Live(slot, stream.EndTime);
        }

        // Called once, at the end: only a margin, since the time of letting go is not known yet.
        protected override double KeepUntil(int slot, in StreamView stream) => stream.EndTime + margin;

        protected override void OnFollowUpdate(int slot, in StreamView stream, in ChannelWriter writer, StreamId id, double time)
        {
            base.OnFollowUpdate(slot, stream, writer, id, time);
            float level = LevelAt(slot, time);
            if (HasEnded(slot) && !_released[slot])
            {
                if (level < Floor)
                {
                    _released[slot] = true;
                    _letGoAt[slot] = time;
                    LetGo++;
                    level = 0f;
                }
                else
                {
                    // Keep the stream one margin past this step: the tail only grows.
                    writer.ExtendTail(id, time - EndTimeOf(slot) + margin);
                    Extensions++;
                }
            }
            else if (_released[slot]) level = 0f;
            if (_level.IsValid) writer.Set(id, _level, level);
        }
    }
}
