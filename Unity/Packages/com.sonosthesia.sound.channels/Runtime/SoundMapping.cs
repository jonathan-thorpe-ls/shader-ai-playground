using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>
    /// One row of a sound mapping (Virtual Instrument Design §15): what a field of the input adds to
    /// a field of the output. At <see cref="neutral"/> it adds nothing; towards <see cref="to"/> it
    /// adds up to <see cref="atTo"/>, towards <see cref="from"/> up to <see cref="atFrom"/>, and
    /// beyond them no more.
    /// </summary>
    [Serializable]
    public class SoundMappingRow
    {
        [Tooltip("A field of the input channel, or one component of a vector field: position.x")]
        public string input = "";

        [Tooltip("The input's value at which the row adds 'At From'.")]
        public float from;

        [Tooltip("The input's value at which the row adds nothing: where the input rests.")]
        public float neutral;

        [Tooltip("The input's value at which the row adds 'At To'.")]
        public float to = 1f;

        [Tooltip("A field of the output channel: a common one, or one that its hub row adds.")]
        public string output = "";

        [Tooltip("What the row adds at From, in the output's unit. Unused when From is Neutral.")]
        public float atFrom;

        [Tooltip("What the row adds at To, in the output's unit. Unused when To is Neutral.")]
        public float atTo = 1f;

        [Tooltip("From the distance to neutral (0 to 1 on either side) to the share of the amount. Empty: straight.")]
        public AnimationCurve curve = new();

        public SoundMappingRow() { }

        public SoundMappingRow(string inputField, float inputFrom, float inputNeutral, float inputTo, string outputField, float amountAtFrom, float amountAtTo, AnimationCurve shape = null)
        {
            input = inputField;
            from = inputFrom;
            neutral = inputNeutral;
            to = inputTo;
            output = outputField;
            atFrom = amountAtFrom;
            atTo = amountAtTo;
            curve = shape ?? new AnimationCurve();
        }

        /// <summary>A row for an input that rests at 0 and goes to 1.</summary>
        public SoundMappingRow(string inputField, string outputField, float amountAtOne) : this(inputField, 0f, 0f, 1f, outputField, 0f, amountAtOne) { }

        /// <summary>What the row adds for a value of its input.</summary>
        public float Amount(float value)
        {
            if (!float.IsFinite(value)) return 0f;
            bool above = to >= from ? value >= neutral : value <= neutral;
            float end = above ? to : from, span = end - neutral;
            float share = span != 0f ? Mathf.Clamp01((value - neutral) / span) : 0f;
            if (curve != null && curve.length > 0) share = Mathf.Clamp01(curve.Evaluate(share));
            return share * (above ? atTo : atFrom);
        }
    }

    /// <summary>
    /// What a channel does to a synthesizer (Virtual Instrument Design §15): the schema it reads,
    /// the schema it writes, and rows between their fields. Rows on one output add up. It knows no
    /// synthesizer: a row on a common field works on any, a row on an added field where that field
    /// means something. <see cref="SoundMap"/> runs it.
    /// </summary>
    [CreateAssetMenu(menuName = "Sonosthesia/Sound/Sound Mapping", fileName = "Sound Mapping")]
    public sealed class SoundMapping : ScriptableObject
    {
        [Tooltip("The schema of the channel it reads: gesture, note, ... An extended or pitched form fits too.")]
        [SerializeField] private string inputSchema = "";

        [Tooltip("The schema of the channel it writes: soundVoice or soundShared, with or without added fields.")]
        [SerializeField] private string outputSchema = SoundVoiceSchema.Name;

        [TextArea(2, 6)]
        [SerializeField] private string notes = "";

        [SerializeField] private List<SoundMappingRow> rows = new();

        public string InputSchema => inputSchema;
        public string OutputSchema => outputSchema;
        public string Notes => notes;
        public IReadOnlyList<SoundMappingRow> Rows => rows;

        /// <summary>Goes up with every edit; who runs the mapping reads it again then.</summary>
        public int Version { get; private set; }

        /// <summary>Sets the mapping; for builders and tests.</summary>
        public void Configure(string input, string output, string description, params SoundMappingRow[] list)
        {
            inputSchema = input ?? "";
            outputSchema = output ?? "";
            notes = description ?? "";
            rows = new List<SoundMappingRow>(list ?? Array.Empty<SoundMappingRow>());
            MarkChanged();
        }

        public void MarkChanged() => Version++;

        private void OnValidate() => MarkChanged();

        /// <summary>
        /// Whether a mapping written for a schema fits a channel of another: the same schema, one that
        /// extends it (<c>gesture+...</c>), or its pitched form. A mapping that names none fits all.
        /// </summary>
        public static bool Fits(string written, string schema)
        {
            if (string.IsNullOrWhiteSpace(written)) return true;
            written = written.Trim();
            if (schema == written || schema.StartsWith(written + "+", StringComparison.Ordinal)) return true;
            ChannelSchema pitched = ChannelSchemas.PitchedOf(written);
            return pitched != null && (schema == pitched.Name || schema.StartsWith(pitched.Name + "+", StringComparison.Ordinal));
        }

        /// <summary>
        /// The fields that mappings write and their output schema lacks, as the hub row of the channel
        /// written takes them: <c>Position, Env1Attack:fixed</c>. A field changes when an input of any
        /// of its rows does; otherwise it is fixed when all are, and final when one is known at the end.
        /// For builders and tools: a channel that several mappings take turns on needs the fields of all.
        /// </summary>
        public static string AddedFields(params SoundMapping[] mappings)
        {
            List<string> names = new();
            List<ChannelFieldMode> modes = new();
            foreach (SoundMapping mapping in mappings)
            {
                if (mapping == null || !ChannelSchemas.TryGet(mapping.InputSchema, out ChannelSchema input) || !ChannelSchemas.TryGet(mapping.OutputSchema, out ChannelSchema output)) continue;
                foreach (SoundMappingRow row in mapping.Rows)
                {
                    string name = row?.output?.Trim();
                    if (string.IsNullOrEmpty(name) || output.HasField(name)) continue;
                    ChannelSchema.TryParseComponent(row.input, out string field, out _, out _);
                    if (string.IsNullOrEmpty(field) || !input.TryGetHandle(field, out ChannelFieldHandle from)) continue;
                    int at = names.IndexOf(name);
                    if (at < 0)
                    {
                        names.Add(name);
                        modes.Add(from.Mode);
                    }
                    else if (from.Mode == ChannelFieldMode.Changing || modes[at] == ChannelFieldMode.Fixed) modes[at] = from.Mode;
                }
            }
            for (int i = 0; i < names.Count; i++)
                names[i] += modes[i] switch { ChannelFieldMode.Fixed => ":fixed", ChannelFieldMode.Final => ":final", _ => "" };
            return string.Join(", ", names);
        }

        /// <summary>
        /// Whether a row can run between two schemas, and where it reads and writes. The same check the
        /// operation makes; for the Inspector and tests too.
        /// </summary>
        public static bool TryResolve(SoundMappingRow row, ChannelSchema input, ChannelSchema output, out int inputOffset, out ChannelFieldHandle inputField,
            out ChannelFieldHandle outputField, out string error)
        {
            inputOffset = 0;
            inputField = outputField = default;
            bool named = ChannelSchema.TryParseComponent(row.input, out string field, out string part, out int component);
            if (string.IsNullOrEmpty(field) || !input.TryGetHandle(field, out inputField))
            {
                error = $"'{row.input}' is not a field of '{input.Name}' ({input.FieldNames()}).";
                return false;
            }
            if (!named || component >= inputField.Width)
            {
                error = $"'{row.input}': '{part}' is not a component of a {inputField.Type} field.";
                return false;
            }
            if (part == null && inputField.Width != 1)
            {
                error = $"'{row.input}' is a {inputField.Type} field: name one component ('{field}.x').";
                return false;
            }
            inputOffset = inputField.Offset + Math.Max(0, component);
            string to = row.output?.Trim();
            if (to == SoundVoiceSchema.Fields.Pitch)
            {
                error = "the pitch is the input's own and is copied; no row writes it. 'bend' moves it.";
                return false;
            }
            if (!output.TryGetHandle(to, ChannelFieldType.Float, out outputField))
            {
                error = $"'{row.output}' is not a float field of '{output.Name}' ({output.FieldNames()}). A field of one synthesizer is added in the hub row.";
                return false;
            }
            if (outputField.Mode == ChannelFieldMode.Fixed && inputField.Mode != ChannelFieldMode.Fixed)
            {
                error = $"'{row.output}' is fixed at the begin, and '{row.input}' is {(inputField.Mode == ChannelFieldMode.Final ? "known at the end" : "still changing")}.";
                return false;
            }
            if (!float.IsFinite(row.from + row.neutral + row.to + row.atFrom + row.atTo) ||
                (row.neutral - row.from) * (row.to - row.neutral) < 0f)
            {
                error = $"'{row.input}' to '{row.output}': Neutral lies between From and To.";
                return false;
            }
            if (row.from == row.to)
            {
                error = $"'{row.input}' to '{row.output}': From and To are the same.";
                return false;
            }
            error = null;
            return true;
        }
    }
}
