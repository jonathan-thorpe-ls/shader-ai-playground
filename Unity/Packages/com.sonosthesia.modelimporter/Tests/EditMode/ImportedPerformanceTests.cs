using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// M6: the skinned-normals mode on imported models, and what an update of each demo
    /// model costs. Budgets are in Docs/ModelImporter/Design.md, section 13.5.
    /// </summary>
    public sealed class ImportedPerformanceTests
    {
        private const float Step = 1f / 60f;
        private const int MeasuredUpdates = 240;

        private readonly List<GameObject> _owned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject owned in _owned)
            {
                if (owned != null)
                    Object.DestroyImmediate(owned);
            }
            _owned.Clear();
        }

        private ProceduralMeshRenderer Host(ImportedModelGeneratorSettings settings, string name = "Performance Host")
        {
            GameObject hostObject = new(name);
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(settings);
            Assert.That(host.GenerationError, Is.Null);
            return host;
        }

        private static ImportedModelGeneratorSettings Settings(ReactiveModelAsset asset, PathNormalMode normals)
        {
            ImportedModelGeneratorSettings settings = new(asset);
            settings.pathDeformation.normals = normals;
            return settings;
        }

        /// <summary>Positions and normals as the mesh has them.</summary>
        private static (Vector3[] positions, Vector3[] normals) Published(ProceduralMeshRenderer host)
        {
            int count = host.VertexCount;
            float[] stream = new float[count * 6];
            host.Resource.Live.DynamicVertices.GetData(stream);
            Vector3[] positions = new Vector3[count];
            Vector3[] normals = new Vector3[count];
            for (int vertex = 0; vertex < count; vertex++)
            {
                int at = vertex * 6;
                positions[vertex] = new Vector3(stream[at], stream[at + 1], stream[at + 2]);
                normals[vertex] = new Vector3(stream[at + 3], stream[at + 4], stream[at + 5]);
            }
            return (positions, normals);
        }

        private static float Largest(Vector3[] a, Vector3[] b)
        {
            float largest = 0f;
            for (int index = 0; index < a.Length; index++)
                largest = Mathf.Max(largest, Vector3.Distance(a[index], b[index]));
            return largest;
        }

        [Test]
        public void SkinnedNormals_AreTheModelsOwn_AndTurnWithItsPaths()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(ModelFixtures.TentacleAssetPath);
            Assert.That(asset != null && asset.IsValid, Is.True);
            ImportedModelGeneratorSettings settings = Settings(asset, PathNormalMode.Skinned);
            ProceduralMeshRenderer skinned = Host(settings, "Skinned Normals");
            ProceduralMeshRenderer recomputed = Host(Settings(asset, PathNormalMode.Recomputed), "Recomputed Normals");
            Assert.That(skinned.PathDeformation.Settings.normals, Is.EqualTo(PathNormalMode.Skinned));
            Assert.That(settings.Describe(skinned.Generator, skinned.Resource.Layout), Does.Contain("skinned normals"));

            // At rest: exactly what Blender wrote, where recomputing gives a normal of its own.
            skinned.StepPathDeformation(0f);
            (Vector3[] restPositions, Vector3[] restNormals) = Published(skinned);
            Assert.That(Largest(restPositions, asset.Content.positions), Is.LessThan(2e-4f));
            Assert.That(Largest(restNormals, asset.Content.normals), Is.LessThan(1e-3f));
            // One pass for the whole surface, after one to clear and one per depth to resolve.
            int resolve = 1 + skinned.PathDeformation.Paths.Data.DepthRanges.Length;
            Assert.That(skinned.PathDeformation.CoreDispatchCount, Is.EqualTo(resolve + 1));

            // Bent: the same surface as with recomputed normals, and normals that follow it.
            foreach (ProceduralMeshRenderer host in new[] { skinned, recomputed })
            {
                host.RegisterPathDeformer(new PathWaveOperation
                {
                    Direction = Vector3.right, Amplitude = 0.25f, Frequency = 2.5f, Speed = 0f, Phase = 0.6f
                });
                host.StepPathDeformation(0f);
            }
            (Vector3[] bentPositions, Vector3[] bentNormals) = Published(skinned);
            (Vector3[] referencePositions, Vector3[] referenceNormals) = Published(recomputed);
            Assert.That(Largest(bentPositions, referencePositions), Is.LessThan(1e-5f));
            Assert.That(Largest(bentNormals, restNormals), Is.GreaterThan(0.05f), "The normals must turn with the bend.");
            float agreement = 0f;
            for (int point = 0; point < bentNormals.Length; point++)
            {
                Assert.That(bentNormals[point].magnitude, Is.EqualTo(1f).Within(1e-3f), $"Point {point}");
                agreement += Vector3.Dot(bentNormals[point], referenceNormals[point]);
            }
            Assert.That(agreement / bentNormals.Length, Is.GreaterThan(0.98f),
                "Skinned and recomputed normals describe the same smooth surface.");
        }

        public readonly struct Preset
        {
            public readonly string Model;
            public readonly bool Regions;
            public readonly PathNormalMode Normals;
            public readonly string Clip;
            public readonly float UpdateMilliseconds;
            public readonly long GpuBytes;

            public Preset(string model, bool regions, PathNormalMode normals, string clip, float updateMilliseconds, long gpuBytes)
            {
                Model = model;
                Regions = regions;
                Normals = normals;
                Clip = clip;
                UpdateMilliseconds = updateMilliseconds;
                GpuBytes = gpuBytes;
            }
        }

        private static IEnumerable<TestCaseData> Presets()
        {
            // The update budget is 0.5 ms of a 16.7 ms frame, as for the branch presets; the
            // models measure 0.04 to 0.09 ms. Buffers: a fifth to a third above what each one takes.
            yield return new TestCaseData(new Preset("Coral", false, PathNormalMode.Recomputed, null, 0.5f, 10L << 20))
                .SetName("Coral");
            yield return new TestCaseData(new Preset("Coral", false, PathNormalMode.Skinned, null, 0.5f, 10L << 20))
                .SetName("CoralSkinnedNormals");
            yield return new TestCaseData(new Preset("Tentacle", false, PathNormalMode.Skinned, null, 0.5f, 640L << 10))
                .SetName("TentacleSkinnedNormals");
            yield return new TestCaseData(new Preset("AnimatedTentacle", false, PathNormalMode.Skinned, "Curl", 0.5f, 704L << 10))
                .SetName("AnimatedTentacleWithClip");
            yield return new TestCaseData(new Preset("Shell", true, PathNormalMode.Recomputed, null, 0.5f, 4L << 20))
                .SetName("ShellRegions");
            // Phase 2, curves: two hundred paths, 1,600 samples (plan §3.4 asks 0.5 ms), and a closed one.
            yield return new TestCaseData(new Preset("Kelp", false, PathNormalMode.Recomputed, null, 0.5f, 8L << 20))
                .SetName("KelpCurves");
            yield return new TestCaseData(new Preset("Ring", false, PathNormalMode.Recomputed, null, 0.5f, 1200L << 10))
                .SetName("RingClosedCurve");
        }

        /// <summary>
        /// Each demo model, hosted and driven as its demo scene does it, must update within
        /// its budget, without allocating, in the number of dispatches its mode implies.
        /// </summary>
        [TestCaseSource(nameof(Presets))]
        public void DemoModelMeetsBudget(Preset preset)
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(
                $"Assets/Models/{preset.Model}.rglb");
            Assume.That(asset != null && asset.IsValid, $"Assets/Models/{preset.Model}.rglb is not in this project.");

            long bytesBefore = RegisteredBytes();
            ImportedModelGeneratorSettings settings = Settings(asset, preset.Normals);
            settings.useRegions = preset.Regions;
            ProceduralMeshRenderer host = Host(settings, preset.Model);
            int dispatches;
            Action update;
            if (preset.Regions)
            {
                Assert.That(host.RegionDeformation, Is.Not.Null);
                host.RegisterRegionDeformer(new RegionMotionOperation
                {
                    Shape = RegionWeightShape.Band, Attribute = new AttributeId("RegionOrder"),
                    Position = 0.4f, Width = 0.22f, Amount = 1f, Lift = 0.3f, SpinRadians = 0.6f, Variation = 0.35f
                });
                host.RegisterRegionDeformer(new RegionMotionOperation
                {
                    Shape = RegionWeightShape.Front, Attribute = new AttributeId("RegionOrder"),
                    Position = 0.5f, Width = 0.25f, Amount = 1f, Lift = 0.9f, TumbleRadians = 2.2f, Scale = 0.7f
                });
                dispatches = host.RegionDeformation.CoreDispatchCount + 2;
                update = () => host.StepRegionDeformation(Step);
            }
            else
            {
                Assert.That(host.PathDeformation, Is.Not.Null);
                host.RegisterPathDeformer(new PathBendOperation
                {
                    Axis = Vector3.forward, AngleRadians = 0.5f, FalloffStart = 0f, FalloffEnd = 2f
                });
                host.RegisterPathDeformer(new PathWaveOperation
                {
                    Direction = Vector3.right, Amplitude = 0.05f, Frequency = 3f, Speed = 1f
                });
                if (preset.Clip != null)
                {
                    PathClipPlayer player = host.gameObject.AddComponent<PathClipPlayer>();
                    player.Clip = preset.Clip;
                    player.Playing = true;
                    host.RefreshDeformers();
                    Assert.That(player.Problem, Is.Null.Or.Empty);
                }
                host.StepPathDeformation(Step);
                Assert.That(host.PathDeformation.SurfaceDispatchCount(false),
                    Is.EqualTo(preset.Normals == PathNormalMode.Skinned ? 1 : 2));
                dispatches = host.PathDeformation.CoreDispatchCount + 2;
                update = () => host.StepPathDeformation(Step);
            }
            long gpuBytes = RegisteredBytes() - bytesBefore;

            float[] vertex = new float[6];
            for (int warm = 0; warm < 10; warm++)
                update();
            host.Resource.Live.DynamicVertices.GetData(vertex, 0, 0, 6);

            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            Stopwatch watch = Stopwatch.StartNew();
            for (int index = 0; index < MeasuredUpdates; index++)
                update();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            double recordMilliseconds = watch.Elapsed.TotalMilliseconds / MeasuredUpdates;
            // The mesh's vertices are written by the last dispatch of an update, so reading
            // one back waits for every queued update: the average is CPU and GPU together.
            host.Resource.Live.DynamicVertices.GetData(vertex, 0, 0, 6);
            double updateMilliseconds = watch.Elapsed.TotalMilliseconds / MeasuredUpdates;

            string mode = preset.Regions
                ? $"{host.RegionCount} regions"
                : $"{host.PathCount} paths, {host.PathSampleCount} samples, {preset.Normals.ToString().ToLowerInvariant()} normals" +
                  (preset.Clip != null ? $", clip {preset.Clip}" : string.Empty);
            string report = string.Format(
                CultureInfo.InvariantCulture,
                "[M6] {0}: {1} points, {2} triangles, {3}; update {4:F3} ms (CPU {5:F3}) over {6}; " +
                "{7} dispatches excluding clips; GPU {8:F0} KiB; {9} B allocated; {10} ({11})",
                TestContext.CurrentContext.Test.Name, host.VertexCount, host.TriangleCount, mode,
                updateMilliseconds, recordMilliseconds, MeasuredUpdates, dispatches, gpuBytes / 1024f, allocated,
                SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceType);
            Debug.Log(report);
            TestContext.WriteLine(report);

            Assert.That(vertex.All(float.IsFinite), Is.True);
            Assert.That(allocated, Is.Zero, "Steady-state updates must not allocate.");
            Assert.That(updateMilliseconds, Is.LessThanOrEqualTo(preset.UpdateMilliseconds), report);
            Assert.That(gpuBytes, Is.LessThanOrEqualTo(preset.GpuBytes), report);
        }

        private static IEnumerable<TestCaseData> FieldPresets()
        {
            // Phase 2, fields (M9b): the surface stage with the deformers and channel effects of
            // scene 07. Same budget: 0.5 ms for an update of the deformation and the channels (they
            // measured 0.055 to 0.060 ms); buffers 1.75 MiB, a fifth to two fifths above the 1.24 to
            // 1.48 MiB they take.
            yield return new TestCaseData("Horseshoe", 0.5f, 1792L << 10).SetName("HorseshoeRipple");
            yield return new TestCaseData("Finned", 0.5f, 1792L << 10).SetName("FinnedFlutter");
            yield return new TestCaseData("Blob", 0.5f, 1792L << 10).SetName("BlobFrost");
        }

        /// <summary>
        /// The field models on their surface stage, as scene 07 drives them: an update of the
        /// deformation and the channels within its budget, without allocating.
        /// </summary>
        [TestCaseSource(nameof(FieldPresets))]
        public void FieldModelMeetsBudget(string model, float budgetMilliseconds, long budgetBytes)
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>($"Assets/Models/{model}.rglb");
            Assume.That(asset != null && asset.IsValid, $"Assets/Models/{model}.rglb is not in this project.");

            long bytesBefore = RegisteredBytes();
            GameObject hostObject = new(model);
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetDynamicChannels(new[]
            {
                new ChannelDeclaration("Glow", ChannelSlot.Color, 0, 1),
                new ChannelDeclaration("Trail", ChannelSlot.Color, 1, 1)
            });
            host.SetGeneratorSettings(new ImportedModelGeneratorSettings(asset) { useSurface = true });
            Assert.That(host.GenerationError, Is.Null);
            Assert.That(host.SurfaceDeformation, Is.Not.Null);

            AttributeWeight front = new()
            {
                Shape = AttributeWeightShape.Front, Attribute = new AttributeId("ArrivalTime"), Position = 0.5f, Width = 0.1f
            };
            string description;
            switch (model)
            {
                case "Horseshoe":
                    host.RegisterVertexDeformer(new VertexAttributeWaveOperation
                        { Amplitude = 0.03f, PhaseAttribute = new AttributeId("SurfaceDistance") });
                    host.RegisterChannelEffect(new AttributeWaveChannelOperation
                        { Channel = "Glow", PhaseAttribute = new AttributeId("SurfaceDistance"), Sharpness = 4f });
                    description = "wave deformer, wave channel";
                    break;
                case "Finned":
                    VertexAttributeNoiseOperation flutter = new() { Amplitude = 0.035f, Frequency = 3f };
                    Thin(flutter.Weight);
                    host.RegisterVertexDeformer(flutter);
                    AttributeNoiseChannelOperation shimmer = new() { Channel = "Glow", Frequency = 3f, Threshold = 0.25f };
                    Thin(shimmer.Weight);
                    host.RegisterChannelEffect(shimmer);
                    description = "noise deformer, noise channel";
                    break;
                default:
                    VertexAttributeOffsetOperation swell = new() { Amount = 0.045f };
                    Copy(front, swell.Weight);
                    host.RegisterVertexDeformer(swell);
                    AttributeNoiseChannelOperation glitter = new() { Channel = "Glow", Frequency = 11f, Threshold = 0.55f };
                    Copy(front, glitter.Weight);
                    host.RegisterChannelEffect(glitter);
                    host.RegisterChannelEffect(new TrailChannelOperation { Channel = "Trail", SourceChannel = "Glow" });
                    description = "offset deformer, noise channel, trail";
                    break;
            }

            void Update()
            {
                host.StepSurfaceDeformation(Step);
                host.StepChannels(Step);
            }

            Update();
            long gpuBytes = RegisteredBytes() - bytesBefore;
            float[] vertex = new float[6];
            for (int warm = 0; warm < 10; warm++)
                Update();
            host.Resource.Live.DynamicVertices.GetData(vertex, 0, 0, 6);

            Stopwatch watch = Stopwatch.StartNew();
            for (int index = 0; index < MeasuredUpdates; index++)
                Update();
            host.Resource.Live.DynamicVertices.GetData(vertex, 0, 0, 6);
            double updateMilliseconds = watch.Elapsed.TotalMilliseconds / MeasuredUpdates;
            Action window = () =>
            {
                for (int index = 0; index < 30; index++)
                    Update();
            };
            long allocated = SteadyAllocation(window);

            string report = string.Format(
                CultureInfo.InvariantCulture,
                "[M9b] {0}: {1} points, {2} triangles, surface stage, {3}; update {4:F3} ms over {5}; " +
                "{6} deformation dispatches; GPU {7:F0} KiB; {8} B allocated; {9} ({10})",
                TestContext.CurrentContext.Test.Name, host.VertexCount, host.TriangleCount, description,
                updateMilliseconds, MeasuredUpdates, host.SurfaceDeformation.CoreDispatchCount, gpuBytes / 1024f,
                allocated, SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceType);
            Debug.Log(report);
            TestContext.WriteLine(report);

            Assert.That(vertex.All(float.IsFinite), Is.True);
            Assert.That(allocated, Is.Zero, "Steady-state updates must not allocate.");
            Assert.That(updateMilliseconds, Is.LessThanOrEqualTo(budgetMilliseconds), report);
            Assert.That(gpuBytes, Is.LessThanOrEqualTo(budgetBytes), report);
        }

        /// <summary>A shape driver that adds the same layers every update, as a scene's keys do.</summary>
        private sealed class LayerDriver : IShapeDriver
        {
            private readonly (int shape, float weight, AttributeWeight mask)[] _layers;

            public LayerDriver(params (int shape, float weight, AttributeWeight mask)[] layers) => _layers = layers;

            public bool Enabled => true;

            public void Drive(ShapeStage shapes, float time)
            {
                foreach ((int shape, float weight, AttributeWeight mask) in _layers)
                    shapes.AddLayer(shape, weight, mask);
            }
        }

        private static IEnumerable<TestCaseData> ShapePresets()
        {
            // Phase 2, shapes (M13): scene 09's blob (four keys on the surface stage) and its
            // swallowing tentacle (one masked key under a clip on its paths). Same update budget,
            // 0.5 ms (they measured 0.051 and 0.062 ms); buffers a fifth above the 1,631 and 568 KiB
            // they take (the blob carries its field attributes and its four shapes).
            yield return new TestCaseData("Blob", 0.5f, 1952L << 10).SetName("BlobFourShapes");
            yield return new TestCaseData("AnimatedTentacle", 0.5f, 688L << 10).SetName("AnimatedTentacleSwallow");
        }

        /// <summary>
        /// The shaped models of scene 09, keys played every update: within budget, without
        /// allocating, one shape dispatch per layer.
        /// </summary>
        [TestCaseSource(nameof(ShapePresets))]
        public void ShapedModelMeetsBudget(string model, float budgetMilliseconds, long budgetBytes)
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>($"Assets/Models/{model}.rglb");
            Assume.That(asset != null && asset.IsValid, $"Assets/Models/{model}.rglb is not in this project.");
            Assume.That(asset.Content.shapes.HasShapes, $"{model} has no shapes: rebuild it.");

            long bytesBefore = RegisteredBytes();
            bool paths = model != "Blob";
            ImportedModelGeneratorSettings settings = paths
                ? Settings(asset, PathNormalMode.Skinned)
                : new ImportedModelGeneratorSettings(asset) { useSurface = true };
            ProceduralMeshRenderer host = Host(settings, model);
            Assert.That(host.Shapes, Is.Not.Null);
            ShapeSetData data = host.Shapes.Shapes;
            int layers;
            Action update;
            if (paths)
            {
                AttributeWeight band = new()
                {
                    Shape = AttributeWeightShape.Band, Attribute = new AttributeId("DistanceFromRoot"),
                    Position = 0.5f, Width = 0.1f
                };
                host.RegisterShapeDriver(new LayerDriver((data.Find("Bulge"), 1f, band)));
                PathClipPlayer player = host.gameObject.AddComponent<PathClipPlayer>();
                player.Clip = "Curl";
                player.Playing = true;
                player.Weight = 0.8f;
                host.RefreshDeformers();
                Assert.That(player.Problem, Is.Null.Or.Empty);
                layers = 1;
                update = () => host.StepPathDeformation(Step);
            }
            else
            {
                host.RegisterShapeDriver(new LayerDriver(
                    (data.Find("Swell"), 0.6f, null), (data.Find("Spikes"), 0.8f, null),
                    (data.Find("Lobes"), 0.5f, null), (data.Find("Pinch"), 0.4f, null)));
                layers = 4;
                update = () => host.StepSurfaceDeformation(Step);
            }

            update();
            long gpuBytes = RegisteredBytes() - bytesBefore;
            Assert.That(host.Shapes.DispatchCount, Is.EqualTo(layers));
            float[] vertex = new float[6];
            for (int warm = 0; warm < 10; warm++)
                update();
            host.Resource.Live.DynamicVertices.GetData(vertex, 0, 0, 6);

            Stopwatch watch = Stopwatch.StartNew();
            for (int index = 0; index < MeasuredUpdates; index++)
                update();
            host.Resource.Live.DynamicVertices.GetData(vertex, 0, 0, 6);
            double updateMilliseconds = watch.Elapsed.TotalMilliseconds / MeasuredUpdates;
            Action window = () =>
            {
                for (int index = 0; index < 30; index++)
                    update();
            };
            long allocated = SteadyAllocation(window);

            string report = string.Format(
                CultureInfo.InvariantCulture,
                "[M13] {0}: {1} points, {2} triangles, {3}, {4} shape(s), {5} layer(s); update {6:F3} ms over {7}; " +
                "GPU {8:F0} KiB; {9} B allocated; {10} ({11})",
                TestContext.CurrentContext.Test.Name, host.VertexCount, host.TriangleCount,
                paths ? "paths with clip Curl" : "surface stage", data.Count, layers,
                updateMilliseconds, MeasuredUpdates, gpuBytes / 1024f, allocated,
                SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceType);
            Debug.Log(report);
            TestContext.WriteLine(report);

            Assert.That(vertex.All(float.IsFinite), Is.True);
            Assert.That(allocated, Is.Zero, "Steady-state updates must not allocate.");
            Assert.That(updateMilliseconds, Is.LessThanOrEqualTo(budgetMilliseconds), report);
            Assert.That(gpuBytes, Is.LessThanOrEqualTo(budgetBytes), report);
        }

        /// <summary>
        /// Bytes a steady-state window allocates, on any thread, through the profiler counter
        /// <c>GC Allocated In Frame</c>: the smallest of three runs, as procgeo's
        /// <c>PerformanceProbe.SteadyAllocation</c> measures it. <c>GC.GetAllocatedBytesForCurrentThread</c>
        /// returns 0 in this Editor whatever is allocated.
        /// </summary>
        private static long SteadyAllocation(Action window)
        {
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < 3 && smallest > 0; attempt++)
            {
                using Unity.Profiling.ProfilerRecorder recorder = Unity.Profiling.ProfilerRecorder.StartNew(
                    Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                long start = recorder.CurrentValue;
                window();
                smallest = Math.Min(smallest, recorder.CurrentValue - start);
            }
            return smallest;
        }

        private static void Thin(AttributeWeight weight)
        {
            weight.Shape = AttributeWeightShape.Ramp;
            weight.Attribute = new AttributeId("Thickness");
            weight.Minimum = 0.035f;
            weight.Maximum = 0.25f;
            weight.Invert = true;
        }

        private static void Copy(AttributeWeight from, AttributeWeight to)
        {
            to.Shape = from.Shape;
            to.Attribute = from.Attribute;
            to.Position = from.Position;
            to.Width = from.Width;
        }

        private static long RegisteredBytes() =>
            GpuBufferRegistry.Snapshot.Where(buffer => buffer.OwnsBuffer).Sum(buffer => buffer.Bytes);
    }
}
