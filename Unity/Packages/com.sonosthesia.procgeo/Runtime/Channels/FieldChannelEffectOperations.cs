using System;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// An effect that reads what other effects wrote this frame. The channel pipeline
    /// records these after every other effect, so they see the frame's values whatever
    /// the order the effects were registered in.
    /// </summary>
    public interface IChannelReadingEffect : IChannelEffect
    {
    }

    /// <summary>
    /// A channel effect scaled by the shared attribute weight (<see cref="AttributeWeight"/>),
    /// model importer phase 2 (M9b). The weight is bound as given: a shape whose attribute is
    /// missing writes 0.
    /// </summary>
    public abstract class AttributeWeightedChannelOperation : ChannelEffectOperation
    {
        public readonly AttributeWeight Weight = new();

        /// <summary>The scalar the effect is multiplied by at <paramref name="value"/> of the weight's attribute.</summary>
        public float WeightAt(float value, float minimum, float maximum) => Weight.Evaluate(value, minimum, maximum);

        protected sealed override bool Prepare(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context)
        {
            Weight.Bind(command, shader, kernel, context.Geometry, AttributeDomain.Vertex);
            SetOwnParameters(command, shader, kernel, context);
            return true;
        }

        protected abstract void SetOwnParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context);

        protected static float Finite(float value, float limit) =>
            float.IsFinite(value) ? Mathf.Clamp(value, -limit, limit) : 0f;
    }

    /// <summary>
    /// Crests whose phase is a scalar attribute, the glow twin of
    /// <see cref="VertexAttributeWaveOperation"/>: with the same attribute, cycles and speed its
    /// crests sit where the wave deformer pushes furthest out. Writes
    /// <c>amplitude × weight × c^sharpness</c>, where
    /// <c>c = 0.5 + 0.5 sin(2π (cycles × a − speed × time))</c>; a large sharpness turns soft
    /// waves into thin rings.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class AttributeWaveChannelOperation : AttributeWeightedChannelOperation
    {
        private static readonly ComputeKernelReference KernelReference = new(ShaderPath, "WriteAttributeWave");
        private static readonly int PhaseValuesId = Shader.PropertyToID("_ChannelPhaseValues");
        private static readonly int PhaseMinimumId = Shader.PropertyToID("_ChannelPhaseMinimum");
        private static readonly int PhaseInverseRangeId = Shader.PropertyToID("_ChannelPhaseInverseRange");
        private static readonly int AmplitudeId = Shader.PropertyToID("_ChannelWaveAmplitude");
        private static readonly int CyclesId = Shader.PropertyToID("_ChannelWaveCycles");
        private static readonly int SpeedId = Shader.PropertyToID("_ChannelWaveSpeed");
        private static readonly int SharpnessId = Shader.PropertyToID("_ChannelWaveSharpness");

        private readonly AttributeWeight _phase = new() { Shape = AttributeWeightShape.Ramp };

        public float Amplitude = 1f;
        public float Cycles = 4f;
        /// <summary>Cycles per second; positive runs towards larger attribute values.</summary>
        public float Speed = 0.5f;
        /// <summary>1 for a soft wave; larger for thinner crests.</summary>
        public float Sharpness = 1f;
        public AttributeId PhaseAttribute;
        /// <summary>Attribute values mapped to 0 and 1. Equal values mean "use the declared range".</summary>
        public float PhaseMinimum;
        public float PhaseMaximum;

        protected override ComputeKernelReference Kernel => KernelReference;

        /// <summary>Why the wave writes 0 because of its phase attribute, or null.</summary>
        public string PhaseProblem(GeometryResource geometry)
        {
            if (geometry == null)
                return null;
            string name = PhaseAttribute.Value;
            if (string.IsNullOrEmpty(name))
                return "The wave needs a per-vertex scalar attribute for its phase; it writes 0.";
            if (!geometry.Attributes.TryGet(PhaseAttribute, out AttributeSet.Entry entry))
                return $"The geometry has no attribute '{name}'; the wave writes 0.";
            if (entry.Descriptor.Domain != AttributeDomain.Vertex || entry.Descriptor.Format != AttributeFormat.Float)
                return $"Attribute '{name}' is {entry.Descriptor.Domain} {entry.Descriptor.Format}; the wave's " +
                       "phase needs a per-vertex scalar. It writes 0.";
            return null;
        }

        /// <summary>The phase's resolved range on <paramref name="geometry"/>, for Inspectors and tests.</summary>
        public bool TryResolvePhaseRange(GeometryResource geometry, out float minimum, out float maximum)
        {
            SetPhase();
            minimum = 0f;
            maximum = 1f;
            if (!_phase.TryResolve(geometry, AttributeDomain.Vertex, out AttributeSet.Entry entry))
                return false;
            _phase.ResolvedRange(entry, out minimum, out maximum);
            return true;
        }

        /// <summary>The CPU twin of the kernel, before the weight and the channel value.</summary>
        public float Evaluate(float value, float minimum, float maximum, float time)
        {
            float a = Mathf.Clamp01((value - minimum) / Mathf.Max(maximum - minimum, 1e-6f));
            float crest = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (Cycles * a - Speed * time));
            return Finite(Amplitude, 1e4f) * Mathf.Pow(Mathf.Max(crest, 0f), Mathf.Max(1f, Finite(Sharpness, 256f)));
        }

        protected override void SetOwnParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context)
        {
            float amplitude = Finite(Amplitude, 1e4f);
            GraphicsBuffer values = null;
            float minimum = 0f, maximum = 1f;
            SetPhase();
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
            command.SetComputeFloatParam(shader, SharpnessId, Mathf.Max(1f, Finite(Sharpness, 256f)));
        }

        private void SetPhase()
        {
            _phase.Attribute = PhaseAttribute;
            _phase.Minimum = PhaseMinimum;
            _phase.Maximum = PhaseMaximum;
        }
    }

    /// <summary>
    /// Smooth noise of the rest position drifting with time, the shading twin of
    /// <see cref="VertexAttributeNoiseOperation"/> (the same field for the same frequency,
    /// speed and seed). Writes <c>amplitude × weight × max(0, n − threshold) / (1 − threshold)</c>
    /// with <c>n</c> the noise in 0 to 1: a shimmer at threshold 0, sparse glitter near 1.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class AttributeNoiseChannelOperation : AttributeWeightedChannelOperation
    {
        private static readonly ComputeKernelReference KernelReference = new(ShaderPath, "WriteAttributeNoise");
        private static readonly int RestPositionsId = Shader.PropertyToID("_ChannelNoiseRestPositions");
        private static readonly int AmplitudeId = Shader.PropertyToID("_ChannelNoiseAmplitude");
        private static readonly int FrequencyId = Shader.PropertyToID("_ChannelNoiseFrequency");
        private static readonly int SpeedId = Shader.PropertyToID("_ChannelNoiseSpeed");
        private static readonly int ThresholdId = Shader.PropertyToID("_ChannelNoiseThreshold");
        private static readonly int SeedId = Shader.PropertyToID("_ChannelNoiseSeed");

        public float Amplitude = 1f;
        /// <summary>Noise cells per unit of rest position.</summary>
        public float Frequency = 2f;
        /// <summary>How fast the noise changes, in cells per second.</summary>
        public float Speed = 0.5f;
        /// <summary>0 to just under 1: the share of the noise's range that stays dark.</summary>
        public float Threshold;
        public int Seed;

        protected override ComputeKernelReference Kernel => KernelReference;

        /// <summary>The CPU twin of the kernel at a rest position, before the weight and the channel value.</summary>
        public float Evaluate(Vector3 restPosition, float time)
        {
            float frequency = Mathf.Max(0f, Finite(Frequency, 1e4f));
            float noise = 0.5f + 0.5f * ValueNoise.Drifting(restPosition * frequency, Finite(Speed, 1e4f) * time, Seed);
            float threshold = ClampedThreshold;
            return Finite(Amplitude, 1e4f) * Mathf.Max(0f, noise - threshold) / (1f - threshold);
        }

        private float ClampedThreshold => Mathf.Clamp(Finite(Threshold, 1f), 0f, 0.999f);

        protected override void SetOwnParameters(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context)
        {
            command.SetComputeBufferParam(shader, kernel, RestPositionsId,
                context.Geometry.Attributes.Require(AttributeIds.RestPosition).Buffer);
            command.SetComputeFloatParam(shader, AmplitudeId, Finite(Amplitude, 1e4f));
            command.SetComputeFloatParam(shader, FrequencyId, Mathf.Max(0f, Finite(Frequency, 1e4f)));
            command.SetComputeFloatParam(shader, SpeedId, Finite(Speed, 1e4f));
            command.SetComputeFloatParam(shader, ThresholdId, ClampedThreshold);
            command.SetComputeIntParam(shader, SeedId, Seed);
        }
    }

    /// <summary>
    /// The only channel effect with memory. It keeps one value per vertex and component:
    /// each update, the larger of the kept value decayed by the time since the last update
    /// and <see cref="Gain"/> times what earlier effects wrote to <see cref="SourceChannel"/>
    /// this frame. Behind a moving front it leaves an afterglow. The time comes from the
    /// channel clock, so an update after skipped ones (a host out of view) decays by all the
    /// time missed. The clock never runs backwards: a scrubbed Timeline does not rewind the
    /// trail. Its memory starts empty with each new geometry (a host reset).
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class TrailChannelOperation : ChannelEffectOperation, IChannelReadingEffect, IDisposable
    {
        private static readonly ComputeKernelReference KernelReference = new(ShaderPath, "WriteTrail");
        private static readonly int StateId = Shader.PropertyToID("_TrailState");
        private static readonly int SourceOffsetId = Shader.PropertyToID("_TrailSourceOffset");
        private static readonly int SourceWidthId = Shader.PropertyToID("_TrailSourceWidth");
        private static readonly int RetainId = Shader.PropertyToID("_TrailRetain");
        private static readonly int GainId = Shader.PropertyToID("_TrailGain");

        /// <summary>A dynamic channel that earlier effects write this frame.</summary>
        public string SourceChannel = "Glow";
        /// <summary>The share of the kept value that remains after one second, 0 to 1.</summary>
        public float Decay = 0.2f;
        public float Gain = 1f;

        private GraphicsBuffer _state;
        private GeometryResource _stateGeometry;
        private int _stateVertices;
        private float _lastTime;

        protected override ComputeKernelReference Kernel => KernelReference;

        /// <summary>How much of the kept value remains after <paramref name="elapsed"/> seconds.</summary>
        public float Retain(float elapsed) =>
            Mathf.Pow(Mathf.Clamp01(float.IsFinite(Decay) ? Decay : 0f), Mathf.Max(0f, elapsed));

        /// <summary>Why the trail reads nothing on a geometry with <paramref name="layout"/>, or null.</summary>
        public string SourceProblem(ChannelLayout layout)
        {
            if (string.IsNullOrWhiteSpace(SourceChannel))
                return "The trail names no source channel; it keeps nothing.";
            if (layout == null || !layout.TryFind(SourceChannel, out ChannelDescriptor source))
                return $"The trail reads channel '{SourceChannel}', which the geometry does not declare.";
            if (source.Rate != ChannelRate.Dynamic)
                return $"The trail reads channel '{SourceChannel}', which is static.";
            return null;
        }

        /// <summary>Forgets what the trail kept; the next update starts from zero.</summary>
        public void Clear()
        {
            GpuBufferRegistry.Release(ref _state);
            _stateGeometry = null;
            _stateVertices = 0;
        }

        public void Dispose() => Clear();

        protected override bool Prepare(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context)
        {
            GeometryResource geometry = context.Geometry;
            ChannelLayout layout = geometry.Layout.Channels;
            if (SourceProblem(layout) != null)
                return false;
            layout.TryFind(SourceChannel, out ChannelDescriptor source);

            int vertices = geometry.Layout.VertexCount;
            float elapsed;
            if (_state == null || !ReferenceEquals(_stateGeometry, geometry) || _stateVertices != vertices)
            {
                // Setup only: a new geometry starts with an empty memory.
                Clear();
                _state = GpuBuffers.Upload(new Vector4[Mathf.Max(1, vertices)], "TrailChannelOperation.State", this);
                _stateGeometry = geometry;
                _stateVertices = vertices;
                elapsed = 0f;
            }
            else
                elapsed = Mathf.Max(0f, context.Time - _lastTime);
            _lastTime = context.Time;

            command.SetComputeBufferParam(shader, kernel, StateId, _state);
            command.SetComputeIntParam(shader, SourceOffsetId, layout.Offset(source));
            command.SetComputeIntParam(shader, SourceWidthId, source.Width);
            command.SetComputeFloatParam(shader, RetainId, Retain(elapsed));
            command.SetComputeFloatParam(shader, GainId, float.IsFinite(Gain) ? Mathf.Max(0f, Gain) : 0f);
            return true;
        }
    }

    /// <summary>
    /// The CPU twin of <c>PG_ValueNoise3</c> and <c>PG_DriftingNoise3</c> (Noise.hlsl), for tests
    /// and for anything that must agree with the noise deformer and channel effect.
    /// </summary>
    public static class ValueNoise
    {
        public static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)z * 0xcb1ab31fu ^
                         (uint)seed * 0x165667b1u;
                h = h * 747796405u + 2891336453u;
                h = ((h >> (int)((h >> 28) + 4u)) ^ h) * 277803737u;
                h = (h >> 22) ^ h;
                return h * (1f / 4294967296f);
            }
        }

        /// <summary>Smooth value noise in -1 to 1.</summary>
        public static float Sample(Vector3 p, int seed)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            Vector3 f = new(p.x - x, p.y - y, p.z - z);
            Vector3 w = new(Smooth(f.x), Smooth(f.y), Smooth(f.z));
            float x00 = Mathf.LerpUnclamped(Hash(x, y, z, seed), Hash(x + 1, y, z, seed), w.x);
            float x10 = Mathf.LerpUnclamped(Hash(x, y + 1, z, seed), Hash(x + 1, y + 1, z, seed), w.x);
            float x01 = Mathf.LerpUnclamped(Hash(x, y, z + 1, seed), Hash(x + 1, y, z + 1, seed), w.x);
            float x11 = Mathf.LerpUnclamped(Hash(x, y + 1, z + 1, seed), Hash(x + 1, y + 1, z + 1, seed), w.x);
            return 2f * Mathf.LerpUnclamped(Mathf.LerpUnclamped(x00, x10, w.y), Mathf.LerpUnclamped(x01, x11, w.y), w.z) - 1f;
        }

        /// <summary>The noise drifting through its cells by <paramref name="drift"/>, as the kernels drift it.</summary>
        public static float Drifting(Vector3 p, float drift, int seed) =>
            Sample(p + new Vector3(drift, 0.61803f * drift, 0.38197f * drift), seed);

        private static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
