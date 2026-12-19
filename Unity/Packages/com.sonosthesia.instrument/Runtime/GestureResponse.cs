using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// One row of a response (Design §7, D9): what a gesture field does to one destination of the
    /// instrument. At the field's neutral value the row adds nothing, so a neutral gesture plays
    /// the patch as it is (D4); towards the field's maximum it adds up to <see cref="high"/>,
    /// towards its minimum up to <see cref="low"/>, through the curve. Values are per-voice
    /// offsets in the destination's real unit: semitones, octaves of cutoff, octaves of a stage's
    /// time, a curve's bend, a level −1..1.
    /// </summary>
    [Serializable]
    public class GestureResponseRow
    {
        public GestureField field = GestureField.Energy;

        public WavetableDestination destination = WavetableDestination.Level;

        [Tooltip("The offset at the field's minimum (0 for energy, hardness, brightness; −1 for twist and position). Unused for fields whose neutral is their minimum.")]
        public float low;

        [Tooltip("The offset at the field's maximum.")]
        public float high;

        [Tooltip("From the distance to the neutral value (0..1 on either side) to the share of low or high. Empty: straight.")]
        public AnimationCurve curve = new();

        public GestureResponseRow() { }

        public GestureResponseRow(GestureField gestureField, WavetableDestination target, float atMinimum, float atMaximum, AnimationCurve shape = null)
        {
            field = gestureField;
            destination = target;
            low = atMinimum;
            high = atMaximum;
            curve = shape ?? new AnimationCurve();
        }

        /// <summary>The offset this row adds for a value of its field.</summary>
        public float Offset(float value)
        {
            GestureSchema.RangeOf(field, out float min, out float max);
            float neutral = GestureSchema.NeutralOf(field);
            value = Mathf.Clamp(value, min, max);
            float t, end;
            if (value >= neutral)
            {
                t = max > neutral ? (value - neutral) / (max - neutral) : 0f;
                end = high;
            }
            else
            {
                t = neutral > min ? (neutral - value) / (neutral - min) : 0f;
                end = low;
            }
            if (curve != null && curve.length > 0) t = Mathf.Clamp01(curve.Evaluate(t));
            return end * t;
        }
    }

    /// <summary>
    /// The response of a patch to gestures (Design §7, D9): the patch it is made for, the velocity
    /// range of a note (from <c>energy</c>, D10), and rows that say what each gesture field does to
    /// the instrument. When a row acts follows its field: a fixed field's rows go with the
    /// note-on, a changing field's are streamed while the note lasts, <c>lift</c>'s go with the
    /// note-off. Rows on one destination add. The response belongs to this package; the patch
    /// format does not change.
    /// </summary>
    [CreateAssetMenu(menuName = "Sonosthesia/Instrument/Gesture Response", fileName = "Gesture Response")]
    public sealed class GestureResponse : ScriptableObject
    {
        [Tooltip("The patch of the wavetable instrument this response is made for: a patch file (JSON).")]
        [SerializeField] private TextAsset patch;

        [TextArea(2, 6)]
        [SerializeField] private string notes = "";

        [Tooltip("The note-on's velocity at energy 0 and at energy 1 (D10); a patch's routes from velocity still act.")]
        [SerializeField] private Vector2 velocityRange = new(0.15f, 1f);

        [SerializeField] private List<GestureResponseRow> rows = new();

        [NonSerialized] private int _version;
        [NonSerialized] private SynthPatch _patch;
        [NonSerialized] private TextAsset _parsedFrom;

        public TextAsset PatchFile => patch;
        public string Notes => notes;
        public Vector2 VelocityRange => velocityRange;
        public IReadOnlyList<GestureResponseRow> Rows => rows;
        public int Version => _version;

        /// <summary>Sets the response; for builders and tests.</summary>
        public void Configure(TextAsset patchFile, string description, Vector2 velocity, params GestureResponseRow[] list)
        {
            patch = patchFile;
            notes = description ?? "";
            velocityRange = velocity;
            rows = new List<GestureResponseRow>(list ?? Array.Empty<GestureResponseRow>());
            MarkChanged();
        }

        public void MarkChanged()
        {
            _version++;
            _patch = null;
        }

        private void OnValidate() => MarkChanged();

        /// <summary>The note-on's velocity for an energy (0..1).</summary>
        public float Velocity(float energy) => Mathf.Clamp01(Mathf.Lerp(velocityRange.x, velocityRange.y, Mathf.Clamp01(energy)));

        /// <summary>The patch, read once from its file; null when there is none or it does not parse as a wavetable patch.</summary>
        public SynthPatch Patch
        {
            get
            {
                if (_patch != null && _parsedFrom == patch) return _patch;
                _parsedFrom = patch;
                _patch = Parse(patch);
                return _patch;
            }
        }

        public static SynthPatch Parse(TextAsset file)
        {
            if (file == null || string.IsNullOrWhiteSpace(file.text)) return null;
            try
            {
                SynthPatch parsed = JsonUtility.FromJson<SynthPatch>(file.text);
                return parsed != null && parsed.IsWavetable ? parsed : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// The time of the patch's amplitude envelope, every segment summed (seconds): how long a
        /// note can sound at most when no factor lengthens it. 0 without a patch.
        /// </summary>
        public float AmplitudeEnvelopeSeconds()
        {
            SynthPatch p = Patch;
            if (p == null) return 0f;
            float[] values = p.ResolveWavetable();
            return EnvelopeSeconds(values, WavetableParameters.Envelopes - 1);
        }

        /// <summary>The summed segment times of one envelope (0-based) of resolved patch values.</summary>
        public static float EnvelopeSeconds(float[] values, int envelope)
        {
            int baseIndex = (int)WavetableParam.Env1Points + envelope * WavetableParameters.EnvelopeStride;
            int firstTime = (int)WavetableParam.Env1Point1Time + envelope * WavetableParameters.EnvelopeStride;
            int stride = WavetableParam.Env1Point2Time - WavetableParam.Env1Point1Time;
            int points = (int)values[baseIndex];
            float sum = 0f;
            for (int k = 0; k < points && k < 8; k++) sum += values[firstTime + k * stride];
            return sum;
        }

        /// <summary>
        /// Problems with the rows: a pitch row, a destination of none, a destination the wavetable
        /// instrument does not have. Allocates; for the Inspector and the tests.
        /// </summary>
        public List<string> Check()
        {
            List<string> problems = new();
            if (patch == null) problems.Add("No patch file.");
            else if (Patch == null) problems.Add($"'{patch.name}' is not a wavetable patch.");
            for (int i = 0; i < rows.Count; i++)
            {
                GestureResponseRow row = rows[i];
                if (row == null) continue;
                if (row.field == GestureField.Pitch) problems.Add($"Row {i + 1}: the pitch is the note's; it has no row.");
                if (row.destination <= WavetableDestination.None || (int)row.destination >= WavetableParameters.DestinationCount)
                    problems.Add($"Row {i + 1}: no destination.");
            }
            return problems;
        }
    }
}
