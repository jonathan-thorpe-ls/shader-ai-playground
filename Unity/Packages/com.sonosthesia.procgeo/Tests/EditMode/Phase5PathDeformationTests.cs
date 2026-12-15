using System;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    public sealed class Phase5PathDeformationTests
    {
        [Test]
        public void IdentityPathSkinningReproducesRestGeometry()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using PathTestContext context = PathTestContext.Build();
            context.Pipeline.Reset();

            Vector3[] positions = Read<Vector3>(context.Pipeline.Buffers.FinalPositions);
            for (int i = 0; i < positions.Length; i++)
            {
                Assert.That(
                    Vector3.Distance(positions[i], context.Generator.DebugPositions[i]),
                    Is.LessThan(0.0005f),
                    $"Vertex {i}");
            }
        }

        [Test]
        public void PathOffsetPreservesEveryBaseRingRadius()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using PathTestContext context = PathTestContext.Build();
            context.Pipeline.Record(
                new IPathDeformer[] { TestPathOffset(Vector3.up * 0.4f) },
                Array.Empty<IVertexDeformer>(),
                0f,
                0f);

            Vector3[] path = Read<Vector3>(context.Pipeline.Paths.LivePositions);
            Vector3[] positions = Read<Vector3>(context.Pipeline.Buffers.FinalPositions);
            PathGeometryData data = context.Generator.CreatePathGeometryData();
            for (int i = 0; i < positions.Length; i++)
            {
                int pathIndex = (int)data.VertexPathIndices[i];
                float radius = Vector3.Distance(positions[i], path[pathIndex]);
                Assert.That(
                    radius,
                    Is.EqualTo(data.CrossSectionPositions[i].magnitude).Within(0.001f),
                    $"Vertex {i}");
            }
            Assert.That(
                Vector3.Distance(
                    path[0], data.Positions[0] + Vector3.up * 0.4f),
                Is.LessThan(0.001f));
        }

        [Test]
        public void VertexDeformerFollowsPathSkinnedNormal()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using PathTestContext context = PathTestContext.Build();
            context.Pipeline.Record(
                new IPathDeformer[] { TestPathOffset(Vector3.one * 0.3f) },
                new IVertexDeformer[] { TestVertexNormalOffset(0.08f) },
                0f,
                0f);

            Vector3[] basePositions = Read<Vector3>(
                context.Pipeline.Buffers.BasePositions);
            Vector3[] baseNormals = Read<Vector3>(
                context.Pipeline.Buffers.BaseNormals);
            Vector3[] finalPositions = Read<Vector3>(
                context.Pipeline.Buffers.FinalPositions);
            for (int i = 0; i < basePositions.Length; i++)
            {
                Vector3 expected = baseNormals[i] * 0.08f;
                Assert.That(
                    Vector3.Distance(finalPositions[i] - basePositions[i], expected),
                    Is.LessThan(0.001f),
                    $"Vertex {i}");
            }
        }

        [Test]
        public void PathSpatialFalloffLimitsContributionToSourceRadius()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using PathTestContext context = PathTestContext.Build();
            PathGeometryData data = context.Generator.CreatePathGeometryData();
            context.Pipeline.Record(
                new IPathDeformer[]
                {
                    TestSpatialPathOffset(
                        Vector3.up * 0.2f, data.Positions[0], 0.01f)
                },
                Array.Empty<IVertexDeformer>(),
                0f,
                0f);

            Vector3[] path = Read<Vector3>(context.Pipeline.Paths.LivePositions);
            Assert.That(
                Vector3.Distance(
                    path[0], data.Positions[0] + Vector3.up * 0.2f),
                Is.LessThan(0.001f));
            Assert.That(
                Vector3.Distance(path[path.Length / 2],
                    data.Positions[path.Length / 2]),
                Is.LessThan(0.001f));
        }

        [Test]
        public void ClosedPathWaveHasContinuousSeamAdjacentToFirstSample()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using PathTestContext context = PathTestContext.Build();
            context.Pipeline.Record(
                new IPathDeformer[]
                {
                    TestPathWave(Vector3.up, 0.1f, 2f, 0f)
                },
                Array.Empty<IVertexDeformer>(),
                0f,
                0f);

            Vector3[] rest = context.Generator.CreatePathGeometryData().Positions;
            Vector3[] live = Read<Vector3>(context.Pipeline.Paths.LivePositions);
            float leftSeam = Vector3.Distance(
                live[live.Length - 1] - rest[rest.Length - 1],
                live[0] - rest[0]);
            float typicalStep = Vector3.Distance(
                live[0] - rest[0],
                live[1] - rest[1]);
            Assert.That(
                leftSeam,
                Is.LessThanOrEqualTo(typicalStep * 1.25f),
                "The closing contribution must be no less continuous than an interior step.");
        }

        [Test]
        public void ClosedPathNoiseIsFiniteDeterministicAndSeamless()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using PathTestContext context = PathTestContext.Build();
            PathNoiseOperation noise = TestPathNoise(3f, 0.2f);
            context.Pipeline.Record(
                new IPathDeformer[] { noise },
                Array.Empty<IVertexDeformer>(),
                0f,
                1f);
            Vector3[] first = Read<Vector3>(
                context.Pipeline.Buffers.PathContributions);
            Vector3[] rest = context.Generator.CreatePathGeometryData().Positions;

            Assert.That(Array.TrueForAll(first, IsFinite), Is.True);
            context.Pipeline.Record(
                new IPathDeformer[] { noise },
                Array.Empty<IVertexDeformer>(),
                0f,
                1f);
            Vector3[] second = Read<Vector3>(
                context.Pipeline.Buffers.PathContributions);
            for (int i = 0; i < first.Length; i++)
                Assert.That(Vector3.Distance(first[i], second[i]),
                    Is.LessThan(0.0001f));

            float seam = Vector3.Distance(first[^1], first[0]);
            float[] interiorSteps = new float[first.Length - 1];
            for (int i = 0; i < interiorSteps.Length; i++)
                interiorSteps[i] = Vector3.Distance(first[i], first[i + 1]);
            Array.Sort(interiorSteps);
            float medianStep = interiorSteps[interiorSteps.Length / 2];
            Assert.That(
                seam,
                Is.LessThanOrEqualTo(medianStep * 3f + 0.002f),
                "Value noise must wrap continuously around the closed path.");
        }

        [Test]
        public void DynamicPathModeRemainsFiniteAndReturnsBaseRingRadius()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using PathTestContext context = PathTestContext.Build();
            PathWaveOperation force = TestDynamicPathForce(80f);
            for (int step = 0; step < 8; step++)
                context.Pipeline.Record(
                    new IPathDeformer[] { force },
                    Array.Empty<IVertexDeformer>(),
                    1f / 60f,
                    step / 60f);

            Vector3[] path = Read<Vector3>(context.Pipeline.Paths.LivePositions);
            Vector3[] positions = Read<Vector3>(
                context.Pipeline.Buffers.FinalPositions);
            PathGeometryData data = context.Generator.CreatePathGeometryData();
            Assert.That(
                Array.TrueForAll(
                    path,
                    value => IsFinite(value)),
                Is.True);
            for (int i = 0; i < positions.Length; i++)
            {
                int pathIndex = (int)data.VertexPathIndices[i];
                Assert.That(
                    Vector3.Distance(positions[i], path[pathIndex]),
                    Is.EqualTo(data.CrossSectionPositions[i].magnitude).Within(0.0015f));
            }
        }

        [Test]
        public void PipelineLifecycleLeavesGpuRegistryUnchanged()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            int before = GpuBufferRegistry.Count;
            for (int iteration = 0; iteration < 3; iteration++)
            {
                using PathTestContext context = PathTestContext.Build();
                context.Pipeline.Reset();
            }
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(before));
        }

        [Test]
        public void NonTubeGeneratorCannotCreatePathBinding()
        {
            using ParametricGeometryGenerator generator = new(
                ParametricGeometryType.Plane,
                SmallSettings());
            Assert.Throws<InvalidOperationException>(
                () => generator.CreatePathGeometryData());
        }

        private static ParametricGeometrySettings SmallSettings()
        {
            ParametricGeometrySettings settings = ParametricGeometrySettings.Default;
            settings.uSegments = 16;
            settings.vSegments = 8;
            return settings;
        }

        private static T[] Read<T>(GraphicsBuffer buffer)
            where T : struct
        {
            T[] values = new T[buffer.count];
            buffer.GetData(values);
            return values;
        }

        private static bool IsFinite(Vector3 value) =>
            float.IsFinite(value.x) &&
            float.IsFinite(value.y) &&
            float.IsFinite(value.z);

        private static PathOffsetOperation TestPathOffset(Vector3 offset) =>
            new() { Offset = offset };

        private static PathOffsetOperation TestSpatialPathOffset(
            Vector3 offset, Vector3 center, float radius) =>
            new()
            {
                Offset = offset,
                Source = new SpatialSourceParameters
                {
                    enabled = true,
                    localCenter = center,
                    localForward = Vector3.forward,
                    innerRadius = 0f,
                    outerRadius = radius,
                    weight = 1f,
                    falloff = (SpatialFalloffMode)1
                }
            };

        private static PathWaveOperation TestPathWave(
            Vector3 direction, float amplitude, float frequency, float phase) =>
            new()
            {
                Direction = direction,
                Amplitude = amplitude,
                Frequency = frequency,
                Speed = 0f,
                Phase = phase
            };

        private static VertexNormalOffsetOperation TestVertexNormalOffset(float amplitude) =>
            new() { Amplitude = amplitude, Frequency = 0f, Speed = 0f, Phase = 0.5f * Mathf.PI };

        private static PathNoiseOperation TestPathNoise(float frequency, float amplitude) =>
            new()
            {
                Seed = 37,
                Octaves = 3,
                Frequency = frequency,
                Speed = 0.5f,
                Phase = 0.2f,
                Lacunarity = 2f,
                Gain = 0.5f,
                Amplitude = amplitude,
                Basis = new Vector3(0f, 1f, 0.35f)
            };

        // Constant force: zero frequency with a quarter-turn phase gives sin = 1 everywhere.
        private static PathWaveOperation TestDynamicPathForce(float amplitude) =>
            new()
            {
                Dynamic = true,
                Direction = Vector3.up,
                Amplitude = amplitude,
                Frequency = 0f,
                Speed = 0f,
                Phase = 0.5f * Mathf.PI
            };

        private sealed class PathTestContext : IDisposable
        {
            private PathTestContext(
                ParametricGeometryGenerator generator,
                GeometryResource resource,
                PathDeformationPipeline pipeline)
            {
                Generator = generator;
                Resource = resource;
                Pipeline = pipeline;
            }

            public ParametricGeometryGenerator Generator { get; }
            public GeometryResource Resource { get; }
            public PathDeformationPipeline Pipeline { get; }

            public static PathTestContext Build()
            {
                ParametricGeometryGenerator generator = null;
                GeometryResource resource = null;
                PathDeformationPipeline pipeline = null;
                try
                {
                    generator = new ParametricGeometryGenerator(
                        ParametricGeometryType.TorusKnotTube, SmallSettings());
                    resource = new GeometryResource(generator.Plan());
                    TopologyBuilder topology = new();
                    AttributeProcessor attributes = new();
                    using GeometryCommandScheduler scheduler = new(
                        "Phase5 Path Test Generation");
                    scheduler.Record(command =>
                    {
                        generator.Record(command, resource);
                        topology.Record(command, resource);
                        attributes.Record(command, resource);
                    });
                    scheduler.ExecuteOnce();
                    pipeline = new PathDeformationPipeline(
                        resource, generator.CreatePathGeometryData());
                    PathTestContext result = new(
                        generator, resource, pipeline);
                    generator = null;
                    resource = null;
                    pipeline = null;
                    return result;
                }
                finally
                {
                    pipeline?.Dispose();
                    resource?.Dispose();
                    generator?.Dispose();
                }
            }

            public void Dispose()
            {
                Pipeline.Dispose();
                Resource.Dispose();
                Generator.Dispose();
            }
        }
    }
}
