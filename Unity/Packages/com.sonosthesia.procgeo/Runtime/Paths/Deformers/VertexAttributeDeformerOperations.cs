using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Which way an attribute offset pushes a vertex.</summary>
    public enum VertexOffsetDirection
    {
        /// <summary>Along the vertex's base normal: a swelling.</summary>
        Normal = 0,
        /// <summary>
        /// Along a per-vertex Float3 attribute (such as FlowDirection), given at rest and turned
        /// with the surface: it is carried in the rest tangent frame into the base one.
        /// </summary>
        Attribute = 1,
        /// <summary>Along one fixed axis in the geometry's local space.</summary>
        Axis = 2
    }

    /// <summary>
    /// Base of the vertex deformers whose strength is an attribute weight (model importer
    /// phase 2, M9a): each binds one <see cref="AttributeWeight"/> over a vertex scalar and
    /// the rest streams, and multiplies its offset by the weight and the spatial falloff.
    /// </summary>
    [NoAutoStaticsCleanup]
    public abstract class VertexAttributeDeformerOperation : VertexDeformerOperation
    {
        private const string ShaderPath = "ProcGeo/Deformers/VertexAttribute";
        private static readonly int RestPositionsId = Shader.PropertyToID("_RestPositions");
        private static readonly int RestNormalsId = Shader.PropertyToID("_RestNormals");
        private static readonly int RestTangentsId = Shader.PropertyToID("_RestTangents");

        /// <summary>Where the deformer acts; configured each frame by its component.</summary>
        public readonly AttributeWeight Weight = new();

        protected static ComputeKernelReference Load(string kernel) => new(ShaderPath, kernel);

        protected sealed override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in VertexDeformerContext context)
        {
            GeometryResource geometry = context.Geometry;
            AttributeSet attributes = geometry.Attributes;
            command.SetComputeBufferParam(shader, kernel, RestPositionsId,
                attributes.Require(AttributeIds.RestPosition).Buffer);
            command.SetComputeBufferParam(shader, kernel, RestNormalsId,
                attributes.Require(AttributeIds.RestNormal).Buffer);
            command.SetComputeBufferParam(shader, kernel, RestTangentsId,
                attributes.Require(AttributeIds.RestTangent).Buffer);
            Weight.Bind(command, shader, kernel, geometry, AttributeDomain.Vertex);
            SetOwnParameters(command, shader, kernel, context);
        }

        protected abstract void SetOwnParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in VertexDeformerContext context);

        protected static float Finite(float value, float limit) =>
            float.IsFinite(value) ? Mathf.Clamp(value, -limit, limit) : 0f;
    }

    /// <summary>
    /// <c>direction × amount × weight</c>: a swelling where a front has passed, a bulge that
    /// slides along the flow. The stage clamps the total to its maximum displacement.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class VertexAttributeOffsetOperation : VertexAttributeDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference = Load("AddVertexAttributeOffset");
        private static readonly int AmountId = Shader.PropertyToID("_OffsetAmount");
        private static readonly int ModeId = Shader.PropertyToID("_OffsetMode");
        private static readonly int AxisId = Shader.PropertyToID("_OffsetAxis");
        private static readonly int DirectionsId = Shader.PropertyToID("_OffsetDirections");

        public float Amount;
        public VertexOffsetDirection Direction = VertexOffsetDirection.Normal;
        /// <summary>A per-vertex Float3 attribute, for <see cref="VertexOffsetDirection.Attribute"/>.</summary>
        public AttributeId DirectionAttribute;
        public Vector3 Axis = Vector3.up;

        protected override ComputeKernelReference Kernel => KernelReference;

        /// <summary>The direction attribute's buffer, when the mode needs one and the geometry has it.</summary>
        public bool TryResolveDirection(GeometryResource geometry, out AttributeSet.Entry entry)
        {
            entry = default;
            return geometry != null && !string.IsNullOrEmpty(DirectionAttribute.Value) &&
                geometry.Attributes.TryGet(DirectionAttribute, out entry) &&
                entry.Descriptor.Domain == AttributeDomain.Vertex &&
                entry.Descriptor.Format == AttributeFormat.Float3;
        }

        /// <summary>Why the offset is zero because of its direction, or null.</summary>
        public string DirectionProblem(GeometryResource geometry)
        {
            if (Direction != VertexOffsetDirection.Attribute || geometry == null)
                return null;
            if (TryResolveDirection(geometry, out _))
                return null;
            return string.IsNullOrEmpty(DirectionAttribute.Value)
                ? "The direction is an attribute, but none is named; the offset is 0."
                : $"The geometry has no per-vertex Float3 attribute '{DirectionAttribute.Value}'; the offset is 0.";
        }

        protected override void SetOwnParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in VertexDeformerContext context)
        {
            float amount = Finite(Amount, 2f);
            GraphicsBuffer directions = null;
            VertexOffsetDirection mode = Direction;
            if (mode == VertexOffsetDirection.Attribute)
            {
                if (TryResolveDirection(context.Geometry, out AttributeSet.Entry entry))
                    directions = entry.Buffer;
                else
                    amount = 0f;
            }
            Vector3 axis = Axis.sqrMagnitude > 1e-12f ? Axis.normalized : Vector3.zero;
            command.SetComputeFloatParam(shader, AmountId, amount);
            command.SetComputeIntParam(shader, ModeId, (int)mode);
            command.SetComputeVectorParam(shader, AxisId, axis);
            command.SetComputeBufferParam(shader, kernel, DirectionsId,
                directions ?? context.Geometry.Attributes.Require(AttributeIds.RestNormal).Buffer);
        }
    }

    /// <summary>
    /// A wave along the base normal whose phase is an attribute:
    /// <c>amplitude × sin(2π (cycles × a − speed × time)) × weight</c>, where <c>a</c> is the
    /// attribute mapped to 0 to 1 by its range. Over a surface distance the crests are lines
    /// of equal distance, so the wave follows the surface round a bend.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class VertexAttributeWaveOperation : VertexAttributeDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference = Load("AddVertexAttributeWave");
        private static readonly int PhaseValuesId = Shader.PropertyToID("_WavePhaseValues");
        private static readonly int PhaseMinimumId = Shader.PropertyToID("_WavePhaseMinimum");
        private static readonly int PhaseInverseRangeId = Shader.PropertyToID("_WavePhaseInverseRange");
        private static readonly int AmplitudeId = Shader.PropertyToID("_WaveAmplitude");
        private static readonly int CyclesId = Shader.PropertyToID("_WaveCycles");
        private static readonly int SpeedId = Shader.PropertyToID("_WaveSpeed");

        private readonly AttributeWeight _phase = new() { Shape = AttributeWeightShape.Ramp };

        public float Amplitude;
        public float Cycles = 4f;
        /// <summary>Cycles per second; positive runs towards larger attribute values.</summary>
        public float Speed = 0.5f;
        /// <summary>The scalar the phase follows, such as SurfaceDistance.</summary>
        public AttributeId PhaseAttribute;
        /// <summary>Attribute values mapped to 0 and 1. Equal values mean "use the declared range".</summary>
        public float PhaseMinimum;
        public float PhaseMaximum;

        protected override ComputeKernelReference Kernel => KernelReference;

        /// <summary>Why the wave is zero because of its phase attribute, or null.</summary>
        public string PhaseProblem(GeometryResource geometry)
        {
            if (geometry == null)
                return null;
            string name = PhaseAttribute.Value;
            if (string.IsNullOrEmpty(name))
                return "The wave needs a per-vertex scalar attribute for its phase; it is 0 everywhere.";
            if (!geometry.Attributes.TryGet(PhaseAttribute, out AttributeSet.Entry entry))
                return $"The geometry has no attribute '{name}'; the wave is 0 everywhere.";
            if (entry.Descriptor.Domain != AttributeDomain.Vertex || entry.Descriptor.Format != AttributeFormat.Float)
                return $"Attribute '{name}' is {entry.Descriptor.Domain} {entry.Descriptor.Format}; the wave's " +
                       "phase needs a per-vertex scalar. The wave is 0 everywhere.";
            return null;
        }

        /// <summary>The phase's resolved range on <paramref name="geometry"/>, for Inspectors and tests.</summary>
        public bool TryResolvePhaseRange(GeometryResource geometry, out float minimum, out float maximum)
        {
            _phase.Attribute = PhaseAttribute;
            _phase.Minimum = PhaseMinimum;
            _phase.Maximum = PhaseMaximum;
            minimum = 0f;
            maximum = 1f;
            if (!_phase.TryResolve(geometry, AttributeDomain.Vertex, out AttributeSet.Entry entry))
                return false;
            _phase.ResolvedRange(entry, out minimum, out maximum);
            return true;
        }

        /// <summary>The CPU twin of the kernel, before weight and falloff: the offset along the normal.</summary>
        public float Evaluate(float value, float minimum, float maximum, float time)
        {
            float a = Mathf.Clamp01((value - minimum) / Mathf.Max(maximum - minimum, 1e-6f));
            return Finite(Amplitude, 2f) * Mathf.Sin(2f * Mathf.PI * (Cycles * a - Speed * time));
        }

        protected override void SetOwnParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in VertexDeformerContext context)
        {
            float amplitude = Finite(Amplitude, 2f);
            GraphicsBuffer values = null;
            float minimum = 0f, maximum = 1f;
            _phase.Attribute = PhaseAttribute;
            _phase.Minimum = PhaseMinimum;
            _phase.Maximum = PhaseMaximum;
            if (_phase.TryResolve(context.Geometry, AttributeDomain.Vertex, out AttributeSet.Entry entry))
            {
                values = entry.Buffer;
                _phase.ResolvedRange(entry, out minimum, out maximum);
            }
            else
                amplitude = 0f;
            command.SetComputeBufferParam(shader, kernel, PhaseValuesId, values ?? context.Geometry.Neutral);
            command.SetComputeFloatParam(shader, PhaseMinimumId, minimum);
            command.SetComputeFloatParam(shader, PhaseInverseRangeId, 1f / Mathf.Max(maximum - minimum, 1e-6f));
            command.SetComputeFloatParam(shader, AmplitudeId, amplitude);
            command.SetComputeFloatParam(shader, CyclesId, Finite(Cycles, 1e4f));
            command.SetComputeFloatParam(shader, SpeedId, Finite(Speed, 1e4f));
        }
    }

    /// <summary>
    /// Smooth noise of the rest position and time along the base normal, scaled by the
    /// weight: with an inverted ramp over thickness, thin parts flutter and thick ones stay.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class VertexAttributeNoiseOperation : VertexAttributeDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference = Load("AddVertexAttributeNoise");
        private static readonly int AmplitudeId = Shader.PropertyToID("_NoiseAmplitude");
        private static readonly int FrequencyId = Shader.PropertyToID("_NoiseFrequency");
        private static readonly int SpeedId = Shader.PropertyToID("_NoiseSpeed");
        private static readonly int SeedId = Shader.PropertyToID("_NoiseSeed");

        public float Amplitude;
        /// <summary>Noise cells per unit of rest position.</summary>
        public float Frequency = 2f;
        /// <summary>How fast the noise changes, in cells per second.</summary>
        public float Speed = 0.5f;
        public int Seed;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override void SetOwnParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in VertexDeformerContext context)
        {
            command.SetComputeFloatParam(shader, AmplitudeId, Finite(Amplitude, 2f));
            command.SetComputeFloatParam(shader, FrequencyId, Mathf.Max(0f, Finite(Frequency, 1e4f)));
            command.SetComputeFloatParam(shader, SpeedId, Finite(Speed, 1e4f));
            command.SetComputeIntParam(shader, SeedId, Seed);
        }
    }
}
