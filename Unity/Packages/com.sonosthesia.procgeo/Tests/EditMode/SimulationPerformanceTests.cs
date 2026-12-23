using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Budgets of the neighbour simulation and the fields on the icosphere (Phase 7 M4;
    /// Docs/ReactiveGeometry/Design.md section 13). Structural budgets (allocation, GPU memory,
    /// finite state, release) run in the regression run; time budgets in the explicit
    /// <see cref="PerformanceProbe.Category"/>. The rig does per frame what the host does in
    /// <c>ProceduralMeshRenderer.StepSimulation</c>: the fields, then the fixed steps the
    /// scheduler gives for 1/60 s, then the publish.
    /// </summary>
    public sealed class SimulationPerformanceTests
    {
        private const double Mebibyte = 1024.0 * 1024.0;
        private const float FrameTime = 1f / 60f;

        /// <summary>The fields measured, one at a time or all together.</summary>
        public enum FieldSet
        {
            None,
            GraphPulse,
            Directional,
            NoiseSimplex,
            NoiseVoronoi,
            ImpulseOne,
            ImpulsePoolFull,
            WaveOne,
            WavePoolFull,
            All
        }

        /// <summary>
        /// GPU bytes per frequency, with every field: twice the measurement of Phase 7 M4
        /// (100, 383, 1,516 and 6,046 KiB), rounded up.
        /// </summary>
        private static IEnumerable<TestCaseData> StructuralSizes()
        {
            yield return new TestCaseData(4, 0.2 * Mebibyte).SetName("Frequency4Structure");
            yield return new TestCaseData(8, 0.75 * Mebibyte).SetName("Frequency8Structure");
            yield return new TestCaseData(16, 3.0 * Mebibyte).SetName("Frequency16Structure");
            yield return new TestCaseData(32, 12.0 * Mebibyte).SetName("Frequency32Structure");
        }

        /// <summary>
        /// Milliseconds of one step and of one frame per frequency, nominal preset (and the
        /// maximum preset at 16): twice the median of three run medians of Phase 7 M4, rounded
        /// up to two significant figures (D13). The times hardly depend on the size: below
        /// 10,000 vertices a step costs its submission, not its GPU work.
        /// </summary>
        private static IEnumerable<TestCaseData> TimedSizes()
        {
            yield return new TestCaseData(4, false, 0.06, 0.072).SetName("Frequency4Time");
            yield return new TestCaseData(8, false, 0.048, 0.068).SetName("Frequency8Time");
            yield return new TestCaseData(16, false, 0.05, 0.064).SetName("Frequency16Time");
            yield return new TestCaseData(32, false, 0.044, 0.076).SetName("Frequency32Time");
            yield return new TestCaseData(16, true, 0.044, 0.038).SetName("Frequency16MaximumTime");
        }

        /// <summary>
        /// Milliseconds a field adds to a frame of the nominal simulation at frequency 16: twice
        /// the median of Phase 7 M4, rounded up (D13).
        /// </summary>
        private static IEnumerable<TestCaseData> TimedFields()
        {
            yield return new TestCaseData(FieldSet.GraphPulse, 0.058).SetName("GraphPulseTime");
            yield return new TestCaseData(FieldSet.Directional, 0.046).SetName("DirectionalTime");
            yield return new TestCaseData(FieldSet.NoiseSimplex, 0.066).SetName("NoiseSimplexTime");
            yield return new TestCaseData(FieldSet.NoiseVoronoi, 0.086).SetName("NoiseVoronoiTime");
            yield return new TestCaseData(FieldSet.ImpulseOne, 0.2).SetName("ImpulseOneTime");
            yield return new TestCaseData(FieldSet.ImpulsePoolFull, 0.31).SetName("ImpulsePoolFullTime");
            yield return new TestCaseData(FieldSet.WaveOne, 0.16).SetName("WaveOneTime");
            yield return new TestCaseData(FieldSet.WavePoolFull, 0.16).SetName("WavePoolFullTime");
            yield return new TestCaseData(FieldSet.All, 0.5).SetName("AllTime");
        }

        [OneTimeSetUp]
        public void WarmUp()
        {
            // First use loads kernels and JIT-compiles the rig; keep it out of the budgets.
            if (!SystemInfo.supportsComputeShaders) return;
            using SimulationRig rig = new(4, SimulationParameters.Nominal, FieldSet.All);
            for (int i = 0; i < 4; i++)
                rig.Update(i);
            rig.Synchronise();
        }

        /// <summary>
        /// What does not depend on how busy the machine is: no allocation in steady state, GPU
        /// memory, a finite state after 240 frames of every field, and release.
        /// </summary>
        [TestCaseSource(nameof(StructuralSizes))]
        public void SimulationMeetsStructuralBudget(int frequency, double gpuBudget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            int buffersBefore = GpuBufferRegistry.Count;
            long bytesBefore = PerformanceProbe.RegisteredBytes();
            using (SimulationRig rig = new(frequency, SimulationParameters.Nominal, FieldSet.All))
            {
                long gpuBytes = PerformanceProbe.RegisteredBytes() - bytesBefore;
                for (int i = 0; i < 10; i++)
                    rig.Update(i);
                rig.Synchronise();

                int frames = rig.Frames, steps = rig.StepsTaken, published = rig.PublishedFrames;
                long dispatches = rig.Dispatches;
                long allocated = AllocationProbe.SteadyAllocation(() =>
                {
                    for (int i = 0; i < PerformanceProbe.DefaultUpdates; i++)
                        rig.Update(10 + i);
                });
                SimulationStatus status = rig.Synchronise();
                Vector3[] positions = rig.ReadPositions();
                frames = rig.Frames - frames;
                steps = rig.StepsTaken - steps;
                published = rig.PublishedFrames - published;
                dispatches = rig.Dispatches - dispatches;
                // One integrate per step; per frame that stepped, one publish and the fields
                // (fields are recorded only on frames that step, Phase 7 M6).
                long expectedDispatches = steps + published + (long)published * rig.FieldDispatchesPerFrame;

                string report =
                    $"frequency {frequency}: {rig.VertexCount} vertices, {rig.TriangleCount} triangles; " +
                    $"{rig.StepsTaken} steps in {rig.Frames} frames; GPU {gpuBytes / 1024.0:F0} KiB " +
                    $"(budget {gpuBudget / 1024.0:F0}); {allocated} B allocated over {PerformanceProbe.DefaultUpdates} frames; " +
                    $"{dispatches} dispatches in {frames} frames, {published} of which stepped " +
                    $"({rig.FieldDispatchesPerFrame} per stepping frame for the fields)";
                PerformanceProbe.Report(report);

                Assert.That(status.InvalidValueCount, Is.Zero, "Invalid simulation values");
                Assert.That(positions.All(p => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z)), Is.True);
                Assert.That(allocated, Is.Zero, "Steady-state frames must not allocate.");
                Assert.That(dispatches, Is.EqualTo(expectedDispatches), report);
                Assert.That(gpuBytes, Is.LessThanOrEqualTo(gpuBudget), report);
            }
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffersBefore), "Every buffer is released.");
        }

        /// <summary>
        /// Wall-clock budgets: one fixed step, and one frame at 60 fps (the fields, the steps the
        /// scheduler gives, the publish), with no field.
        /// </summary>
        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCaseSource(nameof(TimedSizes))]
        public void SimulationMeetsTimeBudget(int frequency, bool maximum, double stepBudget, double frameBudget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            SimulationParameters parameters = maximum ? SimulationParameters.Maximum : SimulationParameters.Nominal;
            using SimulationRig rig = new(frequency, parameters, FieldSet.None);
            PerformanceProbe.Timing step = PerformanceProbe.Updates(_ => rig.Step(), () => rig.Synchronise());
            PerformanceProbe.Timing frame = PerformanceProbe.Updates(rig.Update, () => rig.Synchronise());
            string report = PerformanceProbe.Report(
                $"frequency {frequency}, {(maximum ? "maximum" : "nominal")} preset: {rig.VertexCount} vertices; " +
                $"step {step} (budget {stepBudget}); frame {frame} (budget {frameBudget}); " +
                $"{rig.StepsTaken} steps in {rig.Frames} frames");
            Assert.That(step.Median, Is.LessThanOrEqualTo(stepBudget), report);
            Assert.That(frame.Median, Is.LessThanOrEqualTo(frameBudget), report);
        }

        /// <summary>
        /// Wall-clock budgets of the fields at frequency 16, nominal preset: what each adds to a
        /// frame of the simulation alone (both measured in the same test, one after the other).
        /// </summary>
        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCaseSource(nameof(TimedFields))]
        public void FieldMeetsTimeBudget(FieldSet set, double addedBudget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            PerformanceProbe.Timing alone;
            using (SimulationRig rig = new(16, SimulationParameters.Nominal, FieldSet.None))
                alone = PerformanceProbe.Updates(rig.Update, () => rig.Synchronise());
            PerformanceProbe.Timing with;
            int vertices;
            using (SimulationRig rig = new(16, SimulationParameters.Nominal, set))
            {
                vertices = rig.VertexCount;
                with = PerformanceProbe.Updates(rig.Update, () => rig.Synchronise());
            }
            double added = with.Median - alone.Median;
            string report = PerformanceProbe.Report(
                $"{set} at frequency 16 ({vertices} vertices): frame alone {alone}; with the field {with}; " +
                $"added {added:F3} ms (budget {addedBudget})");
            Assert.That(added, Is.LessThanOrEqualTo(addedBudget), report);
        }

        /// <summary>An icosphere on the GPU with the neighbour simulation and a set of fields.</summary>
        private sealed class SimulationRig : IDisposable
        {
            private readonly GeometryTestContext _context;
            private readonly NeighbourSimulation _simulation;
            private readonly SimulationScheduler _scheduler = new();
            private readonly SimulationParameters _parameters;
            private readonly GeometryFieldSettings _fieldSettings;
            private readonly FieldAccumulator _fields;
            private readonly GraphDistanceOperator _graphDistance;
            private readonly DeformationEventPool _impulses;
            private readonly DeformationEventPool _waves;
            private readonly int _impulsesPerFrame;
            private float _time;

            public SimulationRig(int frequency, SimulationParameters parameters, FieldSet set)
            {
                _parameters = SimulationParameters.Validate(parameters, out _);
                _context = GeometryTestContext.Build(frequency);
                try
                {
                    _simulation = new NeighbourSimulation(_context.Resource);
                    _fieldSettings = GeometryFieldSettings.Default;
                    _fieldSettings.fieldsEnabled = true;
                    _fieldSettings.directionalStrength = 2f;
                    _fieldSettings.directionalDirection = new Vector3(1f, 0.5f, 0f);
                    List<IGeometryField> fields = new();
                    bool all = set == FieldSet.All;
                    if (all || set == FieldSet.GraphPulse)
                    {
                        GeometryResource resource = _context.Resource;
                        _graphDistance = new GraphDistanceOperator(new[] { 0 },
                            Mathf.Max(8, resource.Layout.MaxSortDegree * Mathf.CeilToInt(Mathf.Sqrt(resource.Layout.VertexCount))));
                        _graphDistance.Execute(resource);
                        fields.Add(new GraphPulseField());
                    }
                    if (all || set == FieldSet.Directional)
                        fields.Add(new DirectionalField());
                    if (all || set == FieldSet.NoiseSimplex)
                        fields.Add(new NoiseDeformationField(Noise(SpatialNoiseMode.Simplex)));
                    if (all || set == FieldSet.NoiseVoronoi)
                        fields.Add(new NoiseDeformationField(Noise(SpatialNoiseMode.VoronoiF1)));
                    if (all || set == FieldSet.ImpulseOne || set == FieldSet.ImpulsePoolFull)
                    {
                        _impulses = new DeformationEventPool(DeformationEventPool.DefaultCapacity, "Performance Impulses");
                        _impulsesPerFrame = set == FieldSet.ImpulseOne ? 1 : _impulses.Capacity;
                        fields.Add(new ImpulseDeformationField(_impulses));
                    }
                    if (all || set == FieldSet.WaveOne || set == FieldSet.WavePoolFull)
                    {
                        _waves = new DeformationEventPool(DeformationEventPool.DefaultCapacity, "Performance Waves");
                        int waves = set == FieldSet.WaveOne ? 1 : _waves.Capacity;
                        for (int i = 0; i < waves; i++)
                            _waves.AddWave(Direction(i), 0f, 0.5f, 1f, 0.2f, 1e6f);
                        fields.Add(new RadialWaveDeformationField(_waves));
                    }
                    if (fields.Count > 0)
                        _fields = new FieldAccumulator(_context.Resource, fields);
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            public int VertexCount => _context.Resource.Layout.VertexCount;
            public int TriangleCount => _context.Resource.Layout.PrimitiveCount;
            public int Frames { get; private set; }
            public int StepsTaken { get; private set; }
            public int PublishedFrames { get; private set; }
            public long Dispatches => _simulation.DispatchCount + (_fields?.DispatchCount ?? 0);
            public int FieldDispatchesPerFrame => _fields?.DispatchesPerRecord ?? 0;

            /// <summary>One frame of 1/60 s, as the host runs it.</summary>
            public void Update(int frame)
            {
                Frames++;
                if (_impulses != null)
                {
                    for (int i = 0; i < _impulsesPerFrame; i++)
                        _impulses.AddImpulse(Direction(frame + i), _time, 0.5f, 0.4f);
                }
                int steps = _scheduler.Accumulate(FrameTime, _parameters);
                if (steps == 0) return;
                _fields?.Record(new FieldParameters
                {
                    phase = Mathf.Repeat(_time * _fieldSettings.pulseFrequency, 1f),
                    pulseAmplitude = _fieldSettings.pulseAmplitude,
                    pulseWidth = _fieldSettings.pulseWidth,
                    directionalStrength = _fieldSettings.directionalStrength,
                    direction = _fieldSettings.directionalDirection.normalized,
                    pulseWeight = _fieldSettings.pulseWeight,
                    directionalWeight = _fieldSettings.directionalWeight,
                    simulationTime = _time
                });
                _simulation.RecordFixedSteps(steps, _parameters);
                StepsTaken += steps;
                PublishedFrames++;
                _time += steps * _parameters.fixedDeltaTime;
            }

            /// <summary>One fixed step, without fields or publish.</summary>
            public void Step()
            {
                _simulation.RecordFixedSteps(1, _parameters, false);
                StepsTaken++;
            }

            /// <summary>One synchronous readback: waits for every queued frame.</summary>
            public SimulationStatus Synchronise() => SimulationDiagnostics.ReadStatus(_context.Resource);

            public Vector3[] ReadPositions() =>
                _context.Read<Vector3>(_context.Resource.Live.Simulation.Position(_simulation.ReadIndex));

            public void Dispose()
            {
                _fields?.Dispose();
                _graphDistance?.Dispose();
                _impulses?.Dispose();
                _waves?.Dispose();
                _simulation?.Dispose();
                _context?.Dispose();
            }

            private static NoiseDeformationSettings Noise(SpatialNoiseMode mode)
            {
                NoiseDeformationSettings settings = NoiseDeformationSettings.Default;
                settings.noise = mode;
                return settings;
            }

            // A point on the unit sphere that changes with i, as the centre of an event.
            private static Vector3 Direction(int i)
            {
                float a = i * 2.39996f;
                float z = 1f - 2f * ((i * 0.618034f) % 1f);
                float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
                return new Vector3(r * Mathf.Cos(a), r * Mathf.Sin(a), z);
            }
        }
    }
}
