using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Budgets of the tree presets (Docs/ReactiveGeometry/Design.md section 13), in two kinds:
    /// structural budgets (allocation, dispatches, GPU memory, release) in the regression run,
    /// and time budgets in the explicit performance category, measured with
    /// <see cref="PerformanceProbe"/>.
    /// </summary>
    public sealed class BranchPerformanceTests
    {
        private const int DeformerDispatches = 4;

        /// <summary>GPU bytes per preset: twice the measurement of Phase 7 M1.</summary>
        private static IEnumerable<TestCaseData> StructuralPresets()
        {
            yield return new TestCaseData(BranchTreePresets.Small, 2.5 * Mebibyte).SetName("SmallStructure");
            yield return new TestCaseData(BranchTreePresets.Medium, 9.0 * Mebibyte).SetName("MediumStructure");
            yield return new TestCaseData(BranchTreePresets.Large, 17.0 * Mebibyte).SetName("LargeStructure");
        }

        /// <summary>
        /// Generation and update milliseconds per preset: twice the median, rounded up to two
        /// significant figures (Design section 13). Update from Phase 7 M1; generation from Phase 7
        /// M3, after the junction remesher's fixes (M1: Small 210, Medium 1700, Large 1400).
        /// </summary>
        private static IEnumerable<TestCaseData> TimedPresets()
        {
            yield return new TestCaseData(BranchTreePresets.Small, 220.0, 0.37).SetName("SmallTime");
            yield return new TestCaseData(BranchTreePresets.Medium, 2300.0, 0.43).SetName("MediumTime");
            yield return new TestCaseData(BranchTreePresets.Large, 2100.0, 0.71).SetName("LargeTime");
        }

        private const double Mebibyte = 1024.0 * 1024.0;

        [OneTimeSetUp]
        public void WarmUp()
        {
            // First use loads kernels and JIT-compiles the generators; keep it out of the budgets.
            if (!SystemInfo.supportsComputeShaders) return;
            using TreeRig rig = new(BranchTreePresets.Small);
            rig.Update(0);
            rig.Synchronise();
        }

        private static IEnumerable<TestCaseData> PresetSettings()
        {
            yield return new TestCaseData(BranchTreePresets.Small).SetName("SmallMeshesForEverySeed");
            yield return new TestCaseData(BranchTreePresets.Medium).SetName("MediumMeshesForEverySeed");
            yield return new TestCaseData(BranchTreePresets.Large).SetName("LargeMeshesForEverySeed");
            yield return new TestCaseData(BranchGenerationSettings.Default).SetName("DefaultMeshesForEverySeed");
        }

        /// <summary>A supported preset must not depend on a lucky seed.</summary>
        [TestCaseSource(nameof(PresetSettings))]
        public void PresetMeshes(BranchGenerationSettings settings)
        {
            List<string> failures = new();
            for (int seed = 1; seed <= 30; seed++)
            {
                settings.seed = seed * 7919;
                try
                {
                    using BranchGeometryGenerator generator = new(
                        new TreeBranchGenerator().Plan(settings), settings.meshCellSize);
                    // The structural limits of BranchMeshQualityTests hold for every seed.
                    BranchMeshMetrics metrics = BranchMeshMetrics.Measure(generator, settings.meshCellSize);
                    if (metrics.WorstQuality <= BranchMeshQualityTests.WorstQuality)
                        failures.Add($"seed {settings.seed}: worst quality {metrics.WorstQuality:F4} at {metrics.WorstQualityAt}");
                    if (metrics.MinimumArea <= BranchMeshQualityTests.MinimumTriangleArea)
                        failures.Add($"seed {settings.seed}: smallest area {metrics.MinimumArea:G3} of a cell at {metrics.MinimumAreaAt}");
                }
                catch (GeometryGenerationException exception)
                {
                    failures.Add($"seed {settings.seed}: {exception.Message}");
                }
            }
            Assert.That(failures, Is.Empty);
        }

        /// <summary>
        /// What does not depend on how busy the machine is: no allocation in steady state,
        /// dispatches that grow with depth and deformers only, GPU memory, and release.
        /// </summary>
        [TestCaseSource(nameof(StructuralPresets))]
        public void PresetMeetsStructuralBudget(BranchGenerationSettings settings, double gpuBudget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            int buffersBefore = GpuBufferRegistry.Count;
            long bytesBefore = PerformanceProbe.RegisteredBytes();
            using (TreeRig rig = new(settings))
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

                int dispatches = rig.Pipeline.CoreDispatchCount + DeformerDispatches;
                int depth = rig.Pipeline.Paths.Data.MaximumDepth;
                string report =
                    $"{rig.Plan.BranchCount} branches, {rig.Plan.SampleCount} path samples, " +
                    $"{rig.Resource.Layout.VertexCount} vertices, {rig.Resource.Layout.PrimitiveCount} triangles, " +
                    $"depth {depth}; {dispatches} dispatches; GPU {gpuBytes / 1024.0:F0} KiB " +
                    $"(budget {gpuBudget / 1024.0:F0}); {allocated} B allocated over {PerformanceProbe.DefaultUpdates} updates";
                PerformanceProbe.Report(report);

                Assert.That(live.All(p => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z)), Is.True);
                Assert.That(allocated, Is.Zero, "Steady-state updates must not allocate.");
                // Clear, one resolve per depth, then skin, compose and publish (recomputed normals
                // with a vertex deformer).
                Assert.That(dispatches, Is.EqualTo(4 + depth + 1 + DeformerDispatches),
                    "Dispatches grow with depth and deformer count, never with branch count.");
                Assert.That(gpuBytes, Is.LessThanOrEqualTo(gpuBudget), report);
            }
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffersBefore), "Every buffer is released.");
        }

        /// <summary>
        /// Wall-clock budgets: generation (plan, mesh, upload, topology, attributes, validation,
        /// the path pipeline and one readback) and one update with four deformers.
        /// </summary>
        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCaseSource(nameof(TimedPresets))]
        public void PresetMeetsTimeBudget(BranchGenerationSettings settings, double generationBudget, double updateBudget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            PerformanceProbe.Timing mesh = PerformanceProbe.Once(() =>
            {
                using BranchGeometryGenerator generator = new(new TreeBranchGenerator().Plan(settings), settings.meshCellSize);
            });
            PerformanceProbe.Timing generation = PerformanceProbe.Once(() =>
            {
                using TreeRig rig = new(settings);
            });
            PerformanceProbe.Timing update;
            int vertices;
            using (TreeRig rig = new(settings))
            {
                vertices = rig.Resource.Layout.VertexCount;
                update = PerformanceProbe.Updates(rig.Update, rig.Synchronise);
            }
            string report = PerformanceProbe.Report(
                $"{vertices} vertices; plan and mesh {mesh}; generation {generation} (budget {generationBudget}); " +
                $"update {update} (budget {updateBudget})");
            Assert.That(generation.Median, Is.LessThanOrEqualTo(generationBudget), report);
            Assert.That(update.Median, Is.LessThanOrEqualTo(updateBudget), report);
        }

        /// <summary>A generated tree on the GPU with its path pipeline and four deformers.</summary>
        private sealed class TreeRig : IDisposable
        {
            private readonly GeometryCommandScheduler _scheduler;
            private readonly BranchGeometryGenerator _generator;
            private readonly List<IPathDeformer> _pathDeformers = new()
            {
                new PathTurbulenceOperation { Amplitude = 0.25f, Direction = Vector3.right, Frequency = 2.5f, Speed = 0.35f },
                new PathAttractorOperation { Target = new Vector3(2f, 3f, 1f), Strength = 0.35f, Power = 1f },
                new PathWaveOperation { Amplitude = 0.05f, Frequency = 2f, Speed = 1f, Direction = Vector3.up }
            };
            private readonly List<IVertexDeformer> _vertexDeformers = new()
            {
                new VertexNormalOffsetOperation { Amplitude = 0.01f, Frequency = 1f, Speed = 1f }
            };

            public TreeRig(BranchGenerationSettings settings)
            {
                Plan = new TreeBranchGenerator().Plan(settings);
                _generator = new BranchGeometryGenerator(Plan, settings.meshCellSize);
                Resource = new GeometryResource(_generator.Plan());
                _scheduler = new GeometryCommandScheduler("Branch Performance");
                try
                {
                    _scheduler.Record(command =>
                    {
                        _generator.Record(command, Resource);
                        new TopologyBuilder().Record(command, Resource);
                        new AttributeProcessor().Record(command, Resource);
                        new GeometryValidator().Record(command, Resource);
                    });
                    _scheduler.ExecuteOnce();
                    BranchTreeGeneratorSettings host = new(settings);
                    Pipeline = new PathDeformationPipeline(
                        Resource, _generator.CreatePathSkinning(PathFlags.Inextensible), host.PathDeformationSettings);
                    Pipeline.Paths.ReadLivePositionsOnce();
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            public BranchGraphPlan Plan { get; }
            public GeometryResource Resource { get; }
            public PathDeformationPipeline Pipeline { get; }

            public void Update(int frame) =>
                Pipeline.Execute(_pathDeformers, _vertexDeformers, 1f / 60f, frame / 60f);

            /// <summary>One synchronous readback: waits for every queued update.</summary>
            public void Synchronise() => Pipeline.Paths.ReadLivePositionsOnce();

            public void Dispose()
            {
                Pipeline?.Dispose();
                _scheduler.Dispose();
                Resource.Dispose();
                _generator.Dispose();
            }
        }
    }
}
