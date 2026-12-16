using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Budgets of the parametric generators and of single-path deformation on a tube (Phase 7
    /// M5; Docs/ReactiveGeometry/Design.md section 13). Structural budgets (allocation,
    /// dispatches, GPU memory, release) run in the regression run; time budgets in the explicit
    /// <see cref="PerformanceProbe.Category"/>.
    /// </summary>
    public sealed class ParametricPerformanceTests
    {
        private const double Mebibyte = 1024.0 * 1024.0;

        /// <summary>The largest resolution the settings allow (u is clamped to 256, v to 128).</summary>
        private const int LargestU = 256;
        private const int LargestV = 128;

        /// <summary>The deformers on a tube.</summary>
        public enum DeformerSet
        {
            /// <summary>No deformer: the path pipeline alone.</summary>
            None,
            /// <summary>The Phase 5 scenes: bend, dynamic wave, normal offset.</summary>
            Phase5,
            /// <summary>Every path deformer (offset, bend, twist, wave, noise, turbulence, attractor) and the normal offset.</summary>
            Every
        }

        private static readonly ParametricGeometryType[] Surfaces =
        {
            ParametricGeometryType.Plane,
            ParametricGeometryType.Sine,
            ParametricGeometryType.Saddle,
            ParametricGeometryType.Twist,
            ParametricGeometryType.Cylinder,
            ParametricGeometryType.Torus,
            ParametricGeometryType.Mobius
        };

        private static readonly ParametricGeometryType[] Tubes =
        {
            ParametricGeometryType.LineTube,
            ParametricGeometryType.CircleTube,
            ParametricGeometryType.HelixTube,
            ParametricGeometryType.LissajousTube,
            ParametricGeometryType.TorusKnotTube
        };

        /// <summary>
        /// GPU bytes of each surface at the largest resolution and of each tube at its default:
        /// twice the measurement of Phase 7 M5, rounded up (15.4 to 15.5 MiB; 246 to 250 KiB).
        /// </summary>
        private static IEnumerable<TestCaseData> StructuralGenerators()
        {
            foreach (ParametricGeometryType type in Surfaces)
                yield return new TestCaseData(type, true, 31.0 * Mebibyte).SetName($"{type}LargestStructure");
            foreach (ParametricGeometryType type in Tubes)
                yield return new TestCaseData(type, false, 0.49 * Mebibyte).SetName($"{type}Structure");
        }

        /// <summary>
        /// Generation milliseconds (CPU build, upload, topology, attributes, validation and the
        /// readback): twice the median of three run medians of Phase 7 M5, rounded up (D13).
        /// </summary>
        private static IEnumerable<TestCaseData> TimedGenerators()
        {
            foreach ((ParametricGeometryType type, double small, double largest) in new[]
            {
                (ParametricGeometryType.Plane, 17.0, 480.0),
                (ParametricGeometryType.Sine, 12.0, 470.0),
                (ParametricGeometryType.Saddle, 12.0, 480.0),
                (ParametricGeometryType.Twist, 12.0, 450.0),
                (ParametricGeometryType.Cylinder, 11.0, 460.0),
                (ParametricGeometryType.Torus, 12.0, 430.0),
                (ParametricGeometryType.Mobius, 13.0, 490.0)
            })
            {
                yield return new TestCaseData(type, false, small).SetName($"{type}Time");
                yield return new TestCaseData(type, true, largest).SetName($"{type}LargestTime");
            }
            foreach ((ParametricGeometryType type, double budget) in new[]
            {
                (ParametricGeometryType.LineTube, 11.0),
                (ParametricGeometryType.CircleTube, 12.0),
                (ParametricGeometryType.HelixTube, 11.0),
                (ParametricGeometryType.LissajousTube, 11.0),
                (ParametricGeometryType.TorusKnotTube, 9.9)
            })
                yield return new TestCaseData(type, false, budget).SetName($"{type}Time");
        }

        /// <summary>
        /// The torus-knot tube of the Phase 5 scenes (64 x 12) and a long one (256 x 24); GPU
        /// bytes twice the measurement of Phase 7 M5 (475 and 3,760 KiB), rounded up.
        /// </summary>
        private static IEnumerable<TestCaseData> StructuralPaths()
        {
            foreach (DeformerSet set in Enum.GetValues(typeof(DeformerSet)))
            {
                yield return new TestCaseData(64, 12, set, 0.93 * Mebibyte).SetName($"Knot64x12{set}Structure");
                yield return new TestCaseData(256, 24, set, 7.4 * Mebibyte).SetName($"Knot256x24{set}Structure");
            }
        }

        /// <summary>Milliseconds of one update: twice the median of three run medians of Phase 7 M5 (D13).</summary>
        private static IEnumerable<TestCaseData> TimedPaths()
        {
            yield return new TestCaseData(64, 12, DeformerSet.None, 0.19).SetName("Knot64x12NoneTime");
            yield return new TestCaseData(64, 12, DeformerSet.Phase5, 0.3).SetName("Knot64x12Phase5Time");
            yield return new TestCaseData(64, 12, DeformerSet.Every, 0.39).SetName("Knot64x12EveryTime");
            yield return new TestCaseData(256, 24, DeformerSet.None, 0.39).SetName("Knot256x24NoneTime");
            yield return new TestCaseData(256, 24, DeformerSet.Phase5, 0.72).SetName("Knot256x24Phase5Time");
            yield return new TestCaseData(256, 24, DeformerSet.Every, 0.72).SetName("Knot256x24EveryTime");
        }

        [OneTimeSetUp]
        public void WarmUp()
        {
            // First use loads kernels and JIT-compiles the generators; keep it out of the budgets.
            if (!SystemInfo.supportsComputeShaders) return;
            foreach (ParametricGeometryType type in Surfaces.Concat(Tubes))
            {
                using ParametricRig rig = new(type, Settings(type, false));
            }
            using PathRig path = new(64, 12, DeformerSet.Every);
            path.Update(0);
            path.Synchronise();
        }

        /// <summary>Generation succeeds, validates, fits its GPU memory and releases everything.</summary>
        [TestCaseSource(nameof(StructuralGenerators))]
        public void GeneratorMeetsStructuralBudget(ParametricGeometryType type, bool largest, double gpuBudget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            int buffersBefore = GpuBufferRegistry.Count;
            long bytesBefore = PerformanceProbe.RegisteredBytes();
            using (ParametricRig rig = new(type, Settings(type, largest)))
            {
                long gpuBytes = PerformanceProbe.RegisteredBytes() - bytesBefore;
                string report =
                    $"{type} {rig.Describe}: {rig.Resource.Layout.VertexCount} vertices, " +
                    $"{rig.Resource.Layout.PrimitiveCount} triangles; GPU {gpuBytes / 1024.0:F0} KiB " +
                    $"(budget {gpuBudget / 1024.0:F0})";
                PerformanceProbe.Report(report);
                Assert.That(rig.Validation.ErrorCount, Is.Zero, "GPU validation errors");
                Assert.That(gpuBytes, Is.LessThanOrEqualTo(gpuBudget), report);
            }
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffersBefore), "Every buffer is released.");
        }

        /// <summary>Wall-clock budget of one generation, from the settings to a validated mesh.</summary>
        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCaseSource(nameof(TimedGenerators))]
        public void GeneratorMeetsTimeBudget(ParametricGeometryType type, bool largest, double budget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ParametricGeometrySettings settings = Settings(type, largest);
            int vertices = 0;
            string describe = null;
            PerformanceProbe.Timing build = PerformanceProbe.Once(() =>
            {
                using ParametricGeometryGenerator generator = new(type, settings);
            });
            PerformanceProbe.Timing generation = PerformanceProbe.Once(() =>
            {
                using ParametricRig rig = new(type, settings);
                vertices = rig.Resource.Layout.VertexCount;
                describe = rig.Describe;
            });
            string report = PerformanceProbe.Report(
                $"{type} {describe}: {vertices} vertices; CPU build {build}; generation {generation} (budget {budget})");
            Assert.That(generation.Median, Is.LessThanOrEqualTo(budget), report);
        }

        /// <summary>
        /// What does not depend on how busy the machine is: no allocation in steady state, one
        /// dispatch per deformer on top of the pipeline's own, GPU memory, and release.
        /// </summary>
        [TestCaseSource(nameof(StructuralPaths))]
        public void PathMeetsStructuralBudget(int uSegments, int vSegments, DeformerSet set, double gpuBudget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            int buffersBefore = GpuBufferRegistry.Count;
            long bytesBefore = PerformanceProbe.RegisteredBytes();
            using (PathRig rig = new(uSegments, vSegments, set))
            {
                long gpuBytes = PerformanceProbe.RegisteredBytes() - bytesBefore;
                for (int i = 0; i < 10; i++)
                    rig.Update(i);
                rig.Synchronise();

                long allocated = PerformanceProbe.SteadyAllocation(() =>
                {
                    for (int i = 0; i < PerformanceProbe.DefaultUpdates; i++)
                        rig.Update(10 + i);
                });
                Vector3[] live = rig.Pipeline.Paths.ReadLivePositionsOnce();

                int dispatches = rig.Pipeline.CoreDispatchCount + rig.DeformerCount;
                int depth = rig.Pipeline.Paths.Data.DepthRanges.Length;
                int surface = rig.Pipeline.SurfaceDispatchCount(rig.VertexDeformers);
                string report =
                    $"torus knot {uSegments} x {vSegments}, {set}: {rig.Resource.Layout.VertexCount} vertices, " +
                    $"{rig.Pipeline.Paths.Data.Positions.Length} path samples; {dispatches} dispatches " +
                    $"({rig.DeformerCount} deformers); GPU {gpuBytes / 1024.0:F0} KiB (budget {gpuBudget / 1024.0:F0}); " +
                    $"{allocated} B allocated over {PerformanceProbe.DefaultUpdates} updates";
                PerformanceProbe.Report(report);

                Assert.That(live.All(p => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z)), Is.True);
                Assert.That(allocated, Is.Zero, "Steady-state updates must not allocate.");
                // Clear, one resolve per depth, the surface stage, one per deformer.
                Assert.That(dispatches, Is.EqualTo(1 + depth + surface + rig.DeformerCount), report);
                Assert.That(gpuBytes, Is.LessThanOrEqualTo(gpuBudget), report);
            }
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffersBefore), "Every buffer is released.");
        }

        /// <summary>Wall-clock budget of one update of a single path with its deformers.</summary>
        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCaseSource(nameof(TimedPaths))]
        public void PathMeetsTimeBudget(int uSegments, int vSegments, DeformerSet set, double budget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using PathRig rig = new(uSegments, vSegments, set);
            PerformanceProbe.Timing update = PerformanceProbe.Updates(rig.Update, rig.Synchronise);
            string report = PerformanceProbe.Report(
                $"torus knot {uSegments} x {vSegments}, {set}: {rig.Resource.Layout.VertexCount} vertices, " +
                $"{rig.DeformerCount} deformers; update {update} (budget {budget})");
            Assert.That(update.Median, Is.LessThanOrEqualTo(budget), report);
        }

        private static ParametricGeometrySettings Settings(ParametricGeometryType type, bool largest)
        {
            ParametricGeometrySettings settings = ParametricGeometrySettings.Default;
            if (largest)
            {
                settings.uSegments = LargestU;
                settings.vSegments = LargestV;
            }
            return settings;
        }

        /// <summary>A parametric generator on the GPU: build, upload, topology, attributes, validation, readback.</summary>
        private sealed class ParametricRig : IDisposable
        {
            private readonly ParametricGeometryGenerator _generator;

            public ParametricRig(ParametricGeometryType type, ParametricGeometrySettings settings)
            {
                Describe = $"{settings.uSegments} x {settings.vSegments}";
                _generator = new ParametricGeometryGenerator(type, settings);
                try
                {
                    Resource = new GeometryResource(_generator.Plan());
                    using GeometryCommandScheduler scheduler = new($"Parametric Performance {type}");
                    scheduler.Record(command =>
                    {
                        _generator.Record(command, Resource);
                        new TopologyBuilder().Record(command, Resource);
                        new AttributeProcessor().Record(command, Resource);
                        new GeometryValidator().Record(command, Resource);
                    });
                    scheduler.ExecuteOnce();
                    uint[] failure = new uint[1];
                    Resource.Topology.Scratch.Failure.GetData(failure);
                    if (failure[0] != 0)
                        throw new GeometryGenerationException($"The topology builder failed for {type}.");
                    ValidationResult[] validation = new ValidationResult[1];
                    Resource.ValidationResult.GetData(validation);
                    Validation = validation[0];
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            public string Describe { get; }
            public GeometryResource Resource { get; }
            public ValidationResult Validation { get; }
            public ParametricGeometryGenerator Generator => _generator;

            public void Dispose()
            {
                Resource?.Dispose();
                _generator.Dispose();
            }
        }

        /// <summary>A torus-knot tube with its path pipeline and a set of deformers.</summary>
        private sealed class PathRig : IDisposable
        {
            private readonly ParametricRig _geometry;
            private readonly List<IPathDeformer> _pathDeformers = new();
            private readonly List<IVertexDeformer> _vertexDeformers = new();

            public PathRig(int uSegments, int vSegments, DeformerSet set)
            {
                ParametricGeometrySettings settings = ParametricGeometrySettings.Default;
                settings.uSegments = uSegments;
                settings.vSegments = vSegments;
                _geometry = new ParametricRig(ParametricGeometryType.TorusKnotTube, settings);
                try
                {
                    Pipeline = new PathDeformationPipeline(Resource, _geometry.Generator.CreatePathGeometryData());
                    Pipeline.Paths.ReadLivePositionsOnce();
                }
                catch
                {
                    Dispose();
                    throw;
                }
                switch (set)
                {
                    case DeformerSet.Phase5:
                        _pathDeformers.Add(new PathBendOperation { Axis = Vector3.up, AngleRadians = 0.6f });
                        _pathDeformers.Add(new PathWaveOperation
                            { Dynamic = true, Direction = Vector3.up, Amplitude = 2f, Frequency = 2f, Speed = 1f });
                        _vertexDeformers.Add(new VertexNormalOffsetOperation { Amplitude = 0.02f, Frequency = 4f, Speed = 1f });
                        break;
                    case DeformerSet.Every:
                        _pathDeformers.Add(new PathOffsetOperation { Offset = new Vector3(0f, 0.1f, 0f) });
                        _pathDeformers.Add(new PathBendOperation { Axis = Vector3.up, AngleRadians = 0.6f });
                        _pathDeformers.Add(new PathTwistOperation { AngleRadians = 0.8f });
                        _pathDeformers.Add(new PathWaveOperation
                            { Direction = Vector3.up, Amplitude = 0.05f, Frequency = 2f, Speed = 1f });
                        _pathDeformers.Add(new PathNoiseOperation { Amplitude = 0.05f, Speed = 0.5f, Seed = 37 });
                        _pathDeformers.Add(new PathTurbulenceOperation { Amplitude = 0.1f, Speed = 0.35f });
                        _pathDeformers.Add(new PathAttractorOperation { Target = new Vector3(2f, 1f, 0f), Strength = 0.3f });
                        _vertexDeformers.Add(new VertexNormalOffsetOperation { Amplitude = 0.02f, Frequency = 4f, Speed = 1f });
                        break;
                }
            }

            public GeometryResource Resource => _geometry.Resource;
            public PathDeformationPipeline Pipeline { get; }
            public int DeformerCount => _pathDeformers.Count + _vertexDeformers.Count;
            public bool VertexDeformers => _vertexDeformers.Count > 0;

            public void Update(int frame) =>
                Pipeline.Execute(_pathDeformers, _vertexDeformers, 1f / 60f, frame / 60f);

            /// <summary>One synchronous readback: waits for every queued update.</summary>
            public void Synchronise() => Pipeline.Paths.ReadLivePositionsOnce();

            public void Dispose()
            {
                Pipeline?.Dispose();
                _geometry.Dispose();
            }
        }
    }
}
