using System;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Clips played as the pose of a path set: the CPU rule (<see cref="PathFrames.BuildPose"/>),
    /// the GPU stage that mirrors it, and how deformers and skinning build on the pose.
    /// The path set is a helix with a branch attached half way, so that every test
    /// covers an attached path as well as a root.
    /// </summary>
    public sealed class PathPoseTests
    {
        private const int Turn = 0;
        private const int Lean = 1;
        private const int BranchSamples = 4;

        private static readonly Quaternion TurnA = Quaternion.Euler(20f, 65f, -30f);
        private static readonly Vector3 MoveA = new(0.3f, -0.2f, 0.1f);
        private static readonly Quaternion TurnB = Quaternion.Euler(-70f, 10f, 45f);
        private static readonly Vector3 MoveB = new(-0.1f, 0.4f, 0.2f);

        // --- Clip data -----------------------------------------------------------

        [Test]
        public void ClipData_RejectsWhatCannotPlay()
        {
            Vector4[] two = new Vector4[6];
            Assert.Throws<ArgumentException>(() => new PathClipData(" ", 30f, 2, two, false));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PathClipData("a", 0f, 2, two, false));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PathClipData("a", 30f, 1, two, false));
            Assert.Throws<ArgumentException>(() => new PathClipData("a", 30f, 4, two, false));

            PathClipData clip = new("a", 30f, 2, two, true);
            Assert.That(clip.SampleCount, Is.EqualTo(3));
            Assert.That(clip.Duration, Is.EqualTo(1f / 30f).Within(1e-7f));

            Assert.Throws<ArgumentException>(() => new PathClipSetData(4, new[] { clip }), "Wrong sample count.");
            Assert.Throws<ArgumentException>(
                () => new PathClipSetData(3, new[] { clip, new PathClipData("a", 10f, 3, new Vector4[9], false) }),
                "Two clips with one name.");
            Vector4[] broken = new Vector4[6];
            broken[4].w = float.NaN;
            Assert.Throws<ArgumentException>(
                () => new PathClipSetData(3, new[] { new PathClipData("b", 30f, 2, broken, false) }));
            Assert.Throws<ArgumentException>(() => new PathClipSetData(3, Array.Empty<PathClipData>()));

            Vector4[] placed = new Vector4[6];
            placed[1] = new Vector4(1f, -2f, 3f, 9f);
            placed[5] = new Vector4(-4f, 5f, 0f, -9f);
            PathClipSetData set = new(3, new[] { clip, new PathClipData("b", 30f, 2, placed, false) });
            Assert.That(set.FrameTotal, Is.EqualTo(4));
            Assert.That(set.Find("b"), Is.EqualTo(1));
            Assert.That(set.Find("c"), Is.EqualTo(-1));
            Assert.That(set.SampleBounds.min, Is.EqualTo(new Vector3(-4f, -2f, 0f)), "Twists are not positions.");
            Assert.That(set.SampleBounds.max, Is.EqualTo(new Vector3(1f, 5f, 3f)));
        }

        // --- The CPU rule --------------------------------------------------------

        [Test]
        public void BuildPose_AtRest_IsTheRestFramesWithNoTwist()
        {
            PathSetData paths = TestPaths(HelixPath(12), out _);
            int count = paths.SampleCount;
            float[] twists = new float[count];
            Array.Fill(twists, 5f);
            Vector3[] tangents = new Vector3[count], normals = new Vector3[count], binormals = new Vector3[count];
            PathFrames.BuildPose(paths, paths.Positions, twists, tangents, normals, binormals, paths.Normals);

            for (int sample = 0; sample < count; sample++)
            {
                Assert.That(twists[sample], Is.EqualTo(0f).Within(1e-5f), $"twist {sample}");
                Assert.That(Vector3.Distance(tangents[sample], paths.Tangents[sample]), Is.LessThan(1e-5f), $"tangent {sample}");
                Assert.That(Vector3.Distance(normals[sample], paths.Normals[sample]), Is.LessThan(1e-5f), $"normal {sample}");
                Assert.That(Vector3.Distance(binormals[sample], paths.Binormals[sample]), Is.LessThan(1e-5f), $"binormal {sample}");
            }
        }

        [Test]
        public void BuildPose_SolvesTheTwistsOfARigidTurn()
        {
            PathSetData paths = TestPaths(HelixPath(12), out _);
            int count = paths.SampleCount;
            Vector3[] positions = new Vector3[count], targets = new Vector3[count];
            for (int sample = 0; sample < count; sample++)
            {
                positions[sample] = TurnA * paths.Positions[sample] + MoveA;
                targets[sample] = TurnA * paths.Normals[sample];
            }
            float[] twists = new float[count];
            Vector3[] tangents = new Vector3[count], normals = new Vector3[count], binormals = new Vector3[count];
            PathFrames.BuildPose(paths, positions, twists, tangents, normals, binormals, targets);

            float largest = 0f;
            for (int sample = 0; sample < count; sample++)
            {
                Assert.That(Vector3.Distance(tangents[sample], TurnA * paths.Tangents[sample]), Is.LessThan(1e-4f), $"tangent {sample}");
                Assert.That(Vector3.Distance(normals[sample], TurnA * paths.Normals[sample]), Is.LessThan(1e-4f), $"normal {sample}");
                Assert.That(Vector3.Distance(binormals[sample], TurnA * paths.Binormals[sample]), Is.LessThan(1e-4f), $"binormal {sample}");
                if (sample != 0)
                    largest = Mathf.Max(largest, Mathf.Abs(twists[sample]));
            }
            // Only the root's first sample has anything to make up: every other frame
            // is carried there by the one before it, or by the parent.
            Assert.That(Mathf.Abs(twists[0]), Is.GreaterThan(0.05f));
            Assert.That(largest, Is.LessThan(1e-4f));

            // The same twists, read back, give the same frames.
            Vector3[] again = new Vector3[count];
            PathFrames.BuildPose(paths, positions, twists, tangents, again, binormals);
            for (int sample = 0; sample < count; sample++)
                Assert.That(Vector3.Distance(again[sample], normals[sample]), Is.LessThan(1e-5f), $"sample {sample}");
        }

        [Test]
        public void BuildPose_ATwistTurnsTheRestOfThePathAndWhatIsAttachedThere()
        {
            PathSetData paths = TestPaths(HelixPath(12), out int attach);
            int count = paths.SampleCount;
            int trunk = count - BranchSamples;
            const float angle = 0.4f;
            int twisted = attach - 2;
            float[] twists = new float[count];
            twists[twisted] = angle;
            Vector3[] tangents = new Vector3[count], normals = new Vector3[count], binormals = new Vector3[count];
            PathFrames.BuildPose(paths, paths.Positions, twists, tangents, normals, binormals);

            for (int sample = 0; sample < trunk; sample++)
            {
                float measured = Mathf.Atan2(
                    Vector3.Dot(paths.Tangents[sample], Vector3.Cross(paths.Normals[sample], normals[sample])),
                    Vector3.Dot(paths.Normals[sample], normals[sample]));
                if (sample < twisted)
                    Assert.That(measured, Is.EqualTo(0f).Within(1e-5f), $"sample {sample}");
                else if (sample == twisted)
                    Assert.That(measured, Is.EqualTo(angle).Within(1e-4f), $"sample {sample}");
                else
                    // Carried on by projection, which keeps an angle only nearly.
                    Assert.That(measured, Is.EqualTo(angle).Within(0.1f), $"sample {sample}");
            }

            // The branch starts with its rest normal, carried by its parent's frame from
            // where that was at rest to where it is now.
            Vector3 rest = paths.Normals[trunk];
            Vector3 expectedStart =
                tangents[attach] * Vector3.Dot(rest, paths.Tangents[attach]) +
                normals[attach] * Vector3.Dot(rest, paths.Normals[attach]) +
                binormals[attach] * Vector3.Dot(rest, paths.Binormals[attach]);
            expectedStart -= tangents[trunk] * Vector3.Dot(expectedStart, tangents[trunk]);
            Assert.That(Vector3.Distance(normals[trunk], expectedStart.normalized), Is.LessThan(1e-4f));
            Assert.That(Vector3.Angle(normals[trunk], rest), Is.GreaterThan(5f), "The branch turned with the trunk.");
        }

        // --- The GPU stage -------------------------------------------------------

        [Test]
        public void PoseStage_BuildsTheFramesTheCpuRuleBuilds()
        {
            using PoseContext context = PoseContext.Build();
            PathSetData paths = context.Paths;
            int count = paths.SampleCount;
            Assert.That(context.Pipeline.Paths.PoseActive, Is.False, "Nothing plays until a layer is set.");

            Assert.That(context.Pose.AddLayer(Lean, 1f, 1f, loop: false), Is.True);
            context.Execute();
            Assert.That(context.Pipeline.Paths.PoseActive, Is.True);

            Vector3[] positions = new Vector3[count];
            float[] twists = new float[count];
            Vector4[] frame = context.Clips.Clips[Lean].Frames;
            for (int sample = 0; sample < count; sample++)
            {
                positions[sample] = frame[count + sample];
                twists[sample] = frame[count + sample].w;
            }
            Vector3[] tangents = new Vector3[count], normals = new Vector3[count], binormals = new Vector3[count];
            PathFrames.BuildPose(paths, positions, twists, tangents, normals, binormals);

            AssertClose(Read<Vector3>(context.Pipeline.Paths.PosePositions), positions, 1e-5f, "pose position");
            AssertClose(Read<Vector3>(context.Pipeline.Paths.PoseTangents), tangents, 1e-4f, "pose tangent");
            AssertClose(Read<Vector3>(context.Pipeline.Paths.PoseNormals), normals, 1e-4f, "pose normal");
            AssertClose(Read<Vector3>(context.Pipeline.Paths.PoseBinormals), binormals, 1e-4f, "pose binormal");
            float[] poseTwists = Read<float>(context.Pipeline.Paths.PoseTwists);
            for (int sample = 0; sample < count; sample++)
                Assert.That(poseTwists[sample], Is.EqualTo(twists[sample]).Within(1e-5f), $"twist {sample}");

            // With nothing deforming them, the live paths are the pose.
            AssertClose(Read<Vector3>(context.Pipeline.Paths.LivePositions), positions, 1e-5f, "live position");
            AssertClose(Read<Vector3>(context.Pipeline.Paths.LiveNormals), normals, 1e-4f, "live normal");
        }

        [Test]
        public void FirstSmallDeformation_KeepsThePosedFrames()
        {
            // The resolve stage copies the reference frames while nothing contributes
            // and rebuilds them from live positions as soon as something does. Posed,
            // the rebuild must arrive at the posed frames, twists included, or the
            // surface would jump whenever a deformer wakes up during a clip.
            using PoseContext context = PoseContext.Build();
            context.Pose.AddLayer(Lean, 1f, 1f, loop: false);
            context.Execute();
            Vector3[] normals = Read<Vector3>(context.Pipeline.Paths.LiveNormals);
            Vector3[] surface = Read<Vector3>(context.Pipeline.Buffers.FinalPositions);

            context.Pose.ClearLayers();
            context.Pose.AddLayer(Lean, 1f, 1f, loop: false);
            context.Execute(new PathOffsetOperation { Offset = new Vector3(1e-4f, 0f, 0f) });
            Vector3[] live = Read<Vector3>(context.Pipeline.Paths.LivePositions);
            Vector3[] pose = Read<Vector3>(context.Pipeline.Paths.PosePositions);
            Assert.That(Vector3.Distance(live[2], pose[2]), Is.GreaterThan(5e-5f),
                "The deformer must have reached the path, or this test proves nothing.");
            AssertClose(Read<Vector3>(context.Pipeline.Paths.LiveNormals), normals, 2e-3f, "live normal");
            AssertClose(Read<Vector3>(context.Pipeline.Buffers.FinalPositions), surface, 1e-3f, "surface point");
        }

        [Test]
        public void NoLayer_LeavesThePathsAtRest()
        {
            using PoseContext context = PoseContext.Build();
            context.Pose.AddLayer(Turn, 0.5f, 1f, loop: false);
            context.Execute();
            Vector3[] posed = Read<Vector3>(context.Pipeline.Buffers.FinalPositions);
            Assert.That(Vector3.Distance(posed[0], context.RestPositions[0]), Is.GreaterThan(0.05f));

            context.Pose.ClearLayers();
            context.Execute();
            Assert.That(context.Pipeline.Paths.PoseActive, Is.False);
            AssertClose(Read<Vector3>(context.Pipeline.Buffers.FinalPositions), context.RestPositions, 1e-5f, "point");
            AssertClose(Read<Vector3>(context.Pipeline.Paths.LivePositions), context.Paths.Positions, 1e-6f, "sample");

            // A layer without weight is no layer.
            Assert.That(context.Pose.AddLayer(Turn, 0.5f, 0f, loop: false), Is.False);
            Assert.That(context.Pose.Active, Is.False);
        }

        [Test]
        public void RigidClip_MovesTheSurfaceRigidly()
        {
            using PoseContext context = PoseContext.Build();
            // Frame 1 of the clip, half a second in at two frames a second.
            context.Pose.AddLayer(Turn, 0.5f, 1f, loop: false);
            context.Execute();

            Vector3[] expected = new Vector3[context.RestPositions.Length];
            for (int point = 0; point < expected.Length; point++)
                expected[point] = TurnA * context.RestPositions[point] + MoveA;
            AssertClose(Read<Vector3>(context.Pipeline.Buffers.FinalPositions), expected, 2e-4f, "point");

            // And still, once a deformer contributes next to nothing.
            context.Pose.ClearLayers();
            context.Pose.AddLayer(Turn, 0.5f, 1f, loop: false);
            context.Execute(new PathOffsetOperation { Offset = new Vector3(0f, 1e-4f, 0f) });
            AssertClose(Read<Vector3>(context.Pipeline.Buffers.FinalPositions), expected, 1e-3f, "point, deformed");
        }

        [Test]
        public void Deformer_AddsToThePose()
        {
            using PoseContext context = PoseContext.Build();
            Vector3 offset = new(0f, 0f, 0.2f);
            context.Pose.AddLayer(Turn, 0.5f, 1f, loop: false);
            context.Execute(new PathOffsetOperation { Offset = offset });

            Vector3[] live = Read<Vector3>(context.Pipeline.Paths.LivePositions);
            int trunk = context.Paths.SampleCount - BranchSamples;
            for (int sample = 0; sample < trunk; sample++)
            {
                Vector3 posed = TurnA * context.Paths.Positions[sample] + MoveA;
                Assert.That(Vector3.Distance(live[sample], posed + offset), Is.LessThan(1e-4f), $"sample {sample}");
            }
            Assert.That(Vector3.Distance(live[trunk], live[context.Attach]), Is.LessThan(1e-5f),
                "The branch stays on the trunk.");
        }

        [Test]
        public void Layers_AddTheirDifferencesFromRest()
        {
            using PoseContext context = PoseContext.Build();
            int count = context.Paths.SampleCount;
            Assert.That(context.Pose.AddLayer(Turn, 0.5f, 0.25f, loop: false), Is.True);
            Assert.That(context.Pose.AddLayer(Lean, 1f, 0.5f, loop: false), Is.True);
            Assert.That(context.Pose.AddLayer(Turn, 1f, 1f, loop: false), Is.False, "Two layers are all there are.");
            context.Execute();

            Vector4[] turn = context.Clips.Clips[Turn].Frames;
            Vector4[] lean = context.Clips.Clips[Lean].Frames;
            Vector3[] positions = Read<Vector3>(context.Pipeline.Paths.PosePositions);
            float[] twists = Read<float>(context.Pipeline.Paths.PoseTwists);
            for (int sample = 0; sample < count; sample++)
            {
                Vector3 rest = context.Paths.Positions[sample];
                Vector3 expected = rest + 0.25f * ((Vector3)turn[count + sample] - rest) +
                                   0.5f * ((Vector3)lean[count + sample] - rest);
                Assert.That(Vector3.Distance(positions[sample], expected), Is.LessThan(1e-5f), $"sample {sample}");
                Assert.That(
                    twists[sample],
                    Is.EqualTo(0.25f * turn[count + sample].w + 0.5f * lean[count + sample].w).Within(1e-5f),
                    $"twist {sample}");
            }
        }

        [Test]
        public void Time_BlendsBetweenFramesAndWrapsOrHolds()
        {
            using PoseContext context = PoseContext.Build();
            int count = context.Paths.SampleCount;
            Vector4[] turn = context.Clips.Clips[Turn].Frames;
            Assert.That(context.Clips.Clips[Turn].Duration, Is.EqualTo(1f).Within(1e-6f));

            Vector3 At(float time, bool loop)
            {
                context.Pose.ClearLayers();
                context.Pose.AddLayer(Turn, time, 1f, loop);
                context.Execute();
                return Read<Vector3>(context.Pipeline.Paths.PosePositions)[3];
            }
            Vector3 Frame(int frame) => turn[frame * count + 3];

            Vector3 quarter = Vector3.Lerp(Frame(0), Frame(1), 0.5f);
            Assert.That(Vector3.Distance(At(0.25f, false), quarter), Is.LessThan(1e-5f), "Half way to the second frame.");
            Assert.That(Vector3.Distance(At(1.25f, true), quarter), Is.LessThan(1e-5f), "Looping, time wraps.");
            Assert.That(Vector3.Distance(At(-0.75f, true), quarter), Is.LessThan(1e-5f), "Backwards too.");
            Assert.That(Vector3.Distance(At(1.25f, false), Frame(2)), Is.LessThan(1e-5f), "Held, time stops at the last frame.");
            Assert.That(Vector3.Distance(At(-3f, false), Frame(0)), Is.LessThan(1e-5f), "Or at the first.");
            Assert.That(Vector3.Distance(At(1f, false), Frame(2)), Is.LessThan(1e-5f), "The end is the last frame.");
        }

        [Test]
        public void PosedUpdate_DoesNotAllocate()
        {
            using PoseContext context = PoseContext.Build();
            IPathDeformer[] deformers = { new PathOffsetOperation { Offset = new Vector3(0f, 0.01f, 0f) } };
            IVertexDeformer[] none = Array.Empty<IVertexDeformer>();
            void Update(float time)
            {
                context.Pose.ClearLayers();
                context.Pose.AddLayer(Turn, time, 0.7f, loop: true);
                context.Pose.AddLayer(Lean, time, 0.3f, loop: false);
                context.Pipeline.Execute(deformers, none, 1f / 60f, time);
            }
            for (int i = 0; i < 4; i++)
                Update(i / 60f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 4; i < 20; i++)
                Update(i / 60f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero, "Bytes allocated by 16 posed updates.");
        }

        // --- Fixtures ------------------------------------------------------------

        private static T[] Read<T>(GraphicsBuffer buffer) where T : struct
        {
            T[] values = new T[buffer.count];
            buffer.GetData(values);
            return values;
        }

        private static void AssertClose(Vector3[] actual, Vector3[] expected, float tolerance, string what)
        {
            Assert.That(actual.Length, Is.GreaterThanOrEqualTo(expected.Length));
            for (int index = 0; index < expected.Length; index++)
                Assert.That(Vector3.Distance(actual[index], expected[index]), Is.LessThan(tolerance), $"{what} {index}");
        }

        private static Vector3[] HelixPath(int count)
        {
            Vector3[] positions = new Vector3[count];
            for (int index = 0; index < count; index++)
            {
                float angle = index * 0.45f;
                positions[index] = new Vector3(Mathf.Cos(angle) * 0.6f, index * 0.2f, Mathf.Sin(angle) * 0.6f);
            }
            return positions;
        }

        /// <summary>
        /// A path through <paramref name="trunk"/> and a branch attached half way along
        /// it, with rest frames built by the pipeline's own rule.
        /// </summary>
        private static PathSetData TestPaths(Vector3[] trunk, out int attach)
        {
            int trunkCount = trunk.Length;
            int count = trunkCount + BranchSamples;
            attach = trunkCount / 2;
            Vector3[] positions = new Vector3[count];
            Vector3[] tangents = new Vector3[count], normals = new Vector3[count], binormals = new Vector3[count];
            Array.Copy(trunk, positions, trunkCount);
            PathFrames.Build(positions, 0, trunkCount, false, Vector3.right, tangents, normals, binormals);
            Vector3 direction = (normals[attach] + 0.5f * tangents[attach]).normalized;
            for (int index = 0; index < BranchSamples; index++)
                positions[trunkCount + index] = positions[attach] + direction * (0.15f * index);
            PathFrames.Build(
                positions, trunkCount, BranchSamples, false, tangents[attach], tangents, normals, binormals);

            float[] distances = new float[count];
            for (int sample = 1; sample < count; sample++)
            {
                if (sample != trunkCount)
                    distances[sample] = distances[sample - 1] + Vector3.Distance(positions[sample - 1], positions[sample]);
            }
            PathRecord[] records =
            {
                new(0u, (uint)trunkCount, PathRecord.NoParent, PathRecord.NoParent, 0u, PathFlags.None,
                    distances[trunkCount - 1]),
                new((uint)trunkCount, BranchSamples, 0u, (uint)attach, 1u, PathFlags.None, distances[count - 1])
            };
            return new PathSetData(records, positions, tangents, normals, binormals, distances);
        }

        /// <summary>One frame: the path set turned and moved as a whole.</summary>
        private static void RigidFrame(PathSetData paths, Quaternion turn, Vector3 move, Vector4[] frames, int frame)
        {
            int count = paths.SampleCount;
            Vector3[] positions = new Vector3[count], targets = new Vector3[count];
            for (int sample = 0; sample < count; sample++)
            {
                positions[sample] = turn * paths.Positions[sample] + move;
                targets[sample] = turn * paths.Normals[sample];
            }
            float[] twists = new float[count];
            Vector3[] tangents = new Vector3[count], normals = new Vector3[count], binormals = new Vector3[count];
            PathFrames.BuildPose(paths, positions, twists, tangents, normals, binormals, targets);
            for (int sample = 0; sample < count; sample++)
            {
                Vector3 position = positions[sample];
                frames[frame * count + sample] = new Vector4(position.x, position.y, position.z, twists[sample]);
            }
        }

        private static PathClipSetData TestClips(PathSetData paths)
        {
            int count = paths.SampleCount;
            // Turn: rest, then two rigid placements, at two frames a second.
            Vector4[] turn = new Vector4[3 * count];
            RigidFrame(paths, Quaternion.identity, Vector3.zero, turn, 0);
            RigidFrame(paths, TurnA, MoveA, turn, 1);
            RigidFrame(paths, TurnB, MoveB, turn, 2);
            // Lean: rest, then a bend with arbitrary twists, one second apart.
            Vector4[] lean = new Vector4[2 * count];
            RigidFrame(paths, Quaternion.identity, Vector3.zero, lean, 0);
            for (int sample = 0; sample < count; sample++)
            {
                Vector3 rest = paths.Positions[sample];
                lean[count + sample] = new Vector4(
                    rest.x + 0.12f * rest.y * rest.y, rest.y * 0.9f, rest.z - 0.2f * rest.y,
                    0.3f * Mathf.Sin(sample * 1.7f));
            }
            return new PathClipSetData(count, new[]
            {
                new PathClipData("Turn", 2f, 3, turn, false),
                new PathClipData("Lean", 1f, 2, lean, false)
            });
        }

        /// <summary>A helix tube bound to <see cref="TestPaths"/>, with <see cref="TestClips"/>.</summary>
        private sealed class PoseContext : IDisposable
        {
            private static readonly IVertexDeformer[] NoVertexDeformers = Array.Empty<IVertexDeformer>();
            private readonly IPathDeformer[] _one = new IPathDeformer[1];
            private ParametricGeometryGenerator _generator;
            private GeometryResource _resource;

            public PathDeformationPipeline Pipeline { get; private set; }
            public PathPoseStage Pose => Pipeline.Pose;
            public PathSetData Paths { get; private set; }
            public PathClipSetData Clips { get; private set; }
            public Vector3[] RestPositions { get; private set; }
            public int Attach { get; private set; }

            public static PoseContext Build()
            {
                Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
                PoseContext context = new();
                try
                {
                    ParametricGeometrySettings settings = ParametricGeometrySettings.Default;
                    settings.uSegments = 16;
                    settings.vSegments = 8;
                    context._generator = new ParametricGeometryGenerator(ParametricGeometryType.HelixTube, settings);
                    context._resource = new GeometryResource(context._generator.Plan());
                    TopologyBuilder topology = new();
                    AttributeProcessor attributes = new();
                    using (GeometryCommandScheduler scheduler = new("Path Pose Test Generation"))
                    {
                        scheduler.Record(command =>
                        {
                            context._generator.Record(command, context._resource);
                            topology.Record(command, context._resource);
                            attributes.Record(command, context._resource);
                        });
                        scheduler.ExecuteOnce();
                    }

                    PathGeometryData tube = context._generator.CreatePathGeometryData();
                    Assert.That(tube.Closed, Is.False);
                    context.Paths = TestPaths(tube.Positions, out int attach);
                    context.Attach = attach;
                    context.RestPositions = context._generator.DebugPositions;
                    int points = context.RestPositions.Length;
                    SkinInfluences[] indices = new SkinInfluences[points];
                    Vector4[] weights = new Vector4[points];
                    for (int point = 0; point < points; point++)
                    {
                        uint sample = tube.VertexPathIndices[point];
                        indices[point] = new SkinInfluences(sample, sample, sample, sample);
                        weights[point] = new Vector4(1f, 0f, 0f, 0f);
                    }
                    SkinBindingData skin = SkinBindingData.FromRestPose(
                        context.Paths, context.RestPositions, context._generator.DebugNormals, indices, weights);
                    context.Clips = TestClips(context.Paths);
                    context.Pipeline = new PathDeformationPipeline(
                        context._resource,
                        new PathSkinningData(context.Paths, skin).WithClips(context.Clips),
                        PathDeformationSettings.Default);
                    Assert.That(context.Pipeline.Pose, Is.Not.Null);
                    return context;
                }
                catch
                {
                    context.Dispose();
                    throw;
                }
            }

            public void Execute() => Pipeline.Execute(Array.Empty<IPathDeformer>(), NoVertexDeformers, 0f, 0f);

            public void Execute(IPathDeformer deformer)
            {
                _one[0] = deformer;
                Pipeline.Execute(_one, NoVertexDeformers, 1f / 60f, 0f);
            }

            public void Dispose()
            {
                Pipeline?.Dispose();
                _resource?.Dispose();
                _generator?.Dispose();
            }
        }
    }
}
