using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Work that runs inside the solver's fixed steps (Reactive Geometry Phase 8): after each step
    /// the solver records, every stage records its own dispatches into the same command buffer,
    /// in the order of <see cref="Order"/> (registration order among equals). The surface wave and
    /// contact are the two stages so far. A stage never reads back.
    /// </summary>
    public interface ISimulationStage
    {
        /// <summary>Lower runs first. Contact (0) writes the strikes the wave (10) reads.</summary>
        int Order { get; }

        /// <summary>
        /// Once per frame that steps, before its first step: uploads what the frame brings (driven
        /// probes, changed properties). Allocates nothing.
        /// </summary>
        void BeginFrame(CommandBuffer command, in SimulationFrameContext context);

        /// <summary>After one fixed step of the solver, reading the state it has just written.</summary>
        void RecordStep(CommandBuffer command, in SimulationStageContext context);

        /// <summary>Once per frame that steps, after its last step, beside the mesh's publish.</summary>
        void RecordPublish(CommandBuffer command, in SimulationStageContext context);

        /// <summary>Records the return to the stage's start (the simulation was reset).</summary>
        void RecordReset(CommandBuffer command, in SimulationStageContext context);
    }

    /// <summary>A stage that adds a force per vertex to the solver's next step (the wave, D3).</summary>
    public interface ISimulationForceStage : ISimulationStage
    {
        /// <summary>
        /// A <c>float3</c> per vertex that <c>NeighbourIntegrate</c> adds to the external force,
        /// or <c>null</c> for none this step: with none, the solver runs exactly as without the stage.
        /// </summary>
        GraphicsBuffer StageForce { get; }
    }

    /// <summary>What a stage reads when the solver calls it.</summary>
    public readonly struct SimulationStageContext
    {
        public SimulationStageContext(
            GeometryResource geometry,
            int readIndex,
            float fixedDeltaTime,
            uint step,
            float time,
            int stepInFrame,
            int stepsInFrame)
        {
            Geometry = geometry;
            ReadIndex = readIndex;
            FixedDeltaTime = fixedDeltaTime;
            Step = step;
            Time = time;
            StepInFrame = stepInFrame;
            StepsInFrame = stepsInFrame;
        }

        public GeometryResource Geometry { get; }
        /// <summary>The half of the ping-pong pair that holds the state just written.</summary>
        public int ReadIndex { get; }
        public GraphicsBuffer Positions => Geometry.Live.Simulation.Position(ReadIndex);
        public GraphicsBuffer Velocities => Geometry.Live.Simulation.Velocity(ReadIndex);
        public float FixedDeltaTime { get; }
        /// <summary>The index of the step just recorded, counted from the last reset (the first is 0).</summary>
        public uint Step { get; }
        /// <summary>Simulation time at the end of this step.</summary>
        public float Time { get; }
        /// <summary>This step's place among the frame's steps (0 based).</summary>
        public int StepInFrame { get; }
        public int StepsInFrame { get; }
    }

    /// <summary>What a stage reads at the start of a frame that steps.</summary>
    public readonly struct SimulationFrameContext
    {
        public SimulationFrameContext(GeometryResource geometry, int steps, float fixedDeltaTime, uint firstStep, float time)
        {
            Geometry = geometry;
            Steps = steps;
            FixedDeltaTime = fixedDeltaTime;
            FirstStep = firstStep;
            Time = time;
        }

        public GeometryResource Geometry { get; }
        public int Steps { get; }
        public float FixedDeltaTime { get; }
        /// <summary>The index the frame's first step will have.</summary>
        public uint FirstStep { get; }
        /// <summary>Simulation time before the frame's first step.</summary>
        public float Time { get; }
        /// <summary>The time the frame's steps cover.</summary>
        public float Duration => Steps * FixedDeltaTime;
    }

    /// <summary>
    /// A component (or test rig) that owns stages and adds them to a simulation when its host has
    /// one: when the host generates, and when the component is enabled after that.
    /// </summary>
    public interface ISimulationStageSource : IGeometryHostItem
    {
        /// <summary>
        /// Sources attach in this order, lowest first: a source whose stages need another's attaches
        /// after it (the surface wave 0, contact 10, which writes into the wave's strike records).
        /// </summary>
        int AttachOrder { get; }

        /// <summary>Creates the source's stages on <paramref name="simulation"/>. Reports problems; does not throw.</summary>
        void AttachStages(GeometryResource resource, NeighbourSimulation simulation);

        /// <summary>Removes and releases the stages. Safe to call when none are attached.</summary>
        void DetachStages();
    }

    [NoAutoStaticsCleanup]
    internal static class SimulationStageIds
    {
        public static readonly int StageForces = Shader.PropertyToID("_StageForces");
        public static readonly int StageForceEnabled = Shader.PropertyToID("_StageForceEnabled");
    }
}
