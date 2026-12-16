using System;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>Where the value of a <see cref="MapAssignment"/> comes from.</summary>
    public enum MapSource
    {
        /// <summary>A field of the input, or one component of it (<c>position.x</c>).</summary>
        Field,
        /// <summary>A built-in value of the input stream: <c>gate</c>, <c>active</c>, <c>age</c>, <c>release</c>.</summary>
        BuiltIn,
        /// <summary>A number.</summary>
        Constant
    }

    /// <summary>When a <see cref="MapAssignment"/> writes a changing output field.</summary>
    public enum MapWhen
    {
        /// <summary>Once, at the begin: the value is held for the life of the stream.</summary>
        AtBegin,
        /// <summary>At the begin and every step after.</summary>
        Always
    }

    /// <summary>
    /// One assignment of a <see cref="ChannelMap"/> (plan §5.2, D5): an output field, or one
    /// component of it, from a source, through an optional range, curve, step or gradient.
    /// No expression language.
    /// </summary>
    [Serializable]
    public class MapAssignment
    {
        [Tooltip("A field of the output, or one component of it: 'pitch', 'position.x' (x y z w, or r g b a for a colour).")]
        public string output = "";

        [Tooltip("A field of the input, a built-in value of the stream, or a constant.")]
        public MapSource source = MapSource.Field;

        [Tooltip("The input field, or one component of it: 'position', 'position.y'.")]
        public string field = "";

        [Tooltip("The built-in value: Gate (1 while live), Active (1 while live or released), Age (seconds since the begin), Release (seconds since the end).")]
        public StreamBuiltIn builtIn = StreamBuiltIn.Age;

        [Tooltip("The value, when the source is Constant.")]
        public float constant;

        [Tooltip("Take the source from the range From to the range To.")]
        public bool useRange;

        [Tooltip("The range of the source, as (low, high).")]
        public Vector2 from = new(0f, 1f);

        [Tooltip("The range of the result, as (low, high).")]
        public Vector2 to = new(0f, 1f);

        [Tooltip("Hold a source outside From at the ends of From.")]
        public bool clamp = true;

        [Tooltip("Shape the value with Curve: over the normalised value (0 to 1 across From) when a range is set, over the value itself otherwise.")]
        public bool useCurve;

        public AnimationCurve curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        [Tooltip("Round the result to a multiple of this (1 for a semitone). 0 for none.")]
        [Min(0f)] public float step;

        [Tooltip("For a colour output from a float source: the colour along Gradient at the normalised value.")]
        public bool useGradient;

        public Gradient gradient = new();

        [Tooltip("At Begin: once, held for the stream's life. Always: every step. A fixed output field takes its value at the begin, a final one at the end, whatever this says.")]
        public MapWhen when = MapWhen.Always;

        public MapAssignment() { }

        /// <summary>An assignment from an input field (or a component of it).</summary>
        public static MapAssignment FromField(string output, string field, MapWhen when = MapWhen.Always) =>
            new() { output = output, source = MapSource.Field, field = field, when = when };

        public static MapAssignment FromBuiltIn(string output, StreamBuiltIn value, MapWhen when = MapWhen.Always) =>
            new() { output = output, source = MapSource.BuiltIn, builtIn = value, when = when };

        public static MapAssignment FromConstant(string output, float value) =>
            new() { output = output, source = MapSource.Constant, constant = value, when = MapWhen.AtBegin };

        /// <summary>Takes the source from <paramref name="fromLow"/>..<paramref name="fromHigh"/> to <paramref name="toLow"/>..<paramref name="toHigh"/>.</summary>
        public MapAssignment Range(float fromLow, float fromHigh, float toLow, float toHigh, bool clamped = true)
        {
            useRange = true;
            from = new Vector2(fromLow, fromHigh);
            to = new Vector2(toLow, toHigh);
            clamp = clamped;
            return this;
        }

        public MapAssignment Curve(AnimationCurve shape)
        {
            useCurve = shape != null;
            curve = shape;
            return this;
        }

        public MapAssignment Step(float multiple)
        {
            step = multiple;
            return this;
        }

        public MapAssignment Colours(Gradient colours)
        {
            useGradient = colours != null;
            gradient = colours;
            return this;
        }

        /// <summary>
        /// Takes the value through the range, curve and step (per component). The gradient is
        /// applied by the caller from <see cref="Normalised"/>.
        /// </summary>
        public float Shape(float value)
        {
            if (useRange)
            {
                float t = Normalise(value);
                if (useCurve && curve != null) t = curve.Evaluate(t);
                value = to.x + (to.y - to.x) * t;
            }
            else if (useCurve && curve != null)
            {
                value = curve.Evaluate(value);
            }
            if (step > 0f)
                value = (float)(Math.Floor(value / step + 0.5) * step);
            return value;
        }

        /// <summary>The value at 0 to 1, for a gradient: across From when a range is set, the value itself otherwise, then the curve.</summary>
        public float Normalised(float value)
        {
            float t = useRange ? Normalise(value) : value;
            if (useCurve && curve != null) t = curve.Evaluate(t);
            return Mathf.Clamp01(t);
        }

        private float Normalise(float value)
        {
            float span = from.y - from.x;
            float t = span != 0f ? (value - from.x) / span : value >= from.x ? 1f : 0f;
            return clamp ? Mathf.Clamp01(t) : t;
        }

        public MapAssignment Clone()
        {
            MapAssignment copy = (MapAssignment)MemberwiseClone();
            copy.curve = curve != null ? new AnimationCurve(curve.keys) : null;
            if (gradient != null)
            {
                copy.gradient = new Gradient { mode = gradient.mode };
                copy.gradient.SetKeys(gradient.colorKeys, gradient.alphaKeys);
            }
            return copy;
        }
    }
}
