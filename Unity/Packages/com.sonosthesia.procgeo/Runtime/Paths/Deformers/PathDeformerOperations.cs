using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Base for path deformers implemented as one compute kernel over every sample of a
    /// path set. The kernel includes PathSet.hlsl and SpatialFalloff.hlsl; the pipeline
    /// applies per-sample response, clamping and hierarchy attachment afterwards.
    /// Plain C# so tests and components share the same code.
    /// </summary>
    public abstract class PathDeformerOperation : IPathDeformer
    {
        /// <summary>Spatial falloff in geometry local space; disabled means uniform.</summary>
        public SpatialSourceParameters Source;

        public bool Enabled { get; set; } = true;
        public virtual bool IsDynamic => false;

        protected abstract ComputeKernelReference Kernel { get; }

        public void Record(CommandBuffer command, in PathDeformerContext context)
        {
            ComputeShader shader = Kernel.Shader;
            int kernel = Kernel.Kernel;
            context.BindInputs(command, shader, kernel);
            SpatialSourceBinding.Bind(command, shader, Source);
            SetParameters(command, shader, kernel, context);
            context.Dispatch(command, shader, kernel);
        }

        protected abstract void SetParameters(
            CommandBuffer command,
            ComputeShader shader,
            int kernel,
            in PathDeformerContext context);

        protected static ComputeKernelReference Load(string shader, string kernel) =>
            new($"ProcGeo/Deformers/{shader}", kernel);
    }

    /// <summary>Translates samples by a constant offset.</summary>
    [NoAutoStaticsCleanup]
    public sealed class PathOffsetOperation : PathDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference = Load("PathOffset", "AddPathOffset");
        private static readonly int OffsetId = Shader.PropertyToID("_PathOffset");

        public Vector3 Offset;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in PathDeformerContext context) =>
            command.SetComputeVectorParam(shader, OffsetId, Offset);
    }

    /// <summary>Rotates samples about a pivot and axis, masked along each path.</summary>
    [NoAutoStaticsCleanup]
    public sealed class PathBendOperation : PathDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference = Load("PathBend", "AddPathBend");
        private static readonly int PivotId = Shader.PropertyToID("_BendPivot");
        private static readonly int AxisId = Shader.PropertyToID("_BendAxis");
        private static readonly int AngleId = Shader.PropertyToID("_BendAngle");
        private static readonly int StartId = Shader.PropertyToID("_BendFalloffStart");
        private static readonly int EndId = Shader.PropertyToID("_BendFalloffEnd");

        public Vector3 Pivot;
        public Vector3 Axis = Vector3.up;
        public float AngleRadians;
        public float FalloffStart;
        public float FalloffEnd = 1f;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in PathDeformerContext context)
        {
            Vector3 axis = Axis.sqrMagnitude > 1e-8f ? Axis.normalized : Vector3.up;
            float start = Mathf.Clamp01(FalloffStart);
            command.SetComputeVectorParam(shader, PivotId, Pivot);
            command.SetComputeVectorParam(shader, AxisId, axis);
            command.SetComputeFloatParam(shader, AngleId, AngleRadians);
            command.SetComputeFloatParam(shader, StartId, start);
            command.SetComputeFloatParam(shader, EndId, Mathf.Clamp(FalloffEnd, start, 1f));
        }
    }

    /// <summary>Twists frames about the tangent, masked along each path.</summary>
    [NoAutoStaticsCleanup]
    public sealed class PathTwistOperation : PathDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference = Load("PathTwist", "AddPathTwist");
        private static readonly int TwistId = Shader.PropertyToID("_Twist");
        private static readonly int StartId = Shader.PropertyToID("_TwistMaskStart");
        private static readonly int EndId = Shader.PropertyToID("_TwistMaskEnd");

        public float AngleRadians;
        public float MaskStart;
        public float MaskEnd = 1f;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in PathDeformerContext context)
        {
            float start = Mathf.Clamp01(MaskStart);
            command.SetComputeFloatParam(shader, TwistId, AngleRadians);
            command.SetComputeFloatParam(shader, StartId, start);
            command.SetComputeFloatParam(shader, EndId, Mathf.Clamp(MaskEnd, start, 1f));
        }
    }

    /// <summary>
    /// Longitudinal sine wave. Direct mode adds positions; dynamic mode adds forces
    /// for the bounded path integrator.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class PathWaveOperation : PathDeformerOperation
    {
        private static readonly ComputeKernelReference DirectKernel = Load("PathWave", "AddPathWave");
        private static readonly ComputeKernelReference ForceKernel = Load("PathWave", "AddPathWaveForce");
        private static readonly int DirectionId = Shader.PropertyToID("_WaveDirection");
        private static readonly int AmplitudeId = Shader.PropertyToID("_WaveAmplitude");
        private static readonly int FrequencyId = Shader.PropertyToID("_WaveFrequency");
        private static readonly int SpeedId = Shader.PropertyToID("_WaveSpeed");
        private static readonly int PhaseId = Shader.PropertyToID("_WavePhase");

        public Vector3 Direction = Vector3.up;
        public float Amplitude;
        /// <summary>Open path: radians per unit length. Closed path: cycles per loop.</summary>
        public float Frequency;
        public float Speed;
        public float Phase;
        public bool Dynamic;

        public override bool IsDynamic => Dynamic;
        protected override ComputeKernelReference Kernel => Dynamic ? ForceKernel : DirectKernel;

        protected override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in PathDeformerContext context)
        {
            command.SetComputeVectorParam(shader, DirectionId,
                Direction.sqrMagnitude > 1e-8f ? Direction.normalized : Vector3.up);
            command.SetComputeFloatParam(shader, AmplitudeId, Amplitude);
            command.SetComputeFloatParam(shader, FrequencyId, Mathf.Abs(Frequency));
            command.SetComputeFloatParam(shader, SpeedId, Speed);
            command.SetComputeFloatParam(shader, PhaseId, Phase);
        }
    }

    /// <summary>
    /// Periodic value-noise fBM along each path, applied along a basis expressed in the
    /// rest frame (tangent, normal, binormal). Closed paths wrap seamlessly.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class PathNoiseOperation : PathDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference = Load("PathNoise", "AddPathNoise");
        private static readonly int SeedId = Shader.PropertyToID("_PathNoiseSeed");
        private static readonly int OctavesId = Shader.PropertyToID("_PathNoiseOctaves");
        private static readonly int FrequencyId = Shader.PropertyToID("_PathNoiseFrequency");
        private static readonly int SpeedId = Shader.PropertyToID("_PathNoiseSpeed");
        private static readonly int PhaseId = Shader.PropertyToID("_PathNoisePhase");
        private static readonly int LacunarityId = Shader.PropertyToID("_PathNoiseLacunarity");
        private static readonly int GainId = Shader.PropertyToID("_PathNoiseGain");
        private static readonly int AmplitudeId = Shader.PropertyToID("_PathNoiseAmplitude");
        private static readonly int BasisId = Shader.PropertyToID("_PathNoiseBasis");

        public float Amplitude;
        public float Frequency = 3f;
        public float Speed;
        public float Phase;
        public int Seed;
        public int Octaves = 3;
        public float Lacunarity = 2f;
        public float Gain = 0.5f;
        public Vector3 Basis = new(0f, 1f, 0.35f);

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in PathDeformerContext context)
        {
            command.SetComputeIntParam(shader, SeedId, Seed);
            command.SetComputeIntParam(shader, OctavesId, Mathf.Clamp(Octaves, 1, 6));
            command.SetComputeFloatParam(shader, FrequencyId, Mathf.Max(Frequency, 0.0001f));
            command.SetComputeFloatParam(shader, SpeedId, Speed);
            command.SetComputeFloatParam(shader, PhaseId, Phase);
            command.SetComputeFloatParam(shader, LacunarityId, Mathf.Max(Lacunarity, 1f));
            command.SetComputeFloatParam(shader, GainId, Mathf.Clamp01(Gain));
            command.SetComputeFloatParam(shader, AmplitudeId, Mathf.Max(Amplitude, 0f));
            command.SetComputeVectorParam(shader, BasisId, Basis);
        }
    }

    /// <summary>
    /// Wind-like turbulence: noise along each path, pushed along a fixed direction
    /// projected perpendicular to the rest tangent. Each path gets its own phase.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class PathTurbulenceOperation : PathDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference = Load("PathTurbulence", "AddPathTurbulence");
        private static readonly int DirectionId = Shader.PropertyToID("_WindDirection");
        private static readonly int AmplitudeId = Shader.PropertyToID("_TurbulenceAmplitude");
        private static readonly int FrequencyId = Shader.PropertyToID("_TurbulenceFrequency");
        private static readonly int SpeedId = Shader.PropertyToID("_TurbulenceSpeed");
        private static readonly int PhaseId = Shader.PropertyToID("_TurbulencePhase");
        private static readonly int SeedId = Shader.PropertyToID("_TurbulenceSeed");
        private static readonly int OctavesId = Shader.PropertyToID("_TurbulenceOctaves");
        private static readonly int LacunarityId = Shader.PropertyToID("_TurbulenceLacunarity");
        private static readonly int GainId = Shader.PropertyToID("_TurbulenceGain");

        public Vector3 Direction = Vector3.right;
        public float Amplitude;
        public float Frequency = 2.5f;
        public float Speed;
        public float Phase;
        public int Seed;
        public int Octaves = 3;
        public float Lacunarity = 2f;
        public float Gain = 0.5f;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in PathDeformerContext context)
        {
            command.SetComputeVectorParam(shader, DirectionId,
                Direction.sqrMagnitude > 1e-8f ? Direction.normalized : Vector3.right);
            command.SetComputeFloatParam(shader, AmplitudeId, Mathf.Max(Amplitude, 0f));
            command.SetComputeFloatParam(shader, FrequencyId, Mathf.Max(Frequency, 0.0001f));
            command.SetComputeFloatParam(shader, SpeedId, Speed);
            command.SetComputeFloatParam(shader, PhaseId, Phase);
            command.SetComputeIntParam(shader, SeedId, Seed);
            command.SetComputeIntParam(shader, OctavesId, Mathf.Clamp(Octaves, 1, 6));
            command.SetComputeFloatParam(shader, LacunarityId, Mathf.Max(Lacunarity, 1f));
            command.SetComputeFloatParam(shader, GainId, Mathf.Clamp01(Gain));
        }
    }

    /// <summary>
    /// Pulls samples towards a point, perpendicular to the rest tangent. Strength is a
    /// displacement in local units, raised towards full strength as a sample gets closer
    /// to the target than its path start is; the pipeline bounds and attaches the result.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class PathAttractorOperation : PathDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference = Load("PathAttractor", "AddPathAttractor");
        private static readonly int TargetId = Shader.PropertyToID("_AttractorTarget");
        private static readonly int StrengthId = Shader.PropertyToID("_AttractorStrength");
        private static readonly int PowerId = Shader.PropertyToID("_AttractorPower");

        public Vector3 Target;
        public float Strength;
        public float Power = 1f;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in PathDeformerContext context)
        {
            command.SetComputeVectorParam(shader, TargetId, Target);
            command.SetComputeFloatParam(shader, StrengthId, Mathf.Clamp01(Strength));
            command.SetComputeFloatParam(shader, PowerId, Mathf.Max(Power, 0.01f));
        }
    }

    /// <summary>Base for vertex deformers over the path-skinned base pose.</summary>
    public abstract class VertexDeformerOperation : IVertexDeformer
    {
        /// <summary>Spatial falloff in geometry local space; disabled means uniform.</summary>
        public SpatialSourceParameters Source;

        public bool Enabled { get; set; } = true;

        protected abstract ComputeKernelReference Kernel { get; }

        public void Record(CommandBuffer command, in VertexDeformerContext context)
        {
            ComputeShader shader = Kernel.Shader;
            int kernel = Kernel.Kernel;
            context.BindInputs(command, shader, kernel);
            SpatialSourceBinding.Bind(command, shader, Source);
            SetParameters(command, shader, kernel, context);
            context.Dispatch(command, shader, kernel);
        }

        protected abstract void SetParameters(
            CommandBuffer command,
            ComputeShader shader,
            int kernel,
            in VertexDeformerContext context);
    }

    /// <summary>Offsets vertices along the path-skinned base normal with a travelling sine.</summary>
    [NoAutoStaticsCleanup]
    public sealed class VertexNormalOffsetOperation : VertexDeformerOperation
    {
        private static readonly ComputeKernelReference KernelReference =
            new("ProcGeo/Deformers/VertexNormalOffset", "AddVertexNormalOffset");
        private static readonly int AmplitudeId = Shader.PropertyToID("_VertexNormalAmplitude");
        private static readonly int FrequencyId = Shader.PropertyToID("_VertexWaveFrequency");
        private static readonly int SpeedId = Shader.PropertyToID("_VertexWaveSpeed");
        private static readonly int PhaseId = Shader.PropertyToID("_VertexWavePhase");

        public float Amplitude;
        public float Frequency;
        public float Speed;
        public float Phase = 0.5f * Mathf.PI;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override void SetParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in VertexDeformerContext context)
        {
            float amplitude = float.IsFinite(Amplitude) ? Mathf.Clamp(Amplitude, -2f, 2f) : 0f;
            command.SetComputeFloatParam(shader, AmplitudeId, amplitude);
            command.SetComputeFloatParam(shader, FrequencyId, Frequency);
            command.SetComputeFloatParam(shader, SpeedId, Speed);
            command.SetComputeFloatParam(shader, PhaseId, Phase);
        }
    }
}
