using System;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The surface stage of the path pipeline (skin, vertex deformers, normals, publish)
    /// has four fused orders, chosen by the normal mode and by whether a vertex deformer
    /// runs. Each is compared here with the stage-by-stage order it was made from.
    /// </summary>
    public sealed class PathSurfaceStageTests
    {
        private const float Tolerance = 1e-5f;

        private static readonly object[] Orders =
        {
            new object[] { PathNormalMode.Recomputed, false },
            new object[] { PathNormalMode.Recomputed, true },
            new object[] { PathNormalMode.Skinned, false },
            new object[] { PathNormalMode.Skinned, true }
        };

        [TestCaseSource(nameof(Orders))]
        public void FusedOrder_PublishesWhatSeparateStagesDo(PathNormalMode normals, bool vertexDeformer)
        {
            using Context context = Context.Build();
            IPathDeformer[] paths = PathDeformers();
            IVertexDeformer[] vertices = VertexDeformers(vertexDeformer);

            Surface reference = context.Run(paths, vertices, PathNormalMode.Recomputed, separate: true);
            Surface fused = context.Run(paths, vertices, normals, separate: false);

            // What the deformed surface must be, whatever the normals.
            AssertClose(fused.FinalPositions, reference.FinalPositions, "final position");
            AssertClose(fused.PublishedPositions, reference.FinalPositions, "published position");
            AssertClose(fused.PublishedTangents, reference.PublishedTangents, "published tangent");
            // Recomputed normals are the reference's. Skinned normals are what the
            // reference's skin stage produced before anything else touched the surface.
            Vector3[] expectedNormals = normals == PathNormalMode.Recomputed
                ? reference.FinalNormals
                : reference.BaseNormals;
            AssertClose(fused.FinalNormals, expectedNormals, "final normal");
            AssertClose(fused.PublishedNormals, expectedNormals, "published normal");
            Assert.That(Moved(reference.FinalPositions, context.Generator.DebugPositions), Is.GreaterThan(0.05f),
                "The deformers must move the surface, or this compares rest with rest.");
        }

        [Test]
        public void Orders_CanChangeFromOneUpdateToTheNext()
        {
            using Context context = Context.Build();
            IPathDeformer[] paths = PathDeformers();
            Surface plain = context.Run(paths, VertexDeformers(false), PathNormalMode.Recomputed, separate: true);
            Surface offset = context.Run(paths, VertexDeformers(true), PathNormalMode.Recomputed, separate: true);
            Assert.That(Moved(offset.FinalPositions, plain.FinalPositions), Is.GreaterThan(0.01f));

            // Each order leaves some buffers unwritten; none may rely on what another left.
            foreach (PathNormalMode normals in new[] { PathNormalMode.Skinned, PathNormalMode.Recomputed })
            {
                foreach (bool deforming in new[] { true, false, true, false })
                {
                    Surface now = context.Run(paths, VertexDeformers(deforming), normals, separate: false);
                    AssertClose(now.PublishedPositions, (deforming ? offset : plain).FinalPositions,
                        $"{normals}, vertex deformer {deforming}");
                    Vector3[] expectedNormals = normals == PathNormalMode.Skinned
                        ? plain.BaseNormals
                        : (deforming ? offset : plain).FinalNormals;
                    AssertClose(now.PublishedNormals, expectedNormals, $"{normals}, vertex deformer {deforming}");
                }
            }
        }

        [Test]
        public void SkinnedNormals_AtRest_AreTheGeometrysOwn()
        {
            using Context context = Context.Build();
            Surface rest = context.Run(
                Array.Empty<IPathDeformer>(), VertexDeformers(false), PathNormalMode.Skinned, separate: false);

            AssertClose(rest.PublishedPositions, context.Generator.DebugPositions, "rest position", 5e-4f);
            AssertClose(rest.PublishedNormals, context.Generator.DebugNormals, "rest normal", 5e-4f);
        }

        [Test]
        public void SkinnedNormals_DoNotSeeVertexDeformers_AndRecomputedOnesDo()
        {
            using Context context = Context.Build();
            IPathDeformer[] paths = PathDeformers();
            // An offset along the normal that varies along the tube tilts the surface.
            IVertexDeformer[] ripple =
            {
                new VertexNormalOffsetOperation { Amplitude = 0.05f, Frequency = 9f, Speed = 0f, Phase = 0.3f }
            };

            Surface skinnedPlain = context.Run(paths, VertexDeformers(false), PathNormalMode.Skinned, false);
            Surface skinnedRippled = context.Run(paths, ripple, PathNormalMode.Skinned, false);
            Surface recomputedPlain = context.Run(paths, VertexDeformers(false), PathNormalMode.Recomputed, false);
            Surface recomputedRippled = context.Run(paths, ripple, PathNormalMode.Recomputed, false);

            Assert.That(Moved(skinnedRippled.PublishedPositions, skinnedPlain.PublishedPositions), Is.GreaterThan(0.01f));
            AssertClose(skinnedRippled.PublishedNormals, skinnedPlain.PublishedNormals, "skinned normal");
            Assert.That(Moved(recomputedRippled.PublishedNormals, recomputedPlain.PublishedNormals), Is.GreaterThan(0.01f));
        }

        [Test]
        public void DispatchCount_FollowsTheOrder()
        {
            using Context context = Context.Build();
            PathDeformationPipeline pipeline = context.Pipeline;
            int resolve = 1 + pipeline.Paths.Data.DepthRanges.Length;
            (PathNormalMode normals, bool deforming, bool separate, int surface)[] cases =
            {
                (PathNormalMode.Recomputed, true, true, 5),
                (PathNormalMode.Skinned, false, true, 5),
                (PathNormalMode.Recomputed, true, false, 3),
                (PathNormalMode.Recomputed, false, false, 2),
                (PathNormalMode.Skinned, true, false, 2),
                (PathNormalMode.Skinned, false, false, 1)
            };
            foreach ((PathNormalMode normals, bool deforming, bool separate, int surface) in cases)
            {
                context.Run(PathDeformers(), VertexDeformers(deforming), normals, separate);
                Assert.That(pipeline.SurfaceDispatchCount(deforming), Is.EqualTo(surface), $"{normals} {deforming} {separate}");
                Assert.That(pipeline.CoreDispatchCount, Is.EqualTo(resolve + surface), $"{normals} {deforming} {separate}");
            }

            // A disabled vertex deformer is no vertex deformer.
            IVertexDeformer[] disabled = { new VertexNormalOffsetOperation { Amplitude = 0.1f, Enabled = false } };
            context.Run(PathDeformers(), disabled, PathNormalMode.Skinned, false);
            Assert.That(pipeline.CoreDispatchCount, Is.EqualTo(resolve + 1));
        }

        [Test]
        public void Settings_KeepTheNormalMode()
        {
            PathDeformationSettings settings = PathDeformationSettings.Default;
            Assert.That(settings.normals, Is.EqualTo(PathNormalMode.Recomputed), "Existing assets must not change.");
            settings.normals = PathNormalMode.Skinned;
            Assert.That(PathDeformationSettings.Validate(settings).normals, Is.EqualTo(PathNormalMode.Skinned));
        }

        [Test]
        public void FusedUpdates_DoNotAllocate()
        {
            using Context context = Context.Build();
            IPathDeformer[] paths = PathDeformers();
            foreach (PathNormalMode normals in new[] { PathNormalMode.Recomputed, PathNormalMode.Skinned })
            {
                foreach (bool deforming in new[] { false, true })
                {
                    IVertexDeformer[] vertices = VertexDeformers(deforming);
                    PathDeformationSettings settings = context.Pipeline.Settings;
                    settings.normals = normals;
                    context.Pipeline.Settings = settings;
                    for (int warm = 0; warm < 4; warm++)
                        context.Pipeline.Execute(paths, vertices, 1f / 60f, warm / 60f);
                    long allocated = PerformanceProbe.SteadyAllocation(() =>
                    {
                        for (int update = 0; update < 32; update++)
                            context.Pipeline.Execute(paths, vertices, 1f / 60f, update / 60f);
                    });
                    Assert.That(allocated, Is.Zero, $"{normals} {deforming}");
                }
            }
        }

        private static IPathDeformer[] PathDeformers() => new IPathDeformer[]
        {
            new PathOffsetOperation { Offset = new Vector3(0.1f, 0.25f, -0.05f) },
            new PathWaveOperation
            {
                Direction = new Vector3(0.3f, 1f, 0.2f).normalized, Amplitude = 0.12f, Frequency = 3f, Speed = 0f,
                Phase = 0.4f
            }
        };

        private static IVertexDeformer[] VertexDeformers(bool enabled) => enabled
            ? new IVertexDeformer[]
            {
                new VertexNormalOffsetOperation { Amplitude = 0.04f, Frequency = 0f, Speed = 0f, Phase = 0.5f * Mathf.PI }
            }
            : Array.Empty<IVertexDeformer>();

        private static float Moved(Vector3[] values, Vector3[] from)
        {
            float largest = 0f;
            for (int index = 0; index < values.Length; index++)
                largest = Mathf.Max(largest, Vector3.Distance(values[index], from[index]));
            return largest;
        }

        private static void AssertClose(Vector3[] actual, Vector3[] expected, string what, float tolerance = Tolerance)
        {
            Assert.That(actual.Length, Is.EqualTo(expected.Length), what);
            for (int index = 0; index < actual.Length; index++)
            {
                if (Vector3.Distance(actual[index], expected[index]) > tolerance)
                    Assert.Fail($"{what} of vertex {index}: {actual[index]:F6}, expected {expected[index]:F6}");
            }
        }

        /// <summary>Everything one update leaves behind, read back.</summary>
        private sealed class Surface
        {
            public Vector3[] FinalPositions;
            public Vector3[] FinalNormals;
            public Vector3[] BaseNormals;
            public Vector3[] PublishedPositions;
            public Vector3[] PublishedNormals;
            public Vector3[] PublishedTangents;
        }

        private sealed class Context : IDisposable
        {
            public ParametricGeometryGenerator Generator { get; private set; }
            public GeometryResource Resource { get; private set; }
            public PathDeformationPipeline Pipeline { get; private set; }

            public static Context Build()
            {
                Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
                Context context = new();
                try
                {
                    ParametricGeometrySettings settings = ParametricGeometrySettings.Default;
                    settings.uSegments = 24;
                    settings.vSegments = 10;
                    context.Generator = new ParametricGeometryGenerator(ParametricGeometryType.HelixTube, settings);
                    context.Resource = new GeometryResource(context.Generator.Plan());
                    using GeometryCommandScheduler scheduler = new("Path Surface Stage Test");
                    scheduler.Record(command =>
                    {
                        context.Generator.Record(command, context.Resource);
                        new TopologyBuilder().Record(command, context.Resource);
                        new AttributeProcessor().Record(command, context.Resource);
                    });
                    scheduler.ExecuteOnce();
                    context.Pipeline = new PathDeformationPipeline(
                        context.Resource, context.Generator.CreatePathGeometryData());
                    return context;
                }
                catch
                {
                    context.Dispose();
                    throw;
                }
            }

            public Surface Run(
                IPathDeformer[] paths, IVertexDeformer[] vertices, PathNormalMode normals, bool separate)
            {
                PathDeformationSettings settings = Pipeline.Settings;
                settings.normals = normals;
                Pipeline.Settings = settings;
                Pipeline.SeparateStages = separate;
                Pipeline.Execute(paths, vertices, 0f, 0f);

                int count = Resource.Layout.VertexCount;
                Surface surface = new()
                {
                    FinalPositions = Read(Pipeline.Buffers.FinalPositions),
                    FinalNormals = Read(Pipeline.Buffers.FinalNormals),
                    BaseNormals = Read(Pipeline.Buffers.BaseNormals),
                    PublishedPositions = new Vector3[count],
                    PublishedNormals = new Vector3[count],
                    PublishedTangents = new Vector3[count]
                };
                // Stream 0: position, normal. Stream 1: tangent (four floats), uv.
                float[] dynamic = new float[count * 6];
                Resource.Live.DynamicVertices.GetData(dynamic);
                float[] fixedStream = new float[count * 6];
                Resource.StaticVertices.GetData(fixedStream);
                for (int vertex = 0; vertex < count; vertex++)
                {
                    int at = vertex * 6;
                    surface.PublishedPositions[vertex] = new Vector3(dynamic[at], dynamic[at + 1], dynamic[at + 2]);
                    surface.PublishedNormals[vertex] = new Vector3(dynamic[at + 3], dynamic[at + 4], dynamic[at + 5]);
                    surface.PublishedTangents[vertex] =
                        new Vector3(fixedStream[at], fixedStream[at + 1], fixedStream[at + 2]);
                }
                return surface;
            }

            private static Vector3[] Read(GraphicsBuffer buffer)
            {
                Vector3[] values = new Vector3[buffer.count];
                buffer.GetData(values);
                return values;
            }

            public void Dispose()
            {
                Pipeline?.Dispose();
                Resource?.Dispose();
                Generator?.Dispose();
            }
        }
    }
}
