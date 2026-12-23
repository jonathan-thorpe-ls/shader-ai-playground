using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels
{
    public enum EnvelopeMode
    {
        /// <summary>Attack, decay, sustain while the stream lives, release after its end.</summary>
        Hold,
        /// <summary>Attack and decay from the begin, whatever the stream's length.</summary>
        Pulse,
    }

    /// <summary>
    /// Writes a level, one float field of the output, for each stream of its input (Design §9.2,
    /// plan §5.3). The level is a function of the stream's begin time, its end time and the
    /// hub's frame time, each exact within the frame, so the same stream gives the same curve at
    /// any frame rate. At the input's end the output stream's tail is lengthened to the time the
    /// level reaches 0 (the release in <see cref="EnvelopeMode.Hold"/>, the rest of the pulse in
    /// <see cref="EnvelopeMode.Pulse"/>), and the level is written until the strand is freed
    /// (D3). Other fields are copied by name and type. The stages are linear.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Channel Envelope")]
    public sealed class ChannelEnvelope : FollowOperation
    {
        [Tooltip("The channel read.")]
        [SerializeField] private string input = "input";

        [Tooltip("The channel written: a row of the same hub, written by this operation only.")]
        [SerializeField] private string output = "output";

        [Tooltip("The float field of the output that takes the level: a changing field (add it with Added Fields).")]
        [SerializeField] private string field = "level";

        [Tooltip("Hold: attack, decay, sustain while the stream lives, release after its end. Pulse: attack and decay from the begin, whatever the length.")]
        [SerializeField] private EnvelopeMode mode = EnvelopeMode.Hold;

        [Tooltip("Seconds from 0 to 1.")]
        [Min(0f)] [SerializeField] private float attack = 0.01f;

        [Tooltip("Seconds from 1 to the sustain (Hold) or to 0 (Pulse).")]
        [Min(0f)] [SerializeField] private float decay = 0.1f;

        [Tooltip("The level held while the stream lives (Hold).")]
        [Range(0f, 1f)] [SerializeField] private float sustain = 0.7f;

        [Tooltip("Seconds from the level at the end to 0 (Hold).")]
        [Min(0f)] [SerializeField] private float release = 0.3f;

        [Tooltip("Optional: a float field of the input, read at the begin, that multiplies the level (a velocity). Empty for none.")]
        [SerializeField] private string scale = "";

        private ChannelFieldHandle _level;
        [NonSerialized] private int _scaleOffset = -1;
        [NonSerialized] private float[] _scales = Array.Empty<float>();

        public string Input => input;
        public string Output => output;
        public string Field => field;
        public EnvelopeMode Mode => mode;
        public float Attack => attack;
        public float Decay => decay;
        public float Sustain => sustain;
        public float Release => release;
        public string Scale => scale;

        /// <summary>Sets the envelope; for builders and tests.</summary>
        public void Configure(string inputChannel, string outputChannel, EnvelopeMode envelopeMode,
            float attackSeconds, float decaySeconds, float sustainLevel, float releaseSeconds,
            string levelField = "level", string scaleField = "")
        {
            input = inputChannel;
            output = outputChannel;
            mode = envelopeMode;
            attack = Mathf.Max(0f, attackSeconds);
            decay = Mathf.Max(0f, decaySeconds);
            sustain = Mathf.Clamp01(sustainLevel);
            release = Mathf.Max(0f, releaseSeconds);
            field = levelField;
            scale = scaleField ?? "";
            MarkChanged();
        }

        protected override void DeclareChannels(List<string> inputs, List<string> outputs)
        {
            inputs.Add(input);
            outputs.Add(output);
        }

        // ---------------------------------------------------------------- the curve

        /// <summary>
        /// The level <paramref name="sinceBegin"/> seconds after the begin; <paramref name="sinceEnd"/>
        /// is the time since the end, negative while the stream lives.
        /// </summary>
        public static float Evaluate(EnvelopeMode mode, float attack, float decay, float sustain, float release,
            double sinceBegin, double sinceEnd)
        {
            if (sinceBegin < 0) return 0f;
            if (mode == EnvelopeMode.Pulse)
                return AttackDecay(attack, decay, 0f, sinceBegin);
            if (sinceEnd < 0)
                return AttackDecay(attack, decay, sustain, sinceBegin);
            // Released: from the level reached at the end, down to 0 over the release.
            float atEnd = AttackDecay(attack, decay, sustain, sinceBegin - sinceEnd);
            if (!(release > 0) || sinceEnd >= release) return 0f;
            return atEnd * (float)(1.0 - sinceEnd / release);
        }

        private static float AttackDecay(float attack, float decay, float floor, double t)
        {
            if (t < attack) return (float)(t / attack);
            t -= attack;
            if (t < decay) return (float)(1.0 - (1.0 - floor) * (t / decay));
            return floor;
        }

        /// <summary>Seconds from the begin and the end until the level is 0 for good.</summary>
        private double ZeroAt(double begin, double end) =>
            mode == EnvelopeMode.Pulse ? Math.Max(end, begin + attack + decay) : end + release;

        private float LevelOf(int slot, double time)
        {
            double begin = BeginTimeOf(slot);
            double sinceEnd = HasEnded(slot) ? time - EndTimeOf(slot) : -1.0;
            float level = Evaluate(mode, attack, decay, sustain, release, time - begin, sinceEnd);
            return _scaleOffset >= 0 ? level * _scales[slot] : level;
        }

        // ---------------------------------------------------------------- FollowOperation

        protected override void OnConfigureFollow(List<string> problems)
        {
            ChannelSchema destination = GetOutput(0).Schema;
            _level = default;
            if (!destination.TryGetHandle(field, out ChannelFieldHandle level))
                problems.Add($"The field '{field}' is not in the output schema '{destination.Name}': add it to the row with Added Fields (for example '{field}').");
            else if (level.Type != ChannelFieldType.Float)
                problems.Add($"The field '{field}' is a {level.Type.TextName()}; the level needs a float field.");
            else if (level.Mode != ChannelFieldMode.Changing)
                problems.Add($"The field '{field}' is {level.Mode.ToString().ToLowerInvariant()}; the level changes, so it needs a changing field.");
            else
            {
                _level = level;
                ExcludeFromCopy(0, level);
            }

            _scaleOffset = -1;
            if (!string.IsNullOrWhiteSpace(scale))
            {
                ChannelSchema source = GetInput(0).Schema;
                if (!source.TryGetHandle(scale.Trim(), out ChannelFieldHandle from))
                    problems.Add($"The scale field '{scale}' is not in the input schema '{source.Name}'; the level is not scaled.");
                else if (from.Type != ChannelFieldType.Float)
                    problems.Add($"The scale field '{scale}' is a {from.Type.TextName()}; a scale needs a float field.");
                else
                    _scaleOffset = from.Offset;
            }
            if (_scales.Length < SlotCapacity)
                Array.Resize(ref _scales, SlotCapacity);
        }

        protected override void OnSlotCapacityChanged(int capacity)
        {
            if (_scales.Length < capacity)
                Array.Resize(ref _scales, capacity);
        }

        protected override void OnFollowBegin(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            base.OnFollowBegin(slot, stream, writer, id);
            _scales[slot] = _scaleOffset >= 0 && stream.IsValid ? stream.Values[_scaleOffset] : 1f;
            if (_level.IsValid)
                writer.Set(id, _level, LevelOf(slot, GetOutput(0).Now));
        }

        protected override void OnFollowUpdate(int slot, in StreamView stream, in ChannelWriter writer, StreamId id, double time)
        {
            base.OnFollowUpdate(slot, stream, writer, id, time);
            if (_level.IsValid)
                writer.Set(id, _level, LevelOf(slot, time));
        }

        protected override double KeepUntil(int slot, in StreamView stream) =>
            ZeroAt(BeginTimeOf(slot), stream.EndTime);
    }
}
