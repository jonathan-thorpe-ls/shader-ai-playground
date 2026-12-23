using System;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// How a weight follows an attribute. The values of the first three match
    /// <see cref="RegionWeightShape"/>, so serialized region deformers keep their meaning.
    /// </summary>
    public enum AttributeWeightShape
    {
        /// <summary>1 everywhere; no attribute is read.</summary>
        Uniform = 0,
        /// <summary>1 at the position, falling to 0 at a distance of the width; may wrap from 1 to 0.</summary>
        Band = 1,
        /// <summary>1 behind the position (where the attribute is lower), 0 ahead of it, easing over the width.</summary>
        Front = 2,
        /// <summary>The normalised attribute itself, or one minus it when inverted.</summary>
        Ramp = 3
    }

    /// <summary>
    /// A weight as a component serializes it: the shape, the attribute it follows and
    /// where the band or front is. <see cref="AttributeWeight"/> is what a kernel binds.
    /// </summary>
    [Serializable]
    public struct AttributeWeightSettings
    {
        [Tooltip("Uniform: everywhere. Band: round the position. Front: everything the position has passed. " +
                 "Ramp: the attribute itself, more where it is larger (less when inverted).")]
        public AttributeWeightShape shape;
        [Tooltip("A scalar attribute of the geometry, such as ArrivalTime or DistanceFromRoot. Not used by Uniform.")]
        public string attribute;
        [Tooltip("Attribute values mapped to 0 and 1. Leave both at 0 to use the range the attribute declares.")]
        public Vector2 range;
        [Tooltip("Where the band or front is, from 0 to 1 over the attribute's range.")]
        public float position;
        [Tooltip("How fast the band or front moves on its own, in ranges per second.")]
        public float speed;
        [Min(0f), Tooltip("Band: distance from the position at which it fades to zero. Front: softness of its edge.")]
        public float width;
        [Tooltip("Band only: a band leaving at 1 re-enters at 0.")]
        public bool loop;
        [Tooltip("Ramp only: more where the attribute is smaller.")]
        public bool invert;
        [Tooltip("Scales the weight everywhere. 0 turns it off.")]
        public float amount;

        public static AttributeWeightSettings Default(
            string attribute, AttributeWeightShape shape = AttributeWeightShape.Front) => new()
        {
            shape = shape,
            attribute = attribute,
            width = 0.15f,
            amount = 1f
        };
    }

    /// <summary>
    /// One definition of "weight from an attribute" (model importer phase 2, §1.2), used by
    /// vertex deformers, channel effects, region deformers and shape masks, with its HLSL
    /// twin in <c>AttributeWeight.hlsl</c>. For an element whose attribute, mapped to 0 to 1
    /// by its range, is <c>a</c>, the weight is the shape at <c>a</c> times
    /// <see cref="Amount"/>. A missing attribute, or one that is not a scalar in the domain
    /// asked for, gives weight 0 everywhere: <see cref="Problem"/> says why.
    /// <para>
    /// Plain C#: components configure one each frame and tests use it directly. Setting the
    /// attribute by name (<see cref="SetAttribute"/>) builds the id only when the name
    /// changes, so a frame allocates nothing.
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class AttributeWeight
    {
        private static readonly int AttributeBufferId = Shader.PropertyToID("_WeightAttribute");
        private static readonly int ShapeId = Shader.PropertyToID("_WeightShape");
        private static readonly int MinimumId = Shader.PropertyToID("_WeightMinimum");
        private static readonly int InverseRangeId = Shader.PropertyToID("_WeightInverseRange");
        private static readonly int PositionId = Shader.PropertyToID("_WeightPosition");
        private static readonly int WidthId = Shader.PropertyToID("_WeightWidth");
        private static readonly int LoopId = Shader.PropertyToID("_WeightLoop");
        private static readonly int InvertId = Shader.PropertyToID("_WeightInvert");
        private static readonly int AmountId = Shader.PropertyToID("_WeightAmount");

        private string _attributeName;

        public AttributeWeightShape Shape = AttributeWeightShape.Uniform;
        public AttributeId Attribute;
        /// <summary>Attribute values mapped to 0 and 1. Equal values mean "use the declared range".</summary>
        public float Minimum;
        public float Maximum;
        /// <summary>Where the band or front is, in the 0 to 1 range of the attribute.</summary>
        public float Position;
        /// <summary>Band: distance from the position at which it reaches zero. Front: how soft its edge is.</summary>
        public float Width = 0.15f;
        /// <summary>Band only: treat the range as a loop, so a band leaving at 1 enters at 0.</summary>
        public bool Loop;
        /// <summary>Ramp only: one minus the attribute.</summary>
        public bool Invert;
        public float Amount = 1f;

        /// <summary>Sets <see cref="Attribute"/> from a name, rebuilding the id only when the name changes.</summary>
        public void SetAttribute(string name)
        {
            if (string.Equals(_attributeName, name, StringComparison.Ordinal))
                return;
            _attributeName = name;
            Attribute = string.IsNullOrWhiteSpace(name) ? default : new AttributeId(name);
        }

        /// <summary>
        /// Copies serialized settings, with the position advanced by <c>speed × time</c>.
        /// The values given override the settings' own (a component passes its controlled ones).
        /// </summary>
        public void Configure(
            in AttributeWeightSettings settings, float position, float width, float speed, float amount, float time)
        {
            SetAttribute(settings.attribute);
            Shape = settings.shape;
            Minimum = settings.range.x;
            Maximum = settings.range.y;
            Position = position + speed * time;
            Width = Mathf.Max(0f, width);
            Loop = settings.loop;
            Invert = settings.invert;
            Amount = amount;
        }

        public void Configure(in AttributeWeightSettings settings, float time) =>
            Configure(settings, settings.position, settings.width, settings.speed, settings.amount, time);

        /// <summary>The attribute's buffer, when the shape needs one and the geometry has it as a scalar of <paramref name="domain"/>.</summary>
        public bool TryResolve(GeometryResource geometry, AttributeDomain domain, out AttributeSet.Entry entry)
        {
            entry = default;
            return geometry != null && !string.IsNullOrEmpty(Attribute.Value) &&
                geometry.Attributes.TryGet(Attribute, out entry) &&
                entry.Descriptor.Domain == domain &&
                entry.Descriptor.Format == AttributeFormat.Float;
        }

        /// <summary>Why the weight is zero everywhere on this geometry, or null when it is not.</summary>
        public string Problem(GeometryResource geometry, AttributeDomain domain)
        {
            if (Shape == AttributeWeightShape.Uniform || geometry == null)
                return null;
            string scalar = domain == AttributeDomain.Region ? "per-region scalar" : "per-vertex scalar";
            if (string.IsNullOrEmpty(Attribute.Value))
                return $"A {Shape} weight needs a {scalar} attribute to follow.";
            if (!geometry.Attributes.TryGet(Attribute, out AttributeSet.Entry entry))
                return $"The geometry has no attribute '{Attribute.Value}'; the weight is 0 everywhere.";
            if (entry.Descriptor.Domain != domain || entry.Descriptor.Format != AttributeFormat.Float)
                return $"Attribute '{Attribute.Value}' is {entry.Descriptor.Domain} {entry.Descriptor.Format}; " +
                       $"a weight needs a {scalar}. The weight is 0 everywhere.";
            return null;
        }

        /// <summary>The attribute values that map to 0 and 1: the given range, else the declared one, else 0 to 1.</summary>
        public void ResolvedRange(in AttributeSet.Entry entry, out float minimum, out float maximum)
        {
            minimum = Minimum;
            maximum = Maximum;
            if (maximum > minimum)
                return;
            AttributeMetadata metadata = entry.Descriptor.Metadata;
            bool declared = metadata != null && metadata.HasRange;
            minimum = declared ? metadata.Minimum : 0f;
            maximum = declared ? metadata.Maximum : 1f;
        }

        /// <summary>Records the weight's parameters and attribute buffer for a kernel that includes AttributeWeight.hlsl.</summary>
        public void Bind(
            CommandBuffer command, ComputeShader shader, int kernel, GeometryResource geometry, AttributeDomain domain)
        {
            AttributeWeightShape shape = Shape;
            float amount = Amount;
            float minimum = 0f, maximum = 1f;
            GraphicsBuffer values = null;
            if (shape != AttributeWeightShape.Uniform)
            {
                if (TryResolve(geometry, domain, out AttributeSet.Entry entry))
                {
                    values = entry.Buffer;
                    ResolvedRange(entry, out minimum, out maximum);
                }
                else
                {
                    // Without its attribute a shape has nowhere to be: weight 0 everywhere.
                    shape = AttributeWeightShape.Uniform;
                    amount = 0f;
                }
            }
            command.SetComputeBufferParam(shader, kernel, AttributeBufferId, values ?? geometry.Neutral);
            command.SetComputeIntParam(shader, ShapeId, (int)shape);
            command.SetComputeFloatParam(shader, MinimumId, minimum);
            command.SetComputeFloatParam(shader, InverseRangeId, 1f / Mathf.Max(maximum - minimum, 1e-6f));
            command.SetComputeFloatParam(shader, PositionId,
                Loop && shape == AttributeWeightShape.Band ? Mathf.Repeat(Position, 1f) : Position);
            command.SetComputeFloatParam(shader, WidthId, Mathf.Max(0f, Width));
            command.SetComputeIntParam(shader, LoopId, Loop ? 1 : 0);
            command.SetComputeIntParam(shader, InvertId, Invert ? 1 : 0);
            command.SetComputeFloatParam(shader, AmountId, Finite(amount));
        }

        /// <summary>The shape at a normalised value <paramref name="a"/>, before the amount: the CPU twin of PG_WeightShapeAt.</summary>
        public float ShapeAt(float a)
        {
            switch (Shape)
            {
                case AttributeWeightShape.Uniform:
                    return 1f;
                case AttributeWeightShape.Ramp:
                    return Invert ? 1f - a : a;
                case AttributeWeightShape.Front:
                {
                    float width = Mathf.Max(Width, 1e-5f);
                    return 1f - SmoothStep(Position - width, Position, a);
                }
                default:
                {
                    float position = Loop ? Mathf.Repeat(Position, 1f) : Position;
                    float distance = Mathf.Abs(a - position);
                    if (Loop)
                        distance = Mathf.Min(distance, 1f - distance);
                    return 1f - SmoothStep(0f, Mathf.Max(Width, 1e-5f), distance);
                }
            }
        }

        /// <summary>The weight of a raw attribute value mapped by [minimum, maximum], amount included.</summary>
        public float Evaluate(float value, float minimum, float maximum)
        {
            float a = Mathf.Clamp01((value - minimum) / Mathf.Max(maximum - minimum, 1e-6f));
            return Amount * ShapeAt(a);
        }

        /// <summary>The CPU twin of PG_AttributeRim.</summary>
        public float RimAt(float a)
        {
            if (Shape != AttributeWeightShape.Front && Shape != AttributeWeightShape.Band)
                return 0f;
            float shape = ShapeAt(a);
            return Amount * 4f * shape * (1f - shape);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Finite(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
    }
}
