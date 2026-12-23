using System;
using System.Runtime.InteropServices;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>One layer of the surface wave: how it travels, how it dies away (plan §5.2).</summary>
    [Serializable]
    public struct SurfaceWaveLayer
    {
        [Min(0f), Tooltip("Object units per second, at every resolution. A vertex where this would be unstable runs slower.")]
        public float speed;
        [Min(0f), Tooltip("Per second. Little: a ring that travels. Much: a bloom that spreads and fades.")]
        public float damping;
        [Min(0f), Tooltip("Pulls the layer back to zero, per second squared.")]
        public float restoring;
        [Min(0f), Tooltip("Damps the shortest wavelengths, which the mesh carries badly and which would trail a pulse as ripples (square units per second).")]
        public float smoothing;

        public SurfaceWaveLayer(float speed, float damping, float restoring, float smoothing)
        {
            this.speed = speed;
            this.damping = damping;
            this.restoring = restoring;
            this.smoothing = smoothing;
        }
    }

    /// <summary>What a surface wave does: both layers, the force on the solver, the sub-steps.</summary>
    [Serializable]
    public struct SurfaceWaveSettings
    {
        public const int MaximumSubSteps = 4;
        public const float MaximumSpeed = 50f;
        public const int MaximumFootprintRings = 8;

        [Tooltip("The layer that pushes the membrane: its value, times the force gain, is a force along the rest normal.")]
        public SurfaceWaveLayer deformation;
        [Tooltip("The layer that glows: three components, red, green and blue, read by a channel effect.")]
        public SurfaceWaveLayer glow;
        [Min(0f), Tooltip("Force on the solver per unit of the deformation layer. Zero leaves the solver exactly as it is without the wave.")]
        public float forceGain;
        [Range(1, MaximumSubSteps), Tooltip("Wave steps per solver step: more allow a faster wave on a finer mesh.")]
        public int subSteps;
        [Range(0, MaximumFootprintRings), Tooltip("Rings of the graph each strike spreads over before it enters the layers, its total kept (Phase 9 R2). 0: at the vertices of the triangle touched, as in Phase 8. Each ring is one more dispatch per sub-step.")]
        public int footprintRings;
        [Min(0f), Tooltip("Stiffness of a bending term on the solver: a force along the rest normal from the Laplacian of the displacement, so the surface is no rougher than the wave that pushes it (Phase 9 R4). 0: none, as in Phase 8. Capped per vertex where the solver's step would not hold it.")]
        public float bending;

        /// <summary>The defaults chosen in Phase 8 spike S2 (plan §9).</summary>
        public static SurfaceWaveSettings Default => new()
        {
            deformation = new SurfaceWaveLayer(1.2f, 1.2f, 0.5f, 0.002f),
            // Critically damped (restoring = damping² / 4): the glow fades at damping / 2 per
            // second, about 0.4 s here, with no slow tail. Restoring 2 left a mode decaying at
            // 0.44 per second, and the glow of a swarm built up over the whole surface (Phase 8 M9).
            glow = new SurfaceWaveLayer(0.6f, 5f, 6.25f, 0.002f),
            forceGain = 60f,
            subSteps = 1
        };

        /// <summary>
        /// Clamps every value to what the explicit scheme can run at a sub-step of
        /// <paramref name="subStepTime"/>, counting what changed. Speeds are not lowered here:
        /// the kernel lowers them per vertex.
        /// </summary>
        public static SurfaceWaveSettings Clamp(SurfaceWaveSettings value, float subStepTime, out int issues)
        {
            int count = 0;
            value.subSteps = ClampInt(value.subSteps, 1, MaximumSubSteps, ref count);
            value.footprintRings = ClampInt(value.footprintRings, 0, MaximumFootprintRings, ref count);
            value.forceGain = ClampFloat(value.forceGain, 0f, 10000f, ref count);
            value.bending = ClampFloat(value.bending, 0f, 100f, ref count);
            value.deformation = ClampLayer(value.deformation, subStepTime, ref count);
            value.glow = ClampLayer(value.glow, subStepTime, ref count);
            issues = count;
            return value;
        }

        private static SurfaceWaveLayer ClampLayer(SurfaceWaveLayer layer, float subStepTime, ref int count)
        {
            float dt = Mathf.Max(subStepTime, 1e-5f);
            layer.speed = ClampFloat(layer.speed, 0f, MaximumSpeed, ref count);
            // Explicit damping is stable while damping dt stays well under 1 (plan §5.2).
            layer.damping = ClampFloat(layer.damping, 0f, 0.6f / dt, ref count);
            layer.restoring = ClampFloat(layer.restoring, 0f, 0.5f / (dt * dt), ref count);
            layer.smoothing = ClampFloat(layer.smoothing, 0f, 10f, ref count);
            return layer;
        }

        private static float ClampFloat(float value, float minimum, float maximum, ref int count)
        {
            float clamped = float.IsNaN(value) || float.IsInfinity(value) ? minimum : Mathf.Clamp(value, minimum, maximum);
            if (clamped != value) count++;
            return clamped;
        }

        private static int ClampInt(int value, int minimum, int maximum, ref int count)
        {
            int clamped = Mathf.Clamp(value, minimum, maximum);
            if (clamped != value) count++;
            return clamped;
        }
    }

    /// <summary>
    /// Gives a <see cref="SurfaceWaveStage"/> its settings at the start of each frame that steps:
    /// the <c>SurfaceWave</c> component, whose parameters a control graph may set.
    /// </summary>
    public interface ISurfaceWaveSettingsSource
    {
        SurfaceWaveSettings CurrentSettings { get; }
    }

    /// <summary>The wave's counters, read on request (D15).</summary>
    public readonly struct SurfaceWaveStatus
    {
        public readonly uint InvalidValueCount;
        /// <summary>Vertex-steps at which the asked speed was lowered for stability.</summary>
        public readonly uint LoweredSpeedCount;
        public readonly uint StepCount;

        public SurfaceWaveStatus(uint invalid, uint lowered, uint steps)
        {
            InvalidValueCount = invalid;
            LoweredSpeedCount = lowered;
            StepCount = steps;
        }
    }

    /// <summary>
    /// The surface wave (Reactive Geometry Phase 8, plan §5.2): a <c>float4</c> state per vertex
    /// (x deformation, yzw glow) advanced over the neighbour graph by the cotangent Laplacian of
    /// the rest shape, inside the solver's fixed steps. Its deformation layer becomes a force on
    /// the solver (D3); its glow layer is read by <c>SurfaceWaveChannelEffect</c>. It reads the
    /// strike records of contact and of code (D14). One dispatch per sub-step.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class SurfaceWaveStage : ISimulationForceStage, IDisposable
    {
        /// <summary>Records reserved for strikes from code, after the contact records.</summary>
        public const int CodeStrikeSlots = 8;
        /// <summary>
        /// The most strike records contact may use: one per sphere (Phase 8 D12). 256 until
        /// Phase 9's sweep found every mesh size reach it within the 5 ms budget (Phase 9 D10);
        /// a capacity of 256 or less gives the same bits as before.
        /// </summary>
        public const int MaximumContactStrikes = 1024;
        public const int StrikeRecordStride = 48;
        private const int StatusCount = 6;

        /// <summary>The C# twin of <c>PG_StrikeRecord</c> in <c>SurfaceWave.hlsl</c>.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct StrikeRecord
        {
            public uint VertexA, VertexB, VertexC;
            public uint StartStep;
            public Vector3 Weights;
            public float Impulse;
            public Vector3 Glow;
            public float ContactTime;
        }

        private static readonly ComputeKernelReference WeightsKernel = new("ProcGeo/SurfaceWave", "WaveWeights");
        private static readonly ComputeKernelReference ResetKernel = new("ProcGeo/SurfaceWave", "WaveReset");
        private static readonly ComputeKernelReference StepKernel = new("ProcGeo/SurfaceWave", "WaveStep");
        private static readonly ComputeKernelReference StepInjectedKernel = new("ProcGeo/SurfaceWave", "WaveStepInjected");
        private static readonly ComputeKernelReference InjectKernel = new("ProcGeo/SurfaceWave", "WaveInject");
        private static readonly ComputeKernelReference SpreadKernel = new("ProcGeo/SurfaceWave", "WaveSpread");
        private static readonly ComputeKernelReference BendKernel = new("ProcGeo/SurfaceWave", "WaveBend");

        /// <summary>The rate of one ring of spread (R2): half of a vertex's share moves at most.</summary>
        public const float SpreadRate = 0.5f;

        [NoAutoStaticsCleanup]
        private static class Ids
        {
            public static readonly int RestPositions = Shader.PropertyToID("_RestPositions");
            public static readonly int RestNormals = Shader.PropertyToID("_RestNormals");
            public static readonly int DeformationWeights = Shader.PropertyToID("_DeformationWeights");
            public static readonly int NeighbourOffsets = Shader.PropertyToID("_NeighbourOffsets");
            public static readonly int Neighbours = Shader.PropertyToID("_Neighbours");
            public static readonly int NeighbourEdge = Shader.PropertyToID("_NeighbourEdge");
            public static readonly int EdgeTypes = Shader.PropertyToID("_EdgeTypes");
            public static readonly int RestLengths = Shader.PropertyToID("_RestLengths");
            public static readonly int Indices = Shader.PropertyToID("_Indices");
            public static readonly int VertexFaceOffsets = Shader.PropertyToID("_VertexFaceOffsets");
            public static readonly int VertexFaces = Shader.PropertyToID("_VertexFaces");
            public static readonly int SlotWeights = Shader.PropertyToID("_SlotWeights");
            public static readonly int SlotWeightsRead = Shader.PropertyToID("_SlotWeightsRead");
            public static readonly int VertexWave = Shader.PropertyToID("_VertexWave");
            public static readonly int VertexWaveRead = Shader.PropertyToID("_VertexWaveRead");
            public static readonly int WaveRead = Shader.PropertyToID("_WaveRead");
            public static readonly int RateRead = Shader.PropertyToID("_RateRead");
            public static readonly int WaveWrite = Shader.PropertyToID("_WaveWrite");
            public static readonly int RateWrite = Shader.PropertyToID("_RateWrite");
            public static readonly int WaveA = Shader.PropertyToID("_WaveA");
            public static readonly int WaveB = Shader.PropertyToID("_WaveB");
            public static readonly int RateA = Shader.PropertyToID("_RateA");
            public static readonly int RateB = Shader.PropertyToID("_RateB");
            public static readonly int WaveForce = Shader.PropertyToID("_WaveForce");
            public static readonly int Strikes = Shader.PropertyToID("_Strikes");
            public static readonly int WaveStatus = Shader.PropertyToID("_WaveStatus");
            public static readonly int VertexCount = Shader.PropertyToID("_VertexCount");
            public static readonly int DeltaTime = Shader.PropertyToID("_DeltaTime");
            public static readonly int FixedDeltaTime = Shader.PropertyToID("_FixedDeltaTime");
            public static readonly int Step = Shader.PropertyToID("_Step");
            public static readonly int SubStep = Shader.PropertyToID("_SubStep");
            public static readonly int LastSubStep = Shader.PropertyToID("_LastSubStep");
            public static readonly int Speed = Shader.PropertyToID("_Speed");
            public static readonly int Damping = Shader.PropertyToID("_Damping");
            public static readonly int Return = Shader.PropertyToID("_Return");
            public static readonly int Smoothing = Shader.PropertyToID("_Smoothing");
            public static readonly int ForceGain = Shader.PropertyToID("_ForceGain");
            public static readonly int UseDeformationWeights = Shader.PropertyToID("_UseDeformationWeights");
            public static readonly int ContactStrikeCount = Shader.PropertyToID("_ContactStrikeCount");
            public static readonly int CodeStrikeStart = Shader.PropertyToID("_CodeStrikeStart");
            public static readonly int CodeStrikeCount = Shader.PropertyToID("_CodeStrikeCount");
            public static readonly int InjectRead = Shader.PropertyToID("_InjectRead");
            public static readonly int InjectWrite = Shader.PropertyToID("_InjectWrite");
            public static readonly int SpreadRate = Shader.PropertyToID("_SpreadRate");
            public static readonly int Positions = Shader.PropertyToID("_Positions");
            public static readonly int Bending = Shader.PropertyToID("_Bending");
        }

        private readonly GeometryResource _resource;
        private readonly GeometryCommandScheduler _scheduler;
        private readonly StrikeRecord[] _codeStrike = new StrikeRecord[1];
        private readonly StrikeRecord[] _clearStrikes = new StrikeRecord[MaximumContactStrikes + CodeStrikeSlots];
        private readonly uint[] _clearStatus = new uint[StatusCount];
        private GraphicsBuffer[] _values = new GraphicsBuffer[2];
        private GraphicsBuffer[] _rates = new GraphicsBuffer[2];
        private GraphicsBuffer _slotWeights;
        private GraphicsBuffer _vertexWave;
        private GraphicsBuffer _force;
        private GraphicsBuffer _strikes;
        private GraphicsBuffer _status;
        // The strikes of a sub-step gathered and spread (R2); made at the first step that spreads.
        private GraphicsBuffer[] _inject = new GraphicsBuffer[2];
        private readonly GraphicsBuffer _deformationWeights;
        private int _read;
        private int _nextCodeStrike;
        private bool _disposed;

        /// <summary>
        /// Allocates the wave of <paramref name="resource"/> and computes its weights from the rest
        /// shape: one readback, of the largest weight sum, for <see cref="StableSpeed"/>.
        /// </summary>
        public SurfaceWaveStage(GeometryResource resource, SurfaceWaveSettings settings)
        {
            _resource = resource ?? throw new ArgumentNullException(nameof(resource));
            GeometryLayout layout = resource.Layout;
            if (layout.Topology != PrimitiveTopology.Triangles)
                throw new ArgumentException("The surface wave needs a triangle mesh.", nameof(resource));
            Settings = settings;
            int vertices = layout.VertexCount;
            string name = layout.Name;
            for (int i = 0; i < 2; i++)
            {
                _values[i] = GpuBuffers.Structured<Vector4>(vertices, $"{name}.WaveValue{i}", this);
                _rates[i] = GpuBuffers.Structured<Vector4>(vertices, $"{name}.WaveRate{i}", this);
            }
            _slotWeights = GpuBuffers.Structured<float>(Math.Max(1, layout.EdgeCapacity * 2), $"{name}.WaveSlotWeights", this);
            _vertexWave = GpuBuffers.Structured<Vector4>(vertices, $"{name}.WaveVertex", this);
            _force = GpuBuffers.Structured<Vector3>(vertices, $"{name}.WaveForce", this);
            _strikes = GpuBuffers.Structured<StrikeRecord>(MaximumContactStrikes + CodeStrikeSlots, $"{name}.WaveStrikes", this);
            _status = GpuBuffers.Structured<uint>(StatusCount, $"{name}.WaveStatus", this);
            _status.SetData(_clearStatus);
            _strikes.SetData(_clearStrikes);
            _deformationWeights = resource.Attributes.TryGet(AttributeIds.DeformationWeight, out AttributeSet.Entry weights) &&
                weights.Descriptor.Domain == AttributeDomain.Vertex
                ? weights.Buffer
                : null;
            _scheduler = new GeometryCommandScheduler($"{name} Surface Wave");

            CommandBuffer command = _scheduler.BeginRecording();
            RecordWeights(command);
            RecordReset(command);
            _scheduler.ExecuteOnce();
            uint[] status = new uint[StatusCount];
            _status.GetData(status);
            LargestWeightSum = BitConverter.Int32BitsToSingle((int)status[2]);
            ClampedWeightCount = status[3];
            DegenerateFaceCount = status[4];
        }

        public int Order => 10;
        public SurfaceWaveSettings Settings { get; set; }
        /// <summary>When set, read into <see cref="Settings"/> at the start of each frame that steps.</summary>
        public ISurfaceWaveSettingsSource SettingsSource { get; set; }
        public int VertexCount => _resource.Layout.VertexCount;

        /// <summary>The largest S_i of the rest shape (read once at generation).</summary>
        public float LargestWeightSum { get; }
        /// <summary>Slot weights the setup clamped to zero (obtuse triangles), counted per vertex slot.</summary>
        public uint ClampedWeightCount { get; }
        public uint DegenerateFaceCount { get; }

        /// <summary>
        /// The fastest speed that no vertex lowers at a solver step of <paramref name="fixedDeltaTime"/>
        /// with <paramref name="subSteps"/> sub-steps: faster is run slower where it would be unstable.
        /// </summary>
        public float StableSpeed(float fixedDeltaTime, int subSteps)
        {
            float subStep = fixedDeltaTime / Mathf.Clamp(subSteps, 1, SurfaceWaveSettings.MaximumSubSteps);
            return LargestWeightSum > 0f ? 1f / (subStep * Mathf.Sqrt(2f * LargestWeightSum)) : float.PositiveInfinity;
        }

        /// <summary>How many contact records the kernel walks (the contact stage's capacity, or 0).</summary>
        public int ContactStrikeCount { get; set; }

        /// <summary>The value u, (deformation, red, green, blue) per vertex, as of the last sub-step.</summary>
        public GraphicsBuffer Values => _values[_read];
        public GraphicsBuffer Rates => _rates[_read];
        public GraphicsBuffer Force => _force;
        public GraphicsBuffer Strikes => _strikes;
        public GraphicsBuffer SlotWeights => _slotWeights;
        public GraphicsBuffer VertexWave => _vertexWave;

        /// <summary>
        /// None with zero force gain and no bending: the solver then runs exactly as without the
        /// wave (§5.8).
        /// </summary>
        public GraphicsBuffer StageForce => Settings.forceGain > 0f || Settings.bending > 0f ? _force : null;

        /// <summary>Dispatches recorded since construction (one per sub-step, one per reset, one for the weights).</summary>
        public long DispatchCount { get; private set; }

        /// <summary>
        /// A strike from code (D14): <paramref name="impulse"/> enters the deformation layer's rate
        /// at <paramref name="vertex"/>, along the rest normal (negative pushes inward), and
        /// <paramref name="glow"/> its glow layer, over <paramref name="contactTime"/> seconds from the
        /// step <paramref name="startStep"/> (the simulation's <c>StepSequence</c>: the next step). One
        /// of a few reserved records, round robin: a ninth strike replaces the oldest. Uploads one
        /// record now; allocates nothing.
        /// </summary>
        public void Strike(int vertex, float impulse, Color glow, float contactTime, uint startStep)
        {
            ThrowIfDisposed();
            if ((uint)vertex >= (uint)VertexCount)
                throw new ArgumentOutOfRangeException(nameof(vertex));
            if (!float.IsFinite(impulse) || !float.IsFinite(contactTime))
                return;
            uint v = (uint)vertex;
            _codeStrike[0] = new StrikeRecord
            {
                VertexA = v, VertexB = v, VertexC = v,
                StartStep = startStep,
                Weights = new Vector3(1f, 0f, 0f),
                Impulse = impulse,
                Glow = new Vector3(glow.r, glow.g, glow.b),
                ContactTime = Mathf.Max(contactTime, 1e-4f)
            };
            int slot = MaximumContactStrikes + _nextCodeStrike;
            _nextCodeStrike = (_nextCodeStrike + 1) % CodeStrikeSlots;
            _strikes.SetData(_codeStrike, 0, slot, 1);
        }

        public void BeginFrame(CommandBuffer command, in SimulationFrameContext context)
        {
            if (SettingsSource != null)
                Settings = SettingsSource.CurrentSettings;
        }

        public void RecordStep(CommandBuffer command, in SimulationStageContext context)
        {
            ThrowIfDisposed();
            SurfaceWaveSettings settings = Settings;
            int subSteps = Mathf.Clamp(settings.subSteps, 1, SurfaceWaveSettings.MaximumSubSteps);
            float subStep = context.FixedDeltaTime / subSteps;
            settings = SurfaceWaveSettings.Clamp(settings, subStep, out _);

            int rings = settings.footprintRings;
            if (rings > 0)
                EnsureInjectBuffers();
            ComputeKernelReference step = rings > 0 ? StepInjectedKernel : StepKernel;
            ComputeShader shader = step.Shader;
            int kernel = step.Kernel;
            command.SetComputeIntParam(shader, Ids.VertexCount, VertexCount);
            command.SetComputeFloatParam(shader, Ids.DeltaTime, subStep);
            command.SetComputeFloatParam(shader, Ids.FixedDeltaTime, context.FixedDeltaTime);
            command.SetComputeIntParam(shader, Ids.Step, (int)context.Step);
            command.SetComputeVectorParam(shader, Ids.Speed, new Vector4(settings.deformation.speed, settings.glow.speed));
            command.SetComputeVectorParam(shader, Ids.Damping, new Vector4(settings.deformation.damping, settings.glow.damping));
            command.SetComputeVectorParam(shader, Ids.Return, new Vector4(settings.deformation.restoring, settings.glow.restoring));
            command.SetComputeVectorParam(shader, Ids.Smoothing, new Vector4(settings.deformation.smoothing, settings.glow.smoothing));
            command.SetComputeFloatParam(shader, Ids.ForceGain, settings.forceGain);
            command.SetComputeIntParam(shader, Ids.ContactStrikeCount, Mathf.Clamp(ContactStrikeCount, 0, MaximumContactStrikes));
            command.SetComputeIntParam(shader, Ids.CodeStrikeStart, MaximumContactStrikes);
            command.SetComputeIntParam(shader, Ids.CodeStrikeCount, CodeStrikeSlots);
            command.SetComputeIntParam(shader, Ids.UseDeformationWeights, _deformationWeights != null ? 1 : 0);
            command.SetComputeBufferParam(shader, kernel, Ids.DeformationWeights, _deformationWeights ?? _resource.Neutral);
            command.SetComputeBufferParam(shader, kernel, Ids.RestNormals, Attribute(AttributeIds.RestNormal));
            command.SetComputeBufferParam(shader, kernel, Ids.NeighbourOffsets, _resource.Topology.NeighbourOffsets);
            command.SetComputeBufferParam(shader, kernel, Ids.Neighbours, _resource.Topology.Neighbours);
            command.SetComputeBufferParam(shader, kernel, Ids.SlotWeightsRead, _slotWeights);
            command.SetComputeBufferParam(shader, kernel, Ids.VertexWaveRead, _vertexWave);
            command.SetComputeBufferParam(shader, kernel, Ids.WaveForce, _force);
            command.SetComputeBufferParam(shader, kernel, Ids.Strikes, _strikes);
            command.SetComputeBufferParam(shader, kernel, Ids.WaveStatus, _status);
            int groups = GeometryCompute.Groups(VertexCount);
            command.BeginSample("ProcGeo.SurfaceWave");
            for (int sub = 0; sub < subSteps; sub++)
            {
                int write = 1 - _read;
                command.SetComputeIntParam(shader, Ids.SubStep, sub);
                command.SetComputeIntParam(shader, Ids.LastSubStep, sub == subSteps - 1 ? 1 : 0);
                if (rings > 0)
                    command.SetComputeBufferParam(shader, kernel, Ids.InjectRead, RecordFootprint(command, shader, rings, groups));
                command.SetComputeBufferParam(shader, kernel, Ids.WaveRead, _values[_read]);
                command.SetComputeBufferParam(shader, kernel, Ids.RateRead, _rates[_read]);
                command.SetComputeBufferParam(shader, kernel, Ids.WaveWrite, _values[write]);
                command.SetComputeBufferParam(shader, kernel, Ids.RateWrite, _rates[write]);
                command.DispatchCompute(shader, kernel, groups, 1, 1);
                DispatchCount++;
                _read = write;
            }
            if (settings.bending > 0f)
                RecordBend(command, context, settings.bending, groups);
            command.EndSample("ProcGeo.SurfaceWave");
        }

        private void RecordBend(CommandBuffer command, in SimulationStageContext context, float bending, int groups)
        {
            ComputeShader shader = BendKernel.Shader;
            int kernel = BendKernel.Kernel;
            command.SetComputeFloatParam(shader, Ids.Bending, bending);
            command.SetComputeBufferParam(shader, kernel, Ids.Positions, context.Positions);
            command.SetComputeBufferParam(shader, kernel, Ids.RestPositions, Attribute(AttributeIds.RestPosition));
            command.SetComputeBufferParam(shader, kernel, Ids.RestNormals, Attribute(AttributeIds.RestNormal));
            command.SetComputeBufferParam(shader, kernel, Ids.NeighbourOffsets, _resource.Topology.NeighbourOffsets);
            command.SetComputeBufferParam(shader, kernel, Ids.Neighbours, _resource.Topology.Neighbours);
            command.SetComputeBufferParam(shader, kernel, Ids.SlotWeightsRead, _slotWeights);
            command.SetComputeBufferParam(shader, kernel, Ids.VertexWaveRead, _vertexWave);
            command.SetComputeBufferParam(shader, kernel, Ids.DeformationWeights, _deformationWeights ?? _resource.Neutral);
            command.SetComputeBufferParam(shader, kernel, Ids.WaveForce, _force);
            command.DispatchCompute(shader, kernel, groups, 1, 1);
            DispatchCount++;
        }

        private void EnsureInjectBuffers()
        {
            if (_inject[0] != null) return;
            string name = _resource.Layout.Name;
            for (int i = 0; i < 2; i++)
                _inject[i] = GpuBuffers.Structured<Vector4>(VertexCount, $"{name}.WaveInject{i}", this);
        }

        /// <summary>
        /// Records the gather of this sub-step's strikes and <paramref name="rings"/> passes of
        /// spread; returns the buffer that holds the result. Two dispatches and more per sub-step.
        /// </summary>
        private GraphicsBuffer RecordFootprint(CommandBuffer command, ComputeShader shader, int rings, int groups)
        {
            int inject = InjectKernel.Kernel;
            command.SetComputeBufferParam(shader, inject, Ids.VertexWaveRead, _vertexWave);
            command.SetComputeBufferParam(shader, inject, Ids.Strikes, _strikes);
            command.SetComputeBufferParam(shader, inject, Ids.InjectWrite, _inject[0]);
            command.DispatchCompute(shader, inject, groups, 1, 1);
            DispatchCount++;
            int spread = SpreadKernel.Kernel;
            command.SetComputeFloatParam(shader, Ids.SpreadRate, SpreadRate);
            command.SetComputeBufferParam(shader, spread, Ids.NeighbourOffsets, _resource.Topology.NeighbourOffsets);
            command.SetComputeBufferParam(shader, spread, Ids.Neighbours, _resource.Topology.Neighbours);
            command.SetComputeBufferParam(shader, spread, Ids.SlotWeightsRead, _slotWeights);
            command.SetComputeBufferParam(shader, spread, Ids.VertexWaveRead, _vertexWave);
            int from = 0;
            for (int ring = 0; ring < rings; ring++)
            {
                command.SetComputeBufferParam(shader, spread, Ids.InjectRead, _inject[from]);
                command.SetComputeBufferParam(shader, spread, Ids.InjectWrite, _inject[1 - from]);
                command.DispatchCompute(shader, spread, groups, 1, 1);
                DispatchCount++;
                from = 1 - from;
            }
            return _inject[from];
        }

        public void RecordPublish(CommandBuffer command, in SimulationStageContext context)
        {
        }

        public void RecordReset(CommandBuffer command, in SimulationStageContext context)
        {
            ThrowIfDisposed();
            RecordReset(command);
        }

        private void RecordReset(CommandBuffer command)
        {
            ComputeShader shader = ResetKernel.Shader;
            int kernel = ResetKernel.Kernel;
            command.SetComputeIntParam(shader, Ids.VertexCount, VertexCount);
            command.SetComputeBufferParam(shader, kernel, Ids.WaveA, _values[0]);
            command.SetComputeBufferParam(shader, kernel, Ids.WaveB, _values[1]);
            command.SetComputeBufferParam(shader, kernel, Ids.RateA, _rates[0]);
            command.SetComputeBufferParam(shader, kernel, Ids.RateB, _rates[1]);
            command.SetComputeBufferParam(shader, kernel, Ids.WaveForce, _force);
            command.SetComputeBufferParam(shader, kernel, Ids.WaveStatus, _status);
            command.DispatchCompute(shader, kernel, Math.Max(1, GeometryCompute.Groups(VertexCount)), 1, 1);
            DispatchCount++;
            command.SetBufferData(_strikes, _clearStrikes);
            _read = 0;
            _nextCodeStrike = 0;
        }

        private void RecordWeights(CommandBuffer command)
        {
            ComputeShader shader = WeightsKernel.Shader;
            int kernel = WeightsKernel.Kernel;
            command.SetComputeIntParam(shader, Ids.VertexCount, VertexCount);
            command.SetComputeBufferParam(shader, kernel, Ids.RestPositions, Attribute(AttributeIds.RestPosition));
            command.SetComputeBufferParam(shader, kernel, Ids.NeighbourOffsets, _resource.Topology.NeighbourOffsets);
            command.SetComputeBufferParam(shader, kernel, Ids.Neighbours, _resource.Topology.Neighbours);
            command.SetComputeBufferParam(shader, kernel, Ids.NeighbourEdge, _resource.Topology.NeighbourEdge);
            command.SetComputeBufferParam(shader, kernel, Ids.EdgeTypes, _resource.Topology.EdgeTypes);
            command.SetComputeBufferParam(shader, kernel, Ids.RestLengths, _resource.Topology.EdgeRestLength);
            command.SetComputeBufferParam(shader, kernel, Ids.Indices, _resource.Indices);
            command.SetComputeBufferParam(shader, kernel, Ids.VertexFaceOffsets, _resource.Topology.VertexFaceOffsets);
            command.SetComputeBufferParam(shader, kernel, Ids.VertexFaces, _resource.Topology.VertexFaces);
            command.SetComputeBufferParam(shader, kernel, Ids.SlotWeights, _slotWeights);
            command.SetComputeBufferParam(shader, kernel, Ids.VertexWave, _vertexWave);
            command.SetComputeBufferParam(shader, kernel, Ids.WaveStatus, _status);
            command.DispatchCompute(shader, kernel, Math.Max(1, GeometryCompute.Groups(VertexCount)), 1, 1);
            DispatchCount++;
        }

        /// <summary>The counters (D15): one readback, for tests and Inspectors, never per frame.</summary>
        public SurfaceWaveStatus ReadStatus()
        {
            ThrowIfDisposed();
            uint[] raw = new uint[StatusCount];
            _status.GetData(raw);
            return new SurfaceWaveStatus(raw[0], raw[1], raw[5]);
        }

        private GraphicsBuffer Attribute(AttributeId id) => _resource.Attributes.Require(id).Buffer;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scheduler.Dispose();
            for (int i = 0; i < 2; i++)
            {
                GpuBufferRegistry.Release(ref _values[i]);
                GpuBufferRegistry.Release(ref _rates[i]);
                GpuBufferRegistry.Release(ref _inject[i]);
            }
            GpuBufferRegistry.Release(ref _slotWeights);
            GpuBufferRegistry.Release(ref _vertexWave);
            GpuBufferRegistry.Release(ref _force);
            GpuBufferRegistry.Release(ref _strikes);
            GpuBufferRegistry.Release(ref _status);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SurfaceWaveStage));
        }
    }
}
