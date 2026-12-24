using System;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Visuals.Channels
{
    /// <summary>
    /// A number read from a stream: a field through an input and an output range. A field of several
    /// components gives its length, or one component when it is named, as in <c>world.y</c>.
    /// </summary>
    [Serializable]
    public sealed class ChannelRow
    {
        [Tooltip("The field, such as pressure, impulse or world.y. A vector gives its length. Empty: the output's high end.")]
        public string field = "";
        [Tooltip("The field's value that gives the output's low end.")]
        public float inputLow;
        [Tooltip("The field's value that gives the output's high end.")]
        public float inputHigh = 1f;
        public float outputLow;
        public float outputHigh = 1f;

        [NonSerialized] private ChannelFieldHandle _handle;
        [NonSerialized] private int _component = -1;

        public ChannelRow()
        {
        }

        public ChannelRow(string field, float inputLow = 0f, float inputHigh = 1f, float outputLow = 0f, float outputHigh = 1f)
        {
            this.field = field;
            this.inputLow = inputLow;
            this.inputHigh = inputHigh;
            this.outputLow = outputLow;
            this.outputHigh = outputHigh;
        }

        /// <summary>Finds the field in a schema. Null, or what is wrong.</summary>
        internal string Resolve(ChannelSchema schema, string row)
        {
            _handle = default;
            _component = -1;
            if (string.IsNullOrWhiteSpace(field)) return null;
            if (!ChannelSchema.TryParseComponent(field, out string name, out string part, out int component))
                return $"{row}: '{part}' is no component.";
            if (!schema.TryGetHandle(name, out ChannelFieldHandle handle))
                return $"{row}: '{schema.Name}' has no field '{name}' (it has {schema.FieldNames()}).";
            if (component >= handle.Width) return $"{row}: '{name}' has no component '{part}'.";
            _handle = handle;
            _component = component;
            return null;
        }

        internal float Read(in StreamView view)
        {
            ReadOnlySpan<float> values = _handle.IsValid ? view.Field(_handle) : default;
            if (values.Length == 0) return outputHigh;
            float value;
            if (_component >= 0) value = values[_component];
            else if (values.Length == 1) value = values[0];
            else
            {
                float sum = 0f;
                for (int i = 0; i < values.Length; i++) sum += values[i] * values[i];
                value = Mathf.Sqrt(sum);
            }
            float t = Mathf.Approximately(inputLow, inputHigh)
                ? (value >= inputHigh ? 1f : 0f)
                : Mathf.Clamp01((value - inputLow) / (inputHigh - inputLow));
            return Mathf.LerpUnclamped(outputLow, outputHigh, t);
        }

        /// <summary>Finds a field of three components. An empty name is none, and no fault.</summary>
        internal static string ResolveVector(ChannelSchema schema, string field, string row, out ChannelFieldHandle handle)
        {
            handle = default;
            if (string.IsNullOrWhiteSpace(field)) return null;
            return schema.TryGetHandle(field.Trim(), ChannelFieldType.Vector3, out handle)
                ? null
                : $"{row}: '{schema.Name}' has no vector3 '{field}' (it has {schema.FieldNames()}).";
        }
    }
}
