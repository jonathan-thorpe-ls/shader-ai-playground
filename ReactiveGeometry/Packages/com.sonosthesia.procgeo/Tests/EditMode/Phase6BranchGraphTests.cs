using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    public sealed class Phase6BranchGraphTests
    {
        [Test]
        public void TreePlanIsDeterministicAndParentFirst()
        {
            BranchGenerationSettings settings = SmallSettings();
            BranchGraphPlan first =
                new TreeBranchGenerator().Plan(settings);
            BranchGraphPlan second =
                new TreeBranchGenerator().Plan(settings);

            Assert.That(second.BranchCount, Is.EqualTo(first.BranchCount));
            Assert.That(second.SampleCount, Is.EqualTo(first.SampleCount));
            for (int i = 0; i < first.BranchCount; i++)
            {
                BranchRecord firstBranch = first.Branches[i];
                BranchRecord secondBranch = second.Branches[i];
                Assert.That(firstBranch.Id, Is.EqualTo((uint)i));
                Assert.That(secondBranch.Id, Is.EqualTo(firstBranch.Id));
                Assert.That(
                    secondBranch.SampleOffset,
                    Is.EqualTo(firstBranch.SampleOffset));
                Assert.That(
                    secondBranch.ParentId,
                    Is.EqualTo(firstBranch.ParentId));
                if (firstBranch.ParentId != uint.MaxValue)
                {
                    Assert.That(
                        firstBranch.ParentId,
                        Is.LessThan(firstBranch.Id));
                    Assert.That(
                        Vector3.Distance(
                            first.Samples[firstBranch.SampleOffset].Position,
                            first.Samples[firstBranch.ParentSample].Position),
                        Is.LessThan(0.0001f));
                }
            }
            for (int i = 0; i < first.SampleCount; i++)
            {
                Assert.That(
                    Vector3.Distance(
                        first.Samples[i].Position,
                        second.Samples[i].Position),
                    Is.LessThan(0.0001f));
            }
        }

        [Test]
        public void BranchMetadataMakesTipsMoreFlexibleThanLowerSegments()
        {
            BranchGraphPlan plan =
                new TreeBranchGenerator().Plan(SmallSettings());
            foreach (BranchRecord branch in plan.Branches)
            {
                int start = (int)branch.SampleOffset;
                int count = (int)branch.SampleCount;
                float previous = -1f;
                for (int i = 0; i < count; i++)
                {
                    BranchSample sample = plan.Samples[start + i];
                    Assert.That(sample.Flexibility, Is.GreaterThanOrEqualTo(previous - 0.0001f));
                    Assert.That(sample.Flexibility, Is.InRange(0f, 1f));
                    Assert.That(sample.Stiffness, Is.InRange(0f, 1f));
                    previous = sample.Flexibility;
                }
            }
            foreach (BranchRecord branch in plan.Branches)
            {
                if (branch.ParentId == uint.MaxValue)
                    continue;
                int parentTip = (int)(plan.Branches[branch.ParentId].SampleOffset +
                    plan.Branches[branch.ParentId].SampleCount - 1);
                int childTip = (int)(branch.SampleOffset + branch.SampleCount - 1);
                Assert.That(
                    plan.Samples[childTip].Flexibility,
                    Is.GreaterThanOrEqualTo(
                        plan.Samples[parentTip].Flexibility - 0.0001f),
                    $"Branch {branch.Id}");
            }
        }

        [Test]
        public void GeneratorBuildsValidBranchTubeTopology()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            using BranchTestContext context = BranchTestContext.Build();

            uint[] failure = new uint[1];
            context.Resource.Topology.Scratch.Failure.GetData(failure);
            Assert.That(failure[0], Is.Zero);
            Assert.That(
                Array.TrueForAll(
                    context.Generator.DebugTriangles,
                    triangle => triangle.x != triangle.y &&
                        triangle.y != triangle.z &&
                        triangle.z != triangle.x),
                Is.True);
            for (int i = 0; i < context.Generator.DebugTriangles.Length; i++)
            {
                Vector3Int triangle = context.Generator.DebugTriangles[i];
                Vector3 normal = Vector3.Cross(
                    context.Generator.DebugPositions[triangle.y] -
                    context.Generator.DebugPositions[triangle.x],
                    context.Generator.DebugPositions[triangle.z] -
                    context.Generator.DebugPositions[triangle.x]);
                Assert.That(
                    normal.magnitude,
                    Is.GreaterThan(0f),
                    $"Triangle {i}: {triangle}; " +
                    $"{context.Generator.DebugPositions[triangle.x]}, " +
                    $"{context.Generator.DebugPositions[triangle.y]}, " +
                    $"{context.Generator.DebugPositions[triangle.z]}");
            }
            ValidationResult[] validation = new ValidationResult[1];
            context.Resource.ValidationResult.GetData(validation);
            string firstDetail = "";
            uint first = validation[0].FirstElement;
            if (first >= (uint)context.Resource.Layout.VertexCount &&
                first < (uint)(context.Resource.Layout.VertexCount +
                    context.Resource.Layout.EdgeCapacity))
            {
                int edge = (int)first - context.Resource.Layout.VertexCount;
                Vector2Int[] edges = Read<Vector2Int>(
                    context.Resource.Topology.Edges);
                uint[] faces = Read<uint>(
                    context.Resource.Topology.EdgeFaceCounts);
                float[] lengths = Read<float>(
                    context.Resource.Topology.EdgeRestLength);
                firstDetail =
                    $"; edge {edge} {edges[edge]} faces {faces[edge]} " +
                    $"length {lengths[edge]}";
            }
            Assert.That(
                validation[0].ErrorCount,
                Is.Zero,
                $"First invalid element {validation[0].FirstElement}; " +
                $"vertices {context.Resource.Layout.VertexCount}, " +
                $"edges {context.Resource.Layout.EdgeCapacity}, " +
                $"triangles {context.Resource.Layout.PrimitiveCount}" +
                firstDetail);
        }

        [Test]
        public void UnifiedMeshIsClosedAndSupportsFourChildrenPerNode()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            BranchGenerationSettings settings = SmallSettings();
            settings.branchesPerNode = 4;
            settings.maximumBranches = 64;
            settings.maximumPathSamples = 256;
            settings.meshCellSize = 0.09f;
            using BranchTestContext context =
                BranchTestContext.Build(settings);

            IReadOnlyList<string> errors =
                TopologyValidator.Validate(context.Resource);
            Assert.That(errors, Is.Empty, string.Join(Environment.NewLine, errors));
            uint[] faceCounts = Read<uint>(
                context.Resource.Topology.EdgeFaceCounts);
            Assert.That(
                Array.TrueForAll(faceCounts, count => count == 2u),
                Is.True);
            float[] boundary = Read<float>(
                context.Resource.Attributes
                    .Require(AttributeIds.BoundaryWeight).Buffer);
            Assert.That(Array.TrueForAll(
                boundary, value => Mathf.Abs(value) < 1e-6f), Is.True);
            Dictionary<long, int> directions = new();
            foreach (Vector3Int triangle in context.Generator.DebugTriangles)
            {
                AssertEdgeDirection(triangle.x, triangle.y);
                AssertEdgeDirection(triangle.y, triangle.z);
                AssertEdgeDirection(triangle.z, triangle.x);
            }
            Assert.That(directions, Is.Empty);

            void AssertEdgeDirection(int a, int b)
            {
                long key = ((long)Mathf.Min(a, b) << 32) |
                    (uint)Mathf.Max(a, b);
                int direction = a < b ? 1 : -1;
                if (directions.TryGetValue(key, out int previous))
                {
                    Assert.That(direction, Is.EqualTo(-previous));
                    directions.Remove(key);
                }
                else
                {
                    directions.Add(key, direction);
                }
            }
        }

        [Test]
        public void IdentitySkinningPreservesBranchCrossSections()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            using BranchTestContext context = BranchTestContext.Build();
            context.Pipeline.Reset();

            Vector3[] path = Read<Vector3>(
                context.Pipeline.Paths.LivePositions);
            Vector3[] basePositions = Read<Vector3>(
                context.Pipeline.Buffers.BasePositions);
            for (int i = 0; i < path.Length; i++)
            {
                Assert.That(
                    Vector3.Distance(path[i], context.Generator.GraphPlan.Samples[i].Position),
                    Is.LessThan(0.0001f),
                    $"Sample {i}");
            }
            for (int i = 0; i < basePositions.Length; i++)
            {
                Assert.That(
                    Vector3.Distance(
                        basePositions[i],
                        context.Generator.DebugPositions[i]),
                    Is.LessThan(0.001f),
                    $"Vertex {i}");
            }
        }

        [Test]
        public void TurbulenceIsFiniteDeterministicAndKeepsJunctionsAttached()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            using BranchTestContext context = BranchTestContext.Build();
            PathTurbulenceOperation turbulence = TestTurbulence(Vector3.right, 0.2f);
            context.Pipeline.Execute(
                new IPathDeformer[] { turbulence },
                Array.Empty<IVertexDeformer>(),
                1f / 60f,
                0.75f);
            Vector3[] first = context.Pipeline.Paths.ReadLivePositionsOnce();
            context.Pipeline.Execute(
                new IPathDeformer[] { turbulence },
                Array.Empty<IVertexDeformer>(),
                1f / 60f,
                0.75f);
            Vector3[] second = context.Pipeline.Paths.ReadLivePositionsOnce();
            Assert.That(Array.TrueForAll(first, IsFinite), Is.True);
            for (int i = 0; i < first.Length; i++)
                Assert.That(
                    Vector3.Distance(first[i], second[i]),
                    Is.LessThan(0.0001f));
            AssertAttachments(context.Generator.GraphPlan, first);
        }

        [Test]
        public void AttractorBendsTipTowardsTargetWithoutDetachingChildren()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            using BranchTestContext context = BranchTestContext.Build();
            Vector3 target = new(4f, 3f, 0f);
            context.Pipeline.Execute(
                new IPathDeformer[] { TestAttractor(target, 0.4f) },
                Array.Empty<IVertexDeformer>(),
                0f,
                0f);

            Vector3[] live = context.Pipeline.Paths.ReadLivePositionsOnce();
            BranchRecord terminal = Array.Find(
                context.Generator.GraphPlan.Branches,
                branch => branch.Terminal && branch.ParentId != uint.MaxValue);
            int tip = (int)(terminal.SampleOffset + terminal.SampleCount - 1);
            Assert.That(
                Vector3.Distance(live[tip], target),
                Is.LessThan(
                    Vector3.Distance(
                        context.Generator.GraphPlan.Samples[tip].Position,
                        target) - 0.001f));
            AssertAttachments(context.Generator.GraphPlan, live);
        }

        [Test]
        public void BranchPlanBecomesParentFirstPathSet()
        {
            BranchGraphPlan plan = new TreeBranchGenerator().Plan(SmallSettings());
            PathSetData paths = PathSetData.FromBranchPlan(plan);
            Assert.That(paths.PathCount, Is.EqualTo(plan.BranchCount));
            Assert.That(paths.SampleCount, Is.EqualTo(plan.SampleCount));
            for (int i = 0; i < paths.PathCount; i++)
            {
                PathRecord path = paths.Paths[i];
                BranchRecord branch = plan.Branches[i];
                Assert.That(path.SampleOffset, Is.EqualTo(branch.SampleOffset));
                Assert.That(path.SampleCount, Is.EqualTo(branch.SampleCount));
                Assert.That(path.Parent, Is.EqualTo(branch.ParentId));
                if (path.Parent != PathRecord.NoParent)
                {
                    Assert.That(path.ParentSample, Is.EqualTo(branch.ParentSample));
                    Assert.That(path.Depth, Is.EqualTo(paths.Paths[path.Parent].Depth + 1));
                }
            }
        }

        [Test]
        public void ThickLowerBranchesMoveLessThanTips()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            using BranchTestContext context = BranchTestContext.Build();
            Vector3 offset = Vector3.right * 0.3f;
            context.Pipeline.Execute(
                new IPathDeformer[] { new PathOffsetOperation { Offset = offset } },
                Array.Empty<IVertexDeformer>(),
                0f,
                0f);

            Vector3[] live = context.Pipeline.Paths.ReadLivePositionsOnce();
            BranchGraphPlan plan = context.Generator.GraphPlan;
            float root = Vector3.Distance(live[0], plan.Samples[0].Position);
            int tips = 0;
            foreach (BranchRecord branch in plan.Branches)
            {
                if (!branch.Terminal) continue;
                int tip = (int)(branch.SampleOffset + branch.SampleCount - 1);
                float moved = Vector3.Distance(live[tip], plan.Samples[tip].Position);
                Assert.That(moved, Is.GreaterThan(root + 0.01f), $"Branch {branch.Id}");
                Assert.That(moved, Is.LessThanOrEqualTo(context.Pipeline.Settings.maximumDisplacement + 1e-4f));
                tips++;
            }
            Assert.That(tips, Is.GreaterThan(0));
            Assert.That(root, Is.LessThan(offset.magnitude * 0.5f));
            AssertAttachments(plan, live);
        }

        [Test]
        public void InextensibleBranchesKeepSegmentLengths()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            using BranchTestContext context = BranchTestContext.Build(
                pathFlags: PathFlags.Inextensible);
            IPathDeformer[] deformers =
            {
                TestTurbulence(Vector3.right, 0.8f),
                TestAttractor(new Vector3(3f, 2f, 1f), 0.8f)
            };
            for (int frame = 0; frame < 4; frame++)
                context.Pipeline.Execute(deformers, Array.Empty<IVertexDeformer>(), 1f / 60f, frame * 0.4f);

            Vector3[] live = context.Pipeline.Paths.ReadLivePositionsOnce();
            BranchGraphPlan plan = context.Generator.GraphPlan;
            float moved = 0f;
            foreach (BranchRecord branch in plan.Branches)
            {
                int start = (int)branch.SampleOffset;
                int end = start + (int)branch.SampleCount;
                for (int i = start + 1; i < end; i++)
                {
                    float rest = Vector3.Distance(plan.Samples[i].Position, plan.Samples[i - 1].Position);
                    float length = Vector3.Distance(live[i], live[i - 1]);
                    Assert.That(length, Is.EqualTo(rest).Within(rest * 0.002f + 1e-5f),
                        $"Branch {branch.Id} segment {i - start}");
                    moved = Mathf.Max(moved, Vector3.Distance(live[i], plan.Samples[i].Position));
                }
            }
            Assert.That(moved, Is.GreaterThan(0.05f), "The deformers must visibly move the graph.");
            AssertAttachments(plan, live);
        }

        [Test]
        public void AttractorSettlesAcrossHierarchyWithoutOscillating()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            using BranchTestContext context = BranchTestContext.Build(
                pathFlags: PathFlags.Inextensible);
            Vector3 target = new(4f, 3f, 0f);
            IPathDeformer[] deformers = { TestAttractor(target, 0.4f) };
            BranchGraphPlan plan = context.Generator.GraphPlan;
            int depth = context.Pipeline.Paths.Data.MaximumDepth;
            Vector3[] previous = null;
            Vector3[] live = null;
            for (int frame = 0; frame < depth + 4; frame++)
            {
                context.Pipeline.Execute(deformers, Array.Empty<IVertexDeformer>(), 1f / 60f, frame / 60f);
                previous = live;
                live = context.Pipeline.Paths.ReadLivePositionsOnce();
            }

            for (int i = 0; i < live.Length; i++)
                Assert.That(Vector3.Distance(live[i], previous[i]), Is.LessThan(1e-4f), $"Sample {i}");
            BranchRecord terminal = Array.Find(
                plan.Branches,
                branch => branch.Terminal && branch.ParentId != uint.MaxValue);
            int tip = (int)(terminal.SampleOffset + terminal.SampleCount - 1);
            Assert.That(
                Vector3.Distance(live[tip], target),
                Is.LessThan(Vector3.Distance(plan.Samples[tip].Position, target) - 0.001f));
            AssertAttachments(plan, live);
        }

        [Test]
        public void SteadyStateExecuteDoesNotAllocate()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            using BranchTestContext context = BranchTestContext.Build();
            List<IPathDeformer> pathDeformers = new()
            {
                new PathOffsetOperation { Offset = Vector3.up * 0.1f },
                new PathBendOperation { AngleRadians = 0.3f },
                new PathTwistOperation { AngleRadians = 0.2f },
                new PathWaveOperation { Amplitude = 0.1f, Frequency = 2f, Speed = 1f },
                new PathWaveOperation { Amplitude = 2f, Frequency = 2f, Dynamic = true },
                TestPathNoise(),
                TestTurbulence(Vector3.right, 0.2f),
                TestAttractor(new Vector3(2f, 3f, 0f), 0.3f)
            };
            List<IVertexDeformer> vertexDeformers = new()
            {
                new VertexNormalOffsetOperation { Amplitude = 0.01f, Frequency = 1f }
            };
            for (int i = 0; i < 3; i++)
                context.Pipeline.Execute(pathDeformers, vertexDeformers, 1f / 60f, i / 60f);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
                context.Pipeline.Execute(pathDeformers, vertexDeformers, 1f / 60f, (3 + i) / 60f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.Zero);
            Assert.That(
                Array.TrueForAll(context.Pipeline.Paths.ReadLivePositionsOnce(), IsFinite),
                Is.True);
        }

        [Test]
        public void BranchPipelineLifecycleLeavesGpuRegistryUnchanged()
        {
            Assume.That(
                SystemInfo.supportsComputeShaders,
                "A graphics compute device is required.");
            int before = GpuBufferRegistry.Count;
            for (int i = 0; i < 2; i++)
            {
                using BranchTestContext context = BranchTestContext.Build();
                context.Pipeline.Reset();
            }
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(before));
        }

        private static BranchGenerationSettings SmallSettings()
        {
            BranchGenerationSettings settings =
                BranchGenerationSettings.Default;
            settings.maximumDepth = 2;
            settings.branchesPerNode = 2;
            settings.minimumSamples = 3;
            settings.samplesPerUnitLength = 3;
            settings.maximumSamplesPerBranch = 10;
            settings.maximumBranches = 32;
            settings.maximumPathSamples = 128;
            settings.seed = 90210;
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

        private static void AssertAttachments(
            BranchGraphPlan plan,
            Vector3[] live)
        {
            foreach (BranchRecord branch in plan.Branches)
            {
                if (branch.ParentId == uint.MaxValue)
                    continue;
                Assert.That(
                    Vector3.Distance(
                        live[branch.SampleOffset],
                        live[branch.ParentSample]),
                    Is.LessThan(0.0005f),
                    $"Branch {branch.Id}");
            }
        }

        private static PathTurbulenceOperation TestTurbulence(Vector3 direction, float amplitude) =>
            new()
            {
                Direction = direction,
                Amplitude = amplitude,
                Frequency = 2f,
                Speed = 0.4f,
                Phase = 0.2f,
                Seed = 37,
                Octaves = 3,
                Lacunarity = 2f,
                Gain = 0.5f
            };

        private static PathNoiseOperation TestPathNoise() =>
            new() { Amplitude = 0.1f, Frequency = 3f, Speed = 0.3f, Seed = 5 };

        private static PathAttractorOperation TestAttractor(Vector3 target, float strength) =>
            new() { Target = target, Strength = strength, Power = 1f };

        private sealed class BranchTestContext : IDisposable
        {
            public BranchGeometryGenerator Generator { get; private set; }
            public GeometryResource Resource { get; private set; }
            public PathDeformationPipeline Pipeline { get; private set; }
            private GeometryCommandScheduler _scheduler;

            public static BranchTestContext Build(
                BranchGenerationSettings? settingsOverride = null,
                PathFlags pathFlags = PathFlags.None)
            {
                BranchTestContext result = new();
                BranchGenerationSettings settings =
                    settingsOverride ?? SmallSettings();
                BranchGraphPlan plan =
                    new TreeBranchGenerator().Plan(settings);
                result.Generator = new BranchGeometryGenerator(
                    plan,
                    settings.meshCellSize,
                    settings.meshSmoothingRadius);
                result.Resource = new GeometryResource(result.Generator.Plan());
                result._scheduler = new GeometryCommandScheduler(
                    "Phase 6 Branch Test");
                result._scheduler.Record(command =>
                {
                    result.Generator.Record(command, result.Resource);
                    new TopologyBuilder().Record(command, result.Resource);
                    new AttributeProcessor().Record(command, result.Resource);
                    new GeometryValidator().Record(command, result.Resource);
                });
                result._scheduler.ExecuteOnce();
                PathDeformationSettings deformation = PathDeformationSettings.Default;
                deformation.maximumDisplacement = 1.5f;
                result.Pipeline = new PathDeformationPipeline(
                    result.Resource,
                    result.Generator.CreatePathSkinning(pathFlags),
                    deformation);
                return result;
            }

            public void Dispose()
            {
                Pipeline?.Dispose();
                _scheduler?.Dispose();
                Generator?.Dispose();
                Resource?.Dispose();
            }
        }
    }
}
