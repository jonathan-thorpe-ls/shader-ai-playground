using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    public sealed class NeighbourSimulation : IDisposable, ISimulationStep
    {
        private readonly GeometryResource _resource;
        private readonly ComputeShader _shader;
        private readonly GeometryCommandScheduler _scheduler;
        private readonly int _initializeKernel;
        private readonly int _impulseKernel;
        private readonly int _integrateKernel;
        private readonly int _publishKernel;
        private readonly List<ISimulationStage> _stages = new();
        private bool _disposed;

        public NeighbourSimulation(
            GeometryResource resource,
            ComputeShader shader = null)
        {
            _resource = resource ?? throw new ArgumentNullException(nameof(resource));
            _shader = GeometryCompute.Load(shader, "ProcGeo/NeighbourSimulation");
            _scheduler = new GeometryCommandScheduler($"{resource.Layout.Name} Simulation");
            _initializeKernel = _shader.FindKernel("InitializeState");
            _impulseKernel = _shader.FindKernel("ApplyImpulse");
            _integrateKernel = _shader.FindKernel("NeighbourIntegrate");
            _publishKernel = _shader.FindKernel("PublishDynamicMesh");
            Reset();
        }

        public int ReadIndex { get; private set; }
        public uint StepSequence { get; private set; }

        /// <summary>Simulation time: the fixed steps recorded since the last reset, in seconds.</summary>
        public float Time { get; private set; }

        /// <summary>The stages that run inside each fixed step (Phase 8), in the order they run.</summary>
        public IReadOnlyList<ISimulationStage> Stages => _stages;

        /// <summary>
        /// Adds a stage: it runs after every fixed step from now on, ordered by
        /// <see cref="ISimulationStage.Order"/> and then by when it was added. The caller records
        /// the stage's start itself (the simulation is not reset).
        /// </summary>
        public void AddStage(ISimulationStage stage)
        {
            ThrowIfDisposed();
            if (stage == null) throw new ArgumentNullException(nameof(stage));
            if (_stages.Contains(stage)) return;
            int index = _stages.Count;
            while (index > 0 && _stages[index - 1].Order > stage.Order)
                index--;
            _stages.Insert(index, stage);
        }

        public void RemoveStage(ISimulationStage stage)
        {
            if (stage != null)
                _stages.Remove(stage);
        }

        /// <summary>
        /// Compute dispatches recorded since construction: one per fixed step, one per publish,
        /// one per impulse and reset (Phase 7 M4, a structural budget).
        /// </summary>
        public long DispatchCount { get; private set; }

        public void ApplyImpulse(int vertex, Vector3 direction, float magnitude)
        {
            ThrowIfDisposed();
            if ((uint)vertex >= (uint)_resource.Layout.VertexCount)
                throw new ArgumentOutOfRangeException(nameof(vertex));
            if (!IsFinite(direction) || float.IsNaN(magnitude) ||
                float.IsInfinity(magnitude) || magnitude < 0f)
                throw new ArgumentException("Impulse direction and magnitude must be finite.");

            Vector3 normalized = direction.sqrMagnitude > 1e-12f
                ? direction.normalized
                : throw new ArgumentException("Impulse direction cannot be zero.", nameof(direction));
            int read = ReadIndex;
            _scheduler.Record(command =>
            {
                command.SetComputeIntParam(_shader, NeighbourSimulationIds.VertexCount, _resource.Layout.VertexCount);
                command.SetComputeIntParam(_shader, NeighbourSimulationIds.ImpulseVertex, vertex);
                command.SetComputeVectorParam(_shader, NeighbourSimulationIds.ImpulseDirection, normalized);
                command.SetComputeFloatParam(_shader, NeighbourSimulationIds.ImpulseMagnitude, magnitude);
                command.SetComputeBufferParam(
                    _shader, _impulseKernel, NeighbourSimulationIds.CurrentVelocities,
                    _resource.Live.Simulation.Velocity(read));
                command.DispatchCompute(_shader, _impulseKernel, 1, 1, 1);
                DispatchCount++;
            });
            _scheduler.ExecuteOnce();
        }

        public void Reset()
        {
            ThrowIfDisposed();
            _scheduler.Cancel();
            _scheduler.Record(command =>
            {
                BindCommon(_initializeKernel, command);
                command.SetComputeBufferParam(
                    _shader, _initializeKernel, NeighbourSimulationIds.PositionsA,
                    _resource.Live.Simulation.Position(0));
                command.SetComputeBufferParam(
                    _shader, _initializeKernel, NeighbourSimulationIds.PositionsB,
                    _resource.Live.Simulation.Position(1));
                command.SetComputeBufferParam(
                    _shader, _initializeKernel, NeighbourSimulationIds.VelocitiesA,
                    _resource.Live.Simulation.Velocity(0));
                command.SetComputeBufferParam(
                    _shader, _initializeKernel, NeighbourSimulationIds.VelocitiesB,
                    _resource.Live.Simulation.Velocity(1));
                command.SetComputeBufferParam(
                    _shader, _initializeKernel, NeighbourSimulationIds.PreviousPositions,
                    _resource.Live.PreviousPositions);
                command.SetComputeBufferParam(
                    _shader, _initializeKernel, NeighbourSimulationIds.ExternalForces,
                    _resource.Live.Simulation.ExternalForces);
                command.SetComputeBufferParam(
                    _shader, _initializeKernel, NeighbourSimulationIds.SimulationStatus,
                    _resource.Live.Simulation.Status);
                command.DispatchCompute(
                    _shader, _initializeKernel, ThreadGroups(_resource.Layout.VertexCount), 1, 1);
                DispatchCount++;
                BindPublish(command);
                DispatchPublish(command);
            });
            ReadIndex = 0;
            StepSequence = 0;
            Time = 0f;
            if (_stages.Count != 0)
            {
                CommandBuffer command = _scheduler.BeginRecording();
                SimulationStageContext context = new(_resource, ReadIndex, 0f, 0, 0f, 0, 0);
                for (int i = 0; i < _stages.Count; i++)
                    _stages[i].RecordReset(command, context);
                for (int i = 0; i < _stages.Count; i++)
                    _stages[i].RecordPublish(command, context);
            }
            _scheduler.ExecuteOnce();
        }

        public int Step(float fixedDeltaTime, SimulationParameters parameters)
        {
            ThrowIfDisposed();
            SimulationParameters validated = SimulationParameters.Validate(
                parameters, out var issues);
            if (issues.Count != 0)
                throw new ArgumentException(string.Join(" ", issues), nameof(parameters));
            if (!Mathf.Approximately(fixedDeltaTime, validated.fixedDeltaTime))
                throw new ArgumentOutOfRangeException(
                    nameof(fixedDeltaTime),
                    "The timestep must match the validated simulation parameters.");
            BeginStageFrame(1, validated.fixedDeltaTime);
            RecordStep(validated, 0, 1);
            _scheduler.ExecuteOnce();
            return ReadIndex;
        }

        public void Publish()
        {
            ThrowIfDisposed();
            _scheduler.Record(command =>
            {
                BindPublish(command);
                DispatchPublish(command);
            });
            _scheduler.ExecuteOnce();
        }

        /// <summary>
        /// Records <paramref name="count"/> fixed steps, then the publish, and executes them.
        /// Called every frame by the host: allocates nothing (Phase 7 M4).
        /// </summary>
        public int RecordFixedSteps(
            int count,
            SimulationParameters parameters,
            bool publish = true)
        {
            ThrowIfDisposed();
            SimulationParameters validated = SimulationParameters.Clamp(parameters, out int issueCount);
            if (issueCount != 0)
            {
                SimulationParameters.Validate(parameters, out var issues);
                throw new ArgumentException(string.Join(" ", issues), nameof(parameters));
            }
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (count > 0)
                BeginStageFrame(count, validated.fixedDeltaTime);
            for (int index = 0; index < count; index++)
                RecordStep(validated, index, count);
            if (publish)
            {
                CommandBuffer command = _scheduler.BeginRecording();
                BindPublish(command);
                DispatchPublish(command);
                if (count > 0 && _stages.Count != 0)
                {
                    SimulationStageContext context = new(
                        _resource, ReadIndex, validated.fixedDeltaTime,
                        StepSequence - 1, Time, count - 1, count);
                    for (int i = 0; i < _stages.Count; i++)
                        _stages[i].RecordPublish(command, context);
                }
            }
            _scheduler.ExecuteOnce();
            return ReadIndex;
        }

        private void BeginStageFrame(int steps, float fixedDeltaTime)
        {
            if (_stages.Count == 0) return;
            CommandBuffer command = _scheduler.BeginRecording();
            SimulationFrameContext context = new(_resource, steps, fixedDeltaTime, StepSequence, Time);
            for (int i = 0; i < _stages.Count; i++)
                _stages[i].BeginFrame(command, context);
        }

        // The force a stage adds to this step (the wave of the step before, D3), or none.
        private GraphicsBuffer StageForce()
        {
            for (int i = 0; i < _stages.Count; i++)
            {
                if (_stages[i] is ISimulationForceStage forceStage && forceStage.StageForce is { } force)
                    return force;
            }
            return null;
        }

        private void RecordStep(SimulationParameters parameters, int stepInFrame, int stepsInFrame)
        {
            int read = ReadIndex;
            int write = 1 - read;
            CommandBuffer command = _scheduler.BeginRecording();
            command.SetComputeIntParam(_shader, NeighbourSimulationIds.VertexCount, _resource.Layout.VertexCount);
            command.SetComputeFloatParam(_shader, NeighbourSimulationIds.DeltaTime, parameters.fixedDeltaTime);
            command.SetComputeFloatParam(_shader, NeighbourSimulationIds.Epsilon, 1e-7f);
            command.SetComputeFloatParam(_shader, NeighbourSimulationIds.Stiffness, parameters.stiffness);
            command.SetComputeFloatParam(
                _shader, NeighbourSimulationIds.RestoringStiffness, parameters.restoringStiffness);
            command.SetComputeFloatParam(_shader, NeighbourSimulationIds.Damping, parameters.damping);
            command.SetComputeFloatParam(_shader, NeighbourSimulationIds.MaximumVelocity, parameters.maximumVelocity);
            command.SetComputeFloatParam(
                _shader, NeighbourSimulationIds.MaximumDisplacement, parameters.maximumDisplacement);
            command.SetComputeFloatParam(
                _shader,
                NeighbourSimulationIds.MaximumInwardDisplacement,
                parameters.maximumInwardDisplacement);
            command.SetComputeBufferParam(
                _shader, _integrateKernel, NeighbourSimulationIds.ReadPositions,
                _resource.Live.Simulation.Position(read));
            command.SetComputeBufferParam(
                _shader, _integrateKernel, NeighbourSimulationIds.ReadVelocities,
                _resource.Live.Simulation.Velocity(read));
            command.SetComputeBufferParam(
                _shader, _integrateKernel, NeighbourSimulationIds.WritePositions,
                _resource.Live.Simulation.Position(write));
            command.SetComputeBufferParam(
                _shader, _integrateKernel, NeighbourSimulationIds.WriteVelocities,
                _resource.Live.Simulation.Velocity(write));
            command.SetComputeBufferParam(
                _shader, _integrateKernel, NeighbourSimulationIds.ExternalForces,
                _resource.Live.Simulation.ExternalForces);
            command.SetComputeBufferParam(
                _shader, _integrateKernel, NeighbourSimulationIds.SimulationStatus,
                _resource.Live.Simulation.Status);
            BindAttribute(
                command, _integrateKernel, NeighbourSimulationIds.RestPositions, AttributeIds.RestPosition);
            BindAttribute(
                command, _integrateKernel, NeighbourSimulationIds.RestNormals, AttributeIds.RestNormal);
            BindAttribute(command, _integrateKernel, NeighbourSimulationIds.Masses, AttributeIds.Mass);
            BindTopology(command, _integrateKernel);
            // With no stage force the kernel reads a flag, not the buffer, and runs as it did
            // before stages existed: the same bits (Phase 8, §5.8 "The force").
            GraphicsBuffer stageForce = StageForce();
            command.SetComputeIntParam(_shader, SimulationStageIds.StageForceEnabled, stageForce != null ? 1 : 0);
            command.SetComputeBufferParam(
                _shader, _integrateKernel, SimulationStageIds.StageForces,
                // Unread without a stage force; a read-only buffer of the same shape, never one the
                // kernel writes (D3D refuses a resource bound for reading and writing at once).
                stageForce ?? _resource.Attributes.Require(AttributeIds.RestNormal).Buffer);
            command.BeginSample("ProcGeo.Simulation.Step");
            command.DispatchCompute(
                _shader, _integrateKernel, ThreadGroups(_resource.Layout.VertexCount), 1, 1);
            DispatchCount++;
            command.EndSample("ProcGeo.Simulation.Step");
            ReadIndex = write;
            uint step = StepSequence;
            StepSequence++;
            Time += parameters.fixedDeltaTime;
            if (_stages.Count != 0)
            {
                SimulationStageContext context = new(
                    _resource, ReadIndex, parameters.fixedDeltaTime, step, Time, stepInFrame, stepsInFrame);
                command.BeginSample("ProcGeo.Simulation.Stages");
                for (int i = 0; i < _stages.Count; i++)
                    _stages[i].RecordStep(command, context);
                command.EndSample("ProcGeo.Simulation.Stages");
            }
        }

        private void BindCommon(int kernel, CommandBuffer command)
        {
            command.SetComputeIntParam(_shader, NeighbourSimulationIds.VertexCount, _resource.Layout.VertexCount);
            BindAttribute(command, kernel, NeighbourSimulationIds.RestPositions, AttributeIds.RestPosition);
        }

        private void BindPublish(CommandBuffer command)
        {
            command.SetComputeIntParam(_shader, NeighbourSimulationIds.VertexCount, _resource.Layout.VertexCount);
            command.SetComputeFloatParam(_shader, NeighbourSimulationIds.Epsilon, 1e-6f);
            command.SetComputeBufferParam(
                _shader, _publishKernel, NeighbourSimulationIds.ReadPositions,
                _resource.Live.Simulation.Position(ReadIndex));
            command.SetComputeBufferParam(
                _shader, _publishKernel, NeighbourSimulationIds.DynamicVertices, _resource.Live.DynamicVertices);
            BindAttribute(command, _publishKernel, NeighbourSimulationIds.RestPositions, AttributeIds.RestPosition);
            command.SetComputeBufferParam(
                _shader, _publishKernel, NeighbourSimulationIds.Indices, _resource.Indices);
            command.SetComputeBufferParam(
                _shader, _publishKernel, NeighbourSimulationIds.VertexFaceOffsets,
                _resource.Topology.VertexFaceOffsets);
            command.SetComputeBufferParam(
                _shader, _publishKernel, NeighbourSimulationIds.VertexFaces, _resource.Topology.VertexFaces);
            BindAttribute(command, _publishKernel, NeighbourSimulationIds.RestNormals, AttributeIds.RestNormal);
        }

        private void DispatchPublish(CommandBuffer command) =>
            DispatchPublishInternal(command);

        private void DispatchPublishInternal(CommandBuffer command)
        {
            command.BeginSample("ProcGeo.Simulation.Normals");
            command.BeginSample("ProcGeo.Simulation.Publish");
            command.DispatchCompute(
                _shader, _publishKernel, ThreadGroups(_resource.Layout.VertexCount), 1, 1);
            DispatchCount++;
            command.EndSample("ProcGeo.Simulation.Publish");
            command.EndSample("ProcGeo.Simulation.Normals");
        }

        private void BindTopology(CommandBuffer command, int kernel)
        {
            command.SetComputeBufferParam(
                _shader, kernel, NeighbourSimulationIds.NeighbourOffsets, _resource.Topology.NeighbourOffsets);
            command.SetComputeBufferParam(
                _shader, kernel, NeighbourSimulationIds.Neighbours, _resource.Topology.Neighbours);
            command.SetComputeBufferParam(
                _shader, kernel, NeighbourSimulationIds.NeighbourEdge, _resource.Topology.NeighbourEdge);
            command.SetComputeBufferParam(
                _shader, kernel, NeighbourSimulationIds.RestLengths, _resource.Topology.EdgeRestLength);
            command.SetComputeBufferParam(
                _shader, kernel, NeighbourSimulationIds.EdgeTypes, _resource.Topology.EdgeTypes);
        }

        private void BindAttribute(
            CommandBuffer command,
            int kernel,
            int name,
            AttributeId id) =>
            command.SetComputeBufferParam(
                _shader, kernel, name, _resource.Attributes.Require(id).Buffer);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scheduler.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(NeighbourSimulation));
        }

        private static int ThreadGroups(int count) => GeometryCompute.Groups(count);

        private static bool IsFinite(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
            !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
            !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }

    [NoAutoStaticsCleanup]
    internal static class NeighbourSimulationIds
    {
        public static readonly int CurrentVelocities = Shader.PropertyToID("_CurrentVelocities");
        public static readonly int Damping = Shader.PropertyToID("_Damping");
        public static readonly int DeltaTime = Shader.PropertyToID("_DeltaTime");
        public static readonly int DynamicVertices = Shader.PropertyToID("_DynamicVertices");
        public static readonly int EdgeTypes = Shader.PropertyToID("_EdgeTypes");
        public static readonly int Epsilon = Shader.PropertyToID("_Epsilon");
        public static readonly int ExternalForces = Shader.PropertyToID("_ExternalForces");
        public static readonly int ImpulseDirection = Shader.PropertyToID("_ImpulseDirection");
        public static readonly int ImpulseMagnitude = Shader.PropertyToID("_ImpulseMagnitude");
        public static readonly int ImpulseVertex = Shader.PropertyToID("_ImpulseVertex");
        public static readonly int Indices = Shader.PropertyToID("_Indices");
        public static readonly int Masses = Shader.PropertyToID("_Masses");
        public static readonly int MaximumDisplacement = Shader.PropertyToID("_MaximumDisplacement");
        public static readonly int MaximumInwardDisplacement = Shader.PropertyToID("_MaximumInwardDisplacement");
        public static readonly int MaximumVelocity = Shader.PropertyToID("_MaximumVelocity");
        public static readonly int NeighbourEdge = Shader.PropertyToID("_NeighbourEdge");
        public static readonly int NeighbourOffsets = Shader.PropertyToID("_NeighbourOffsets");
        public static readonly int Neighbours = Shader.PropertyToID("_Neighbours");
        public static readonly int PositionsA = Shader.PropertyToID("_PositionsA");
        public static readonly int PositionsB = Shader.PropertyToID("_PositionsB");
        public static readonly int PreviousPositions = Shader.PropertyToID("_PreviousPositions");
        public static readonly int ReadPositions = Shader.PropertyToID("_ReadPositions");
        public static readonly int ReadVelocities = Shader.PropertyToID("_ReadVelocities");
        public static readonly int RestLengths = Shader.PropertyToID("_RestLengths");
        public static readonly int RestNormals = Shader.PropertyToID("_RestNormals");
        public static readonly int RestPositions = Shader.PropertyToID("_RestPositions");
        public static readonly int RestoringStiffness = Shader.PropertyToID("_RestoringStiffness");
        public static readonly int SimulationStatus = Shader.PropertyToID("_SimulationStatus");
        public static readonly int Stiffness = Shader.PropertyToID("_Stiffness");
        public static readonly int VelocitiesA = Shader.PropertyToID("_VelocitiesA");
        public static readonly int VelocitiesB = Shader.PropertyToID("_VelocitiesB");
        public static readonly int VertexCount = Shader.PropertyToID("_VertexCount");
        public static readonly int VertexFaceOffsets = Shader.PropertyToID("_VertexFaceOffsets");
        public static readonly int VertexFaces = Shader.PropertyToID("_VertexFaces");
        public static readonly int WritePositions = Shader.PropertyToID("_WritePositions");
        public static readonly int WriteVelocities = Shader.PropertyToID("_WriteVelocities");
    }
}
