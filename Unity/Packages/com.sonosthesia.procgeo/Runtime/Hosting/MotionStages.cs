using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The one thing that moves a generated geometry: its paths, its regions, the rest surface's
    /// deformers, or the neighbour simulation. The host steps it once per update and knows no
    /// more about it. Each has a clock of its own, never <c>Time.*</c>, that starts at 0 with the
    /// geometry.
    /// </summary>
    public interface IMotionStage : IDisposable
    {
        /// <summary>Seconds of motion so far: the clock its deformers are given.</summary>
        float Time { get; }

        /// <summary>
        /// Moves the geometry on by <paramref name="deltaTime"/> and publishes it; false when it
        /// did not move (a simulation between two of its steps).
        /// </summary>
        bool Step(float deltaTime);

        /// <summary>An update nobody sees: the clock advances, nothing is dispatched.</summary>
        void Skip(float deltaTime);

        /// <summary>Seen again after skipped updates: publishes the present. False when there is nothing to publish.</summary>
        bool CatchUp();

        /// <summary>The geometry at rest, and the clock at 0.</summary>
        void Reset();

        /// <summary>How far a vertex can be from the rest bounds: the margin the host draws them with.</summary>
        float MaximumReach { get; }
    }

    /// <summary>The shape pass of the stages that have one.</summary>
    internal static class ShapeDrivers
    {
        /// <summary>The drivers say which shapes show this update; none leaves the rest shape.</summary>
        public static void Drive(ShapeStage shapes, List<IShapeDriver> drivers, float time)
        {
            if (shapes == null) return;
            shapes.ClearLayers();
            for (int i = 0; i < drivers.Count; i++)
            {
                IShapeDriver driver = drivers[i];
                if (driver != null && driver.Enabled)
                    driver.Drive(shapes, time);
            }
        }
    }

    /// <summary>Path-bound geometry: pose drivers, shapes, then path and vertex deformers.</summary>
    public sealed class PathMotionStage : IMotionStage
    {
        private readonly GeometryHostItems _items;

        public PathMotionStage(PathDeformationPipeline pipeline, GeometryHostItems items)
        {
            Pipeline = pipeline;
            _items = items;
        }

        public PathDeformationPipeline Pipeline { get; }
        public float Time { get; private set; }
        public float MaximumReach => Pipeline.Settings.maximumDisplacement + (Pipeline.Shapes?.Reach ?? 0f);

        public bool Step(float deltaTime)
        {
            Time += deltaTime;
            DrivePose(deltaTime);
            ShapeDrivers.Drive(Pipeline.Shapes, _items.ShapeDrivers, Time);
            Pipeline.Execute(_items.PathDeformers, _items.VertexDeformers, deltaTime, Time);
            return true;
        }

        // The drivers advance clocks of their own: they are driven too.
        public void Skip(float deltaTime)
        {
            Time += deltaTime;
            DrivePose(deltaTime);
        }

        public bool CatchUp() => Step(0f);

        public void Reset()
        {
            Time = 0f;
            Pipeline.Reset();
        }

        // Drivers say which clips show this update, and advance their own clocks; none
        // leaves the paths at rest.
        private void DrivePose(float deltaTime)
        {
            PathPoseStage pose = Pipeline.Pose;
            if (pose == null) return;
            pose.ClearLayers();
            List<IPathPoseDriver> drivers = _items.PoseDrivers;
            for (int i = 0; i < drivers.Count; i++)
            {
                IPathPoseDriver driver = drivers[i];
                if (driver != null && driver.Enabled)
                    driver.Drive(pose, deltaTime);
            }
        }

        public void Dispose() => Pipeline.Dispose();
    }

    /// <summary>Region-bound geometry: region deformers.</summary>
    public sealed class RegionMotionStage : IMotionStage
    {
        private readonly GeometryHostItems _items;

        public RegionMotionStage(RegionDeformationPipeline pipeline, GeometryHostItems items)
        {
            Pipeline = pipeline;
            _items = items;
        }

        public RegionDeformationPipeline Pipeline { get; }
        public float Time { get; private set; }
        public float MaximumReach => Pipeline.MaximumReach;

        public bool Step(float deltaTime)
        {
            Time += deltaTime;
            Pipeline.Execute(_items.RegionDeformers, deltaTime, Time);
            return true;
        }

        public void Skip(float deltaTime) => Time += deltaTime;

        public bool CatchUp() => Step(0f);

        public void Reset()
        {
            Time = 0f;
            Pipeline.Reset();
        }

        public void Dispose() => Pipeline.Dispose();
    }

    /// <summary>The surface stage: shapes, then vertex deformers, on geometry with neither paths nor regions.</summary>
    public sealed class SurfaceMotionStage : IMotionStage
    {
        private readonly GeometryHostItems _items;

        public SurfaceMotionStage(SurfaceDeformationPipeline pipeline, GeometryHostItems items)
        {
            Pipeline = pipeline;
            _items = items;
        }

        public SurfaceDeformationPipeline Pipeline { get; }
        public float Time { get; private set; }
        public float MaximumReach => Pipeline.MaximumReach + (Pipeline.Shapes?.Reach ?? 0f);

        public bool Step(float deltaTime)
        {
            Time += deltaTime;
            ShapeDrivers.Drive(Pipeline.Shapes, _items.ShapeDrivers, Time);
            Pipeline.Execute(_items.VertexDeformers, deltaTime, Time);
            return true;
        }

        public void Skip(float deltaTime) => Time += deltaTime;

        public bool CatchUp() => Step(0f);

        public void Reset()
        {
            Time = 0f;
            Pipeline.Reset();
        }

        public void Dispose() => Pipeline.Dispose();
    }

    /// <summary>
    /// The neighbour simulation in fixed steps, with the fields that push it and the stages other
    /// components add to it (a wave, contact). It stands still while nobody sees it.
    /// </summary>
    public sealed class SimulationMotionStage : IMotionStage
    {
        private readonly GeometryResource _resource;
        private readonly GeometryHostItems _items;
        private readonly Transform _transform;
        private readonly SimulationScheduler _scheduler = new();
        private readonly List<IGeometryField> _externalFields;
        private GeometryFieldSettings _fieldSettings;
        private FieldAccumulator _fields;
        private GraphDistanceOperator _graphDistance;

        /// <param name="externalFields">The host's list of fields; call <see cref="RebuildFields"/> when it changes.</param>
        public SimulationMotionStage(GeometryResource resource, GeometryHostItems items, Transform transform,
            List<IGeometryField> externalFields)
        {
            _resource = resource;
            _items = items;
            _transform = transform;
            _externalFields = externalFields;
            Simulation = new NeighbourSimulation(resource);
        }

        public NeighbourSimulation Simulation { get; }
        public float Time { get; private set; }
        /// <summary>The checked parameters of the steps to come.</summary>
        public SimulationParameters Parameters { get; set; }
        public float MaximumReach => Parameters.maximumDisplacement;
        public int LastStepCount => _scheduler.LastStepCount;
        public float LastDroppedTime => _scheduler.LastDroppedTime;

        /// <summary>The strengths and shapes of the fields; which fields there are changes at <see cref="RebuildFields"/>.</summary>
        public void SetFieldSettings(in GeometryFieldSettings settings) => _fieldSettings = settings;

        public bool Step(float deltaTime)
        {
            // The fields are recorded only on a frame that steps: their forces act during the
            // steps of that frame, and an impulse is consumed when it is recorded, so one
            // recorded on a frame without a step was lost (Phase 7 M6).
            int steps = _scheduler.Accumulate(deltaTime, Parameters);
            if (steps == 0) return false;

            _fields?.Record(new FieldParameters
            {
                phase = Mathf.Repeat(Time * _fieldSettings.pulseFrequency, 1f),
                pulseAmplitude = _fieldSettings.pulseAmplitude,
                pulseWidth = _fieldSettings.pulseWidth,
                directionalStrength = _fieldSettings.directionalStrength,
                direction = _transform.InverseTransformDirection(_fieldSettings.directionalDirection.normalized),
                pulseWeight = _fieldSettings.pulseWeight,
                directionalWeight = _fieldSettings.directionalWeight,
                simulationTime = Time
            });
            Simulation.RecordFixedSteps(steps, Parameters);
            Time += steps * Parameters.fixedDeltaTime;
            return true;
        }

        /// <summary>One fixed step now, paused or not, without the fields.</summary>
        public void SingleStep()
        {
            SimulationParameters single = Parameters;
            single.paused = false;
            Simulation.RecordFixedSteps(1, single);
            Time += Parameters.fixedDeltaTime;
        }

        // The simulation resumes from where it stopped.
        public void Skip(float deltaTime)
        {
        }

        public bool CatchUp() => false;

        public void Reset()
        {
            Simulation.Reset();
            _scheduler.Reset();
            Time = 0f;
        }

        /// <summary>Makes the accumulator of the settings' fields and the host's, or none when there are no fields.</summary>
        public void RebuildFields()
        {
            _fields?.Dispose();
            _fields = null;
            _graphDistance?.Dispose();
            _graphDistance = null;

            List<IGeometryField> fields = new();
            if (_fieldSettings.fieldsEnabled)
            {
                int source = Mathf.Clamp(_fieldSettings.graphSourceVertex, 0, _resource.Layout.VertexCount - 1);
                _graphDistance = new GraphDistanceOperator(
                    new[] { source },
                    Mathf.Max(8, _resource.Layout.MaxSortDegree *
                        Mathf.CeilToInt(Mathf.Sqrt(_resource.Layout.VertexCount))));
                _graphDistance.Execute(_resource);
                if (_fieldSettings.pulseEnabled)
                    fields.Add(new GraphPulseField());
                if (_fieldSettings.directionalEnabled)
                    fields.Add(new DirectionalField());
            }
            fields.AddRange(_externalFields);
            if (fields.Count > 0)
                _fields = new FieldAccumulator(_resource, fields);
        }

        /// <summary>
        /// Detaches the stage sources from <paramref name="index"/> on, then attaches them again in
        /// order: a later source may depend on the one that changed (contact on the wave).
        /// </summary>
        public void ReattachFrom(int index)
        {
            List<ISimulationStageSource> sources = _items.StageSources;
            for (int i = sources.Count - 1; i >= index; i--)
                Detach(sources[i]);
            for (int i = index; i < sources.Count; i++)
                if (IsAlive(sources[i]))
                    sources[i].AttachStages(_resource, Simulation);
        }

        public static void Detach(ISimulationStageSource source)
        {
            if (IsAlive(source)) source.DetachStages();
        }

        private static bool IsAlive(ISimulationStageSource source) =>
            source is not UnityEngine.Object unityObject || unityObject != null;

        public void Dispose()
        {
            for (int i = _items.StageSources.Count - 1; i >= 0; i--)
                Detach(_items.StageSources[i]);
            Simulation.Dispose();
            _fields?.Dispose();
            _fields = null;
            _graphDistance?.Dispose();
            _graphDistance = null;
        }
    }
}
