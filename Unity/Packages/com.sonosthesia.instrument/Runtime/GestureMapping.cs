using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>How the terms of a gesture field combine (D5).</summary>
    public enum GestureCombine
    {
        /// <summary>Every term must be there: a hard onset needs hard bodies and a head-on strike.</summary>
        Product,
        /// <summary>Each term adds; the sum is clamped to 0..1.</summary>
        Sum,
        /// <summary>The largest term.</summary>
        Largest,
        /// <summary>
        /// The geometric mean: like the product, any term at 0 gives 0, but terms at one value give
        /// that value, so four neutral terms stay neutral (added at M3: a product of four sinks towards 0).
        /// </summary>
        Mean,
    }

    /// <summary>How an input's range is brought to 0..1.</summary>
    public enum TermScale
    {
        Linear,
        /// <summary>By the logarithm: equal ratios are equal steps. The range's start must be above 0.</summary>
        Logarithmic,
    }

    /// <summary>
    /// One term of a gesture field (D5): an input, the range of it that matters, and a curve from
    /// that range to 0..1. The input is a float field of the contact channel (<c>momentum</c>), one
    /// component of a vector field (<c>point.x</c>), or a derived input: <c>surface.x</c> and
    /// <c>surface.y</c>, where on the object hit, −1..1 along its two longest axes.
    /// </summary>
    [Serializable]
    public class GestureTerm
    {
        [Tooltip("A float field of the contact channel, a component of a vector field (point.x), or surface.x / surface.y.")]
        public string input = "";

        [Tooltip("The input value that gives 0 (before the curve).")]
        public float from;

        [Tooltip("The input value that gives 1 (before the curve).")]
        public float to = 1f;

        [Tooltip("Linear, or logarithmic: equal ratios of the input are equal steps.")]
        public TermScale scale = TermScale.Linear;

        [Tooltip("1 − the value: a blunt body from sharpness, a soft one from hardness.")]
        public bool invert;

        [Tooltip("From the 0..1 of the range to the term's 0..1. Empty: straight.")]
        public AnimationCurve curve = new();

        public GestureTerm() { }

        public GestureTerm(string inputName, float rangeFrom, float rangeTo, TermScale termScale = TermScale.Linear,
            bool inverted = false, AnimationCurve shape = null)
        {
            input = inputName;
            from = rangeFrom;
            to = rangeTo;
            scale = termScale;
            invert = inverted;
            curve = shape ?? new AnimationCurve();
        }

        /// <summary>The input brought to 0..1 over the range, inverted if asked, through the curve.</summary>
        public float Shape(float x)
        {
            float t;
            if (scale == TermScale.Logarithmic && from > 0f && to > 0f && !Mathf.Approximately(from, to))
            {
                float clamped = Mathf.Clamp(x, Mathf.Min(from, to), Mathf.Max(from, to));
                t = Mathf.Log(clamped / from) / Mathf.Log(to / from);
            }
            else
            {
                t = Mathf.Approximately(from, to) ? (x >= to ? 1f : 0f) : (x - from) / (to - from);
            }
            t = Mathf.Clamp01(t);
            if (invert) t = 1f - t;
            if (curve != null && curve.length > 0) t = Mathf.Clamp01(curve.Evaluate(t));
            return t;
        }
    }

    /// <summary>What one gesture field is made of (D5): up to four terms, how they combine, and the output range.</summary>
    [Serializable]
    public class GestureFieldMapping
    {
        public GestureField field = GestureField.Energy;

        public GestureCombine combine = GestureCombine.Product;

        [Tooltip("The field's value when the combination is 0. Within the field's range.")]
        public float outputFrom;

        [Tooltip("The field's value when the combination is 1. Within the field's range.")]
        public float outputTo = 1f;

        public List<GestureTerm> terms = new();

        public GestureFieldMapping() { }

        public GestureFieldMapping(GestureField gestureField, GestureCombine combination, params GestureTerm[] list)
        {
            field = gestureField;
            combine = combination;
            GestureSchema.RangeOf(gestureField, out outputFrom, out outputTo);
            terms = new List<GestureTerm>(list ?? Array.Empty<GestureTerm>());
        }

        public GestureFieldMapping WithOutput(float from, float to)
        {
            outputFrom = from;
            outputTo = to;
            return this;
        }
    }

    /// <summary>
    /// A gesture mapping (Design §6, D5): for each gesture field, a few terms of the contact
    /// channel and how they combine. Read by a <see cref="GestureMap"/>, which follows a contact
    /// channel and writes a gesture channel. Edited in the Inspector while a scene plays: a map
    /// sees the change at its next step. A field with no entry, or whose terms all failed to
    /// resolve, is neutral. The pitch is never mapped: it is the object's (D8).
    /// </summary>
    [CreateAssetMenu(menuName = "Sonosthesia/Instrument/Gesture Mapping", fileName = "Gesture Mapping")]
    public sealed class GestureMapping : ScriptableObject
    {
        public const int MaximumTerms = 4;

        [Tooltip("The schema of the contact channel this mapping is written for (collision or touch). A map reports the terms that do not fit its input.")]
        [SerializeField] private string inputSchema = "collision";

        [TextArea(2, 6)]
        [SerializeField] private string notes = "";

        [SerializeField] private List<GestureFieldMapping> fields = new();

        [NonSerialized] private int _version;
        [NonSerialized] private readonly float[] _present = new float[GestureSchema.FieldCount];
        [NonSerialized] private float[] _presentTerms = Array.Empty<float>();
        [NonSerialized] private int _presentFrame = -1;

        public string InputSchema => inputSchema;
        public string Notes => notes;
        public IReadOnlyList<GestureFieldMapping> Fields => fields;

        /// <summary>Raised by every change made in the Inspector or in code; a map configures again when it moves.</summary>
        public int Version => _version;

        /// <summary>Sets the mapping; for builders and tests.</summary>
        public void Configure(string schema, string description, params GestureFieldMapping[] list)
        {
            inputSchema = schema;
            notes = description ?? "";
            fields = new List<GestureFieldMapping>(list ?? Array.Empty<GestureFieldMapping>());
            MarkChanged();
        }

        /// <summary>Call after changing the fields in code.</summary>
        public void MarkChanged() => _version++;

        private void OnValidate() => _version++;

        /// <summary>The entry of a field, or null.</summary>
        public GestureFieldMapping Find(GestureField field)
        {
            if (fields == null) return null;
            for (int i = fields.Count - 1; i >= 0; i--)
                if (fields[i] != null && fields[i].field == field)
                    return fields[i];
            return null;
        }

        // ------------------------------------------------------------------ the present values, for the Inspector

        /// <summary>The frame the present values were last written in; −1 before any.</summary>
        public int PresentFrame => _presentFrame;

        /// <summary>A field's value in the stream a map last worked out with this mapping.</summary>
        public float Present(GestureField field) => _present[(int)field];

        /// <summary>A term's value (0..1, after its curve) in that stream; NaN for a term that did not resolve.</summary>
        public float PresentTerm(int entry, int term)
        {
            int index = entry * MaximumTerms + term;
            return index >= 0 && index < _presentTerms.Length ? _presentTerms[index] : float.NaN;
        }

        internal void WritePresent(GestureField field, float value)
        {
            _present[(int)field] = value;
            _presentFrame = Time.frameCount;
        }

        internal void WritePresentTerm(int entry, int term, float value)
        {
            int needed = Math.Max(fields?.Count ?? 0, 1) * MaximumTerms;
            if (_presentTerms.Length < needed)
            {
                // Only when the list grew in the Inspector.
                Array.Resize(ref _presentTerms, needed);
            }
            int index = entry * MaximumTerms + term;
            if (index >= 0 && index < _presentTerms.Length) _presentTerms[index] = value;
        }
    }
}
