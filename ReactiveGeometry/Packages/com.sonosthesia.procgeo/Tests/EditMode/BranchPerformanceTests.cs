using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Phase 6 M7: measures each supported branch preset and fails when a published
    /// budget is exceeded. Budgets are in Docs/ReactiveGeometry/Phase6-BranchingGraphs.md.
    /// </summary>
    public sealed class BranchPerformanceTests
    {
        public readonly struct Budget
        {
            public readonly float GenerationMilliseconds;
            public readonly float UpdateMilliseconds;
            public readonly long GpuBytes;

            public Budget(float generationMilliseconds, float updateMilliseconds, long gpuBytes)
            {
                GenerationMilliseconds = generationMilliseconds;
                UpdateMilliseconds = updateMilliseconds;
                GpuBytes = gpuBytes;
            }
        }

        private const int MeasuredUpdates = 240;
        private const int DeformerDispatches = 4;

        private static IEnumerable<TestCaseData> Presets()
        {
            // Generation is a one-off; the update budget is 0.5 ms of a 16.7 ms frame.
            yield return new TestCaseData(BranchTreePresets.Small, new Budget(100f, 0.5f, 2L << 20)).SetName("Small");
            yield return new TestCaseData(BranchTreePresets.Medium, new Budget(200f, 0.5f, 4L << 20)).SetName("Medium");
            yield return new TestCaseData(BranchTreePresets.Large, new Budget(500f, 0.5f, 12L << 20)).SetName("Large");
        }

        [OneTimeSetUp]
        public void WarmUp()
        {
            // First use loads kernels and JIT-compiles the generators; keep it out of the budgets.
            if (!SystemInfo.supportsComputeShaders) return;
            BranchGenerationSettings settings = BranchTreePresets.Small;
            using BranchGeometryGenerator generator = new(new TreeBranchGenerator().Plan(settings), settings.meshCellSize);
            using GeometryResource resource = new(generator.Plan());
            using GeometryCommandScheduler scheduler = new("Branch Performance Warm-up");
            scheduler.Record(command =>
            {
                generator.Record(command, resource);
                new TopologyBuilder().Record(command, resource);
                new AttributeProcessor().Record(command, resource);
                new GeometryValidator().Record(command, resource);
            });
            scheduler.ExecuteOnce();
            using PathDeformationPipeline pipeline = new(
                resource, generator.CreatePathSkinning(PathFlags.Inextensible), PathDeformationSettings.Default);
            pipeline.Execute(
                new IPathDeformer[]
                {
                    new PathTurbulenceOperation(), new PathAttractorOperation(), new PathWaveOperation()
                },
                new IVertexDeformer[] { new VertexNormalOffsetOperation() },
                1f / 60f, 0f);
            pipeline.Paths.ReadLivePositionsOnce();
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
                }
                catch (GeometryGenerationException exception)
                {
                    failures.Add($"seed {settings.seed}: {exception.Message}");
                }
            }
            Assert.That(failures, Is.Empty);
        }

        [TestCaseSource(nameof(Presets))]
        public void PresetMeetsBudget(BranchGenerationSettings settings, Budget budget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            long bytesBefore = RegisteredBytes();
            int buffersBefore = GpuBufferRegistry.Count;

            Stopwatch generation = Stopwatch.StartNew();
            BranchGraphPlan plan = new TreeBranchGenerator().Plan(settings);
            BranchGeometryGenerator generator = new(plan, settings.meshCellSize);
            double meshMilliseconds = generation.Elapsed.TotalMilliseconds;
            GeometryResource resource = new(generator.Plan());
            PathDeformationPipeline pipeline = null;
            GeometryCommandScheduler scheduler = new("Branch Performance");
            try
            {
                scheduler.Record(command =>
                {
                    generator.Record(command, resource);
                    new TopologyBuilder().Record(command, resource);
                    new AttributeProcessor().Record(command, resource);
                    new GeometryValidator().Record(command, resource);
                });
                scheduler.ExecuteOnce();
                BranchTreeGeneratorSettings host = new(settings);
                pipeline = new PathDeformationPipeline(
                    resource, generator.CreatePathSkinning(PathFlags.Inextensible), host.PathDeformationSettings);
                pipeline.Paths.ReadLivePositionsOnce();
                double generationMilliseconds = generation.Elapsed.TotalMilliseconds;
                long gpuBytes = RegisteredBytes() - bytesBefore;

                List<IPathDeformer> pathDeformers = new()
                {
                    new PathTurbulenceOperation { Amplitude = 0.25f, Direction = Vector3.right, Frequency = 2.5f, Speed = 0.35f },
                    new PathAttractorOperation { Target = new Vector3(2f, 3f, 1f), Strength = 0.35f, Power = 1f },
                    new PathWaveOperation { Amplitude = 0.05f, Frequency = 2f, Speed = 1f, Direction = Vector3.up }
                };
                List<IVertexDeformer> vertexDeformers = new()
                {
                    new VertexNormalOffsetOperation { Amplitude = 0.01f, Frequency = 1f, Speed = 1f }
                };

                for (int i = 0; i < 10; i++)
                    pipeline.Execute(pathDeformers, vertexDeformers, 1f / 60f, i / 60f);
                pipeline.Paths.ReadLivePositionsOnce();

                long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
                Stopwatch update = Stopwatch.StartNew();
                for (int i = 0; i < MeasuredUpdates; i++)
                    pipeline.Execute(pathDeformers, vertexDeformers, 1f / 60f, (10 + i) / 60f);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
                // One synchronous readback waits for every queued update to finish on the GPU,
                // so the average covers CPU recording, submission and GPU execution.
                Vector3[] live = pipeline.Paths.ReadLivePositionsOnce();
                double updateMilliseconds = update.Elapsed.TotalMilliseconds / MeasuredUpdates;

                int dispatches = pipeline.CoreDispatchCount + DeformerDispatches;
                string report =
                    $"[M7] {TestContext.CurrentContext.Test.Name}: {plan.BranchCount} branches, " +
                    $"{plan.SampleCount} path samples, {resource.Layout.VertexCount} vertices, " +
                    $"{resource.Layout.PrimitiveCount} triangles, depth {pipeline.Paths.Data.MaximumDepth}; " +
                    $"mesh {meshMilliseconds:F1} ms, generation {generationMilliseconds:F1} ms; " +
                    $"update {updateMilliseconds:F3} ms over {MeasuredUpdates}; {dispatches} dispatches; " +
                    $"GPU {gpuBytes / 1024f:F0} KiB; {allocated} B allocated; " +
                    $"{SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType})";
                Debug.Log(report);
                TestContext.WriteLine(report);

                Assert.That(live.All(p => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z)), Is.True);
                Assert.That(allocated, Is.Zero, "Steady-state updates must not allocate.");
                // Clear, one resolve per depth, then skin, compose and publish (recomputed normals
                // with a vertex deformer).
                Assert.That(dispatches, Is.EqualTo(4 + pipeline.Paths.Data.MaximumDepth + 1 + DeformerDispatches),
                    "Dispatches grow with depth and deformer count, never with branch count.");
                Assert.That(generationMilliseconds, Is.LessThanOrEqualTo(budget.GenerationMilliseconds), report);
                Assert.That(updateMilliseconds, Is.LessThanOrEqualTo(budget.UpdateMilliseconds), report);
                Assert.That(gpuBytes, Is.LessThanOrEqualTo(budget.GpuBytes), report);
            }
            finally
            {
                pipeline?.Dispose();
                scheduler.Dispose();
                resource.Dispose();
                generator.Dispose();
            }
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffersBefore), "Every buffer is released.");
        }

        private static long RegisteredBytes() =>
            GpuBufferRegistry.Snapshot.Where(b => b.OwnsBuffer).Sum(b => b.Bytes);
    }
}
