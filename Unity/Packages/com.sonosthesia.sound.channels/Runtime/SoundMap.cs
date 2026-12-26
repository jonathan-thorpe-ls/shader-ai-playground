using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>
    /// Follows any channel and writes a voice channel or a shared channel, one stream for each,
    /// through a <see cref="SoundMapping"/> (Virtual Instrument Design §15). The input stream is the
    /// parent. Two maps on one input make one touch play a voice and move the room.
    /// <para>
    /// Only the pitch is copied by name. An input whose pitch changes, as a note's does, fixes the
    /// voice's pitch at its begin, and its movement since then is added to <c>bend</c>. No other field
    /// is copied, for the same name may mean another thing: a gesture's brightness rests at 0.5, a
    /// voice's at 0. Rows that do not fit are reported in <see cref="ChannelOperation.Problems"/> and
    /// left out. The mapping is read again when it changes. Allocates nothing per stream or step.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Sound Map")]
    public sealed class SoundMap : FollowOperation
    {
        private struct Term
        {
            public SoundMappingRow Row;
            public int Offset;
            /// <summary>The input is known at the end only.</summary>
            public bool AtEnd;
        }

        private struct Field
        {
            public ChannelFieldHandle Handle;
            public float Neutral;
            public int First, Count;
            public bool TakesPitch;
        }

        [Tooltip("The channel read, of any schema.")]
        [SerializeField] private string input = "gestures";

        [Tooltip("The channel written: a row of schema 'soundVoice' or 'soundShared' of the same hub, written by this operation only.")]
        [SerializeField] private string output = "voices";

        [Tooltip("What each field of the input adds to the output's.")]
        [SerializeField] private SoundMapping mapping;

        [Tooltip("The pitch of a voice whose input has none.")]
        [Range(ChannelPitch.Minimum, ChannelPitch.Maximum)] [SerializeField] private float defaultPitch = SoundVoiceSchema.DefaultPitch;

        private Term[] _terms = Array.Empty<Term>();
        private Field[] _fields = Array.Empty<Field>();
        [NonSerialized] private float[] _beginPitch = Array.Empty<float>();
        private ChannelFieldHandle _pitchIn, _pitchOut;
        [NonSerialized] private int _configuredVersion = int.MinValue;
        [NonSerialized] private SoundMapping _configuredMapping;

        public string Input => input;
        public string Output => output;
        public SoundMapping Mapping => mapping;
        public float DefaultPitch => defaultPitch;

        /// <summary>Sets the map; for builders and tests.</summary>
        public void Configure(string inputChannel, string outputChannel, SoundMapping soundMapping, float pitchWhenNone = SoundVoiceSchema.DefaultPitch)
        {
            input = inputChannel;
            output = outputChannel;
            mapping = soundMapping;
            defaultPitch = ChannelPitch.Clamp(pitchWhenNone);
            MarkChanged();
        }

        /// <summary>Changes the mapping while it runs.</summary>
        public void SetMapping(SoundMapping soundMapping)
        {
            mapping = soundMapping;
            MarkChanged();
        }

        protected override void DeclareChannels(List<string> inputs, List<string> outputs)
        {
            inputs.Add(input);
            outputs.Add(output);
        }

        protected override void OnEnable()
        {
            SoundVoiceSchema.EnsureRegistered();
            SoundSharedSchema.EnsureRegistered();
            base.OnEnable();
        }

        // ------------------------------------------------------------------ configuration

        protected override void OnConfigureFollow(List<string> problems)
        {
            ChannelSchema source = GetInput(0).Schema, destination = GetOutput(0).Schema;
            _configuredMapping = mapping;
            _configuredVersion = mapping != null ? mapping.Version : int.MinValue;
            _pitchIn = source.GetHandle(ChannelSchemas.PitchedFields.Pitch, ChannelFieldType.Float);
            _pitchOut = destination.GetHandle(SoundVoiceSchema.Fields.Pitch, ChannelFieldType.Float);

            if (!SoundMapping.Fits(SoundVoiceSchema.Name, destination.Name) && !SoundMapping.Fits(SoundSharedSchema.Name, destination.Name))
                problems.Add($"The output channel '{GetOutput(0).Name}' is of schema '{destination.Name}': it should be '{SoundVoiceSchema.Name}' or '{SoundSharedSchema.Name}'.");
            List<(int field, Term term)> resolved = new();
            if (mapping == null) problems.Add("No sound mapping: every field is neutral.");
            else
            {
                if (!SoundMapping.Fits(mapping.InputSchema, source.Name))
                    problems.Add($"The mapping '{mapping.name}' is written for '{mapping.InputSchema}' and reads '{source.Name}'.");
                if (!SoundMapping.Fits(mapping.OutputSchema, destination.Name))
                    problems.Add($"The mapping '{mapping.name}' is written for '{mapping.OutputSchema}' and writes '{destination.Name}'.");
                for (int i = 0; i < mapping.Rows.Count; i++)
                {
                    SoundMappingRow row = mapping.Rows[i];
                    if (row == null) continue;
                    if (!SoundMapping.TryResolve(row, source, destination, out int offset, out ChannelFieldHandle from, out ChannelFieldHandle to, out string error))
                    {
                        problems.Add($"Row {i + 1}: {error}");
                        continue;
                    }
                    resolved.Add((to.Index, new Term { Row = row, Offset = offset, AtEnd = from.Mode == ChannelFieldMode.Final }));
                }
            }

            List<Term> terms = new();
            List<Field> fields = new();
            foreach (ChannelField field in destination.Fields)
            {
                // Every field is this map's to write: none is copied by its name.
                ExcludeFromCopy(0, field.Handle);
                if (field.Type != ChannelFieldType.Float || field.Handle.Equals(_pitchOut)) continue;
                Field made = new()
                {
                    Handle = field.Handle,
                    Neutral = SoundVoiceSchema.NeutralOf(field.Name),
                    First = terms.Count,
                    TakesPitch = field.Name == SoundVoiceSchema.Fields.Bend && field.Mode == ChannelFieldMode.Changing &&
                                 _pitchOut.IsValid && _pitchIn.IsValid && _pitchIn.Mode == ChannelFieldMode.Changing,
                };
                foreach ((int index, Term term) in resolved)
                    if (index == field.Index) terms.Add(term);
                made.Count = terms.Count - made.First;
                // A field that nothing moves keeps the channel's 0, which is neutral for all but the velocity.
                if (made.Count > 0 || made.TakesPitch || made.Neutral != 0f) fields.Add(made);
            }
            _terms = terms.ToArray();
            _fields = fields.ToArray();
        }

        protected override void OnSlotCapacityChanged(int capacity)
        {
            if (_beginPitch.Length < capacity) Array.Resize(ref _beginPitch, capacity);
        }

        // ------------------------------------------------------------------ following

        protected override void OnRun(double time)
        {
            if (mapping != _configuredMapping || (mapping != null && mapping.Version != _configuredVersion))
            {
                // Edited in the Inspector: the hub configures this map again before its next run.
                _configuredMapping = mapping;
                _configuredVersion = mapping != null ? mapping.Version : int.MinValue;
                MarkChanged();
            }
            base.OnRun(time);
        }

        protected override void OnFollowBegin(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            float pitch = _pitchIn.IsValid ? ChannelPitch.Clamp(stream.GetFloat(_pitchIn)) : defaultPitch;
            _beginPitch[slot] = pitch;
            if (_pitchOut.IsValid) writer.Set(id, _pitchOut, pitch);
            Write(slot, stream, writer, id, ChannelFieldMode.Fixed, false);
            Write(slot, stream, writer, id, ChannelFieldMode.Changing, false);
        }

        protected override void OnFollowUpdate(int slot, in StreamView stream, in ChannelWriter writer, StreamId id, double time)
        {
            if (stream.IsValid && stream.IsLive && !HasEnded(slot)) Write(slot, stream, writer, id, ChannelFieldMode.Changing, false);
        }

        protected override void OnFollowEnd(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            if (!stream.IsValid) return;
            Write(slot, stream, writer, id, ChannelFieldMode.Changing, true);
            Write(slot, stream, writer, id, ChannelFieldMode.Final, true);
        }

        private void Write(int slot, in StreamView stream, in ChannelWriter writer, StreamId id, ChannelFieldMode mode, bool ended)
        {
            ReadOnlySpan<float> values = stream.Values;
            for (int f = 0; f < _fields.Length; f++)
            {
                ref readonly Field field = ref _fields[f];
                if (field.Handle.Mode != mode) continue;
                float sum = field.Neutral;
                if (field.TakesPitch) sum += ChannelPitch.Clamp(stream.GetFloat(_pitchIn)) - _beginPitch[slot];
                for (int t = field.First; t < field.First + field.Count; t++)
                {
                    ref readonly Term term = ref _terms[t];
                    if (term.AtEnd && !ended) continue;
                    if (term.Offset < values.Length) sum += term.Row.Amount(values[term.Offset]);
                }
                writer.Set(id, field.Handle, sum);
            }
        }
    }
}
