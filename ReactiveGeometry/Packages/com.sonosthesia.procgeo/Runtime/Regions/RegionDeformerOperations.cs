using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Which regions a <see cref="RegionMotionOperation"/> moves, and how strongly.</summary>
    public enum RegionWeightShape
    {
        /// <summary>Every region, equally.</summary>
        Uniform = 0,
        /// <summary>A soft band centred on one value of a per-region scalar: a wave that passes.</summary>
        Band = 1,
        /// <summary>Every region whose scalar the position has passed: a change that stays.</summary>
        Front = 2
    }

    /// <summary>
    /// Base for region deformers implemented as one compute kernel over every region.
    /// The kernel includes RegionSet.hlsl and SpatialFalloff.hlsl. Plain C# so tests and
    /// components share the same code.
    /// </summary>
    public abstract class RegionDeformerOperation : IRegionDeformer
    {
        /// <summary>Spatial falloff in geometry local space, measured at region centres; disabled means uniform.</summary>
        public SpatialSourceParameters Source;

        public bool Enabled { get; set; } = true;

        protected abstract ComputeKernelReference Kernel { get; }

        public void Record(CommandBuffer command, in RegionDeformerContext context)
        {
            ComputeShader shader = Kernel.Shader;
            int kernel = Kernel.Kernel;
            context.BindInputs(command, shader, kernel);
            SpatialSourceBinding.Bind(command, shader, Source);
            SetParameters(command, shader, kernel, context);
            context.Dispatch(command, shader, kernel);
        }

        protected abstract void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in RegionDeformerContext context);
    }

    /// <summary>
    /// Lifts, drifts, spins, tumbles and scales regions by a weight. The weight is the
    /// same everywhere, or follows a per-region scalar attribute (the order plates
    /// break in, say), so that moving <see cref="Position"/> sends a wave or a front
    /// across the regions.
    /// </summary>
    public sealed class RegionMotionOperation : RegionDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference =
            new("ProcGeo/Deformers/RegionMotion", "AddRegionMotion");
        private static readonly int AttributeId = Shader.PropertyToID("_MotionAttribute");
        private static readonly int ShapeId = Shader.PropertyToID("_MotionShape");
        private static readonly int MinimumId = Shader.PropertyToID("_MotionMinimum");
        private static readonly int InverseRangeId = Shader.PropertyToID("_MotionInverseRange");
        private static readonly int PositionId = Shader.PropertyToID("_MotionPosition");
        private static readonly int WidthId = Shader.PropertyToID("_MotionWidth");
        private static readonly int LoopId = Shader.PropertyToID("_MotionLoop");
        private static readonly int AmountId = Shader.PropertyToID("_MotionAmount");
        private static readonly int LiftId = Shader.PropertyToID("_MotionLift");
        private static readonly int DriftId = Shader.PropertyToID("_MotionDrift");
        private static readonly int SpinId = Shader.PropertyToID("_MotionSpin");
        private static readonly int TumbleId = Shader.PropertyToID("_MotionTumble");
        private static readonly int ScaleId = Shader.PropertyToID("_MotionScale");
        private static readonly int VariationId = Shader.PropertyToID("_MotionVariation");
        private static readonly int SeedId = Shader.PropertyToID("_MotionSeed");

        public RegionWeightShape Shape = RegionWeightShape.Uniform;
        /// <summary>The per-region scalar a band or front travels over.</summary>
        public AttributeId Attribute;
        /// <summary>Attribute values mapped to 0 and 1. Equal values mean "use the declared range".</summary>
        public float Minimum;
        public float Maximum;
        /// <summary>Where the band or front is, in the 0 to 1 range of the attribute.</summary>
        public float Position;
        /// <summary>Band: distance from the centre at which it reaches zero. Front: how soft its edge is.</summary>
        public float Width = 0.15f;
        /// <summary>Band only: treat the range as a loop, so a band leaving at 1 enters at 0.</summary>
        public bool Loop;
        /// <summary>Scales the weight of every region.</summary>
        public float Amount = 1f;

        /// <summary>Distance along the region's axis at weight 1.</summary>
        public float Lift;
        /// <summary>Offset in geometry local space at weight 1.</summary>
        public Vector3 Drift;
        /// <summary>Turn about the region's axis at weight 1.</summary>
        public float SpinRadians;
        /// <summary>Turn about a direction of the region's own at weight 1.</summary>
        public float TumbleRadians;
        /// <summary>Scale about the region's centre at weight 1.</summary>
        public float Scale = 1f;
        /// <summary>From 0 to 1: how much less than the full motion a region may get, region by region.</summary>
        public float Variation;
        public int Seed;

        protected override ComputeKernelReference Kernel => KernelReference;

        /// <summary>
        /// True when <see cref="Shape"/> needs an attribute and the geometry has it as a
        /// per-region scalar. A uniform shape needs none.
        /// </summary>
        public bool ResolvesOn(GeometryResource geometry) =>
            Shape == RegionWeightShape.Uniform || TryResolve(geometry, out _);

        private bool TryResolve(GeometryResource geometry, out AttributeSet.Entry entry)
        {
            entry = default;
            return !string.IsNullOrEmpty(Attribute.Value) &&
                geometry.Attributes.TryGet(Attribute, out entry) &&
                entry.Descriptor.Domain == AttributeDomain.Region &&
                entry.Descriptor.Format == AttributeFormat.Float;
        }

        protected override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in RegionDeformerContext context)
        {
            RegionWeightShape shape = Shape;
            float amount = Amount;
            float minimum = Minimum;
            float maximum = Maximum;
            GraphicsBuffer values = context.Buffers.Neutral;
            if (shape != RegionWeightShape.Uniform)
            {
                if (TryResolve(context.Geometry, out AttributeSet.Entry entry))
                {
                    values = entry.Buffer;
                    if (maximum <= minimum)
                    {
                        AttributeMetadata metadata = entry.Descriptor.Metadata;
                        bool declared = metadata != null && metadata.HasRange;
                        minimum = declared ? metadata.Minimum : 0f;
                        maximum = declared ? metadata.Maximum : 1f;
                    }
                }
                else
                {
                    // Without its attribute a band or front has nowhere to be: nothing moves.
                    shape = RegionWeightShape.Uniform;
                    amount = 0f;
                }
            }
            command.SetComputeBufferParam(shader, kernel, AttributeId, values);
            command.SetComputeIntParam(shader, ShapeId, (int)shape);
            command.SetComputeFloatParam(shader, MinimumId, minimum);
            command.SetComputeFloatParam(shader, InverseRangeId, 1f / Mathf.Max(maximum - minimum, 1e-6f));
            command.SetComputeFloatParam(shader, PositionId,
                Loop && shape == RegionWeightShape.Band ? Mathf.Repeat(Position, 1f) : Position);
            command.SetComputeFloatParam(shader, WidthId, Mathf.Max(0f, Width));
            command.SetComputeIntParam(shader, LoopId, Loop ? 1 : 0);
            command.SetComputeFloatParam(shader, AmountId, amount);
            command.SetComputeFloatParam(shader, LiftId, Lift);
            command.SetComputeVectorParam(shader, DriftId, Drift);
            command.SetComputeFloatParam(shader, SpinId, SpinRadians);
            command.SetComputeFloatParam(shader, TumbleId, TumbleRadians);
            command.SetComputeFloatParam(shader, ScaleId, Mathf.Max(0f, Scale));
            command.SetComputeFloatParam(shader, VariationId, Mathf.Clamp01(Variation));
            command.SetComputeIntParam(shader, SeedId, Seed);
        }
    }
}
