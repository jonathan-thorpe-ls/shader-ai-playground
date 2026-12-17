using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// Shape keys played (phase 2, M13) on the shapes fixture, whose two keys are known in
    /// closed form: Bulge (rings 4 to 8 outwards by a tenth of their radius, 40 points) and
    /// Lean (0.15 m sideways from ring 6 to the tip, 57 points). The surface stage adds the
    /// deltas to the rest surface; the path pipeline adds them under the skin, so a shape
    /// turns with a bent path; a mask confines a shape; the bounds hold the weight limits.
    /// </summary>
    public sealed class ImportedShapeStageTests
    {
        private readonly List<Object> _owned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object owned in _owned)
            {
                if (owned != null)
                    Object.DestroyImmediate(owned);
            }
            _owned.Clear();
        }

        private static ReactiveModelAsset Load(string path)
        {
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
            Assert.That(asset, Is.Not.Null, $"The .rglb importer did not produce an asset for {path}.");
            Assert.That(asset.IsValid, Is.True, string.Join("; ", asset.Report.errors));
            return asset;
        }

        private ProceduralMeshRenderer Host(ImportedModelGeneratorSettings settings)
        {
            GameObject hostObject = new("Shape Host");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(settings);
            Assert.That(host.GenerationError, Is.Null);
            return host;
        }

        private static ShapeKeyDeformer AddShape(ProceduralMeshRenderer host, string shape, float weight)
        {
            ShapeKeyDeformer deformer = host.gameObject.AddComponent<ShapeKeyDeformer>();
            deformer.Shape = shape;
            deformer.Weight = weight;
            return deformer;
        }

        private static Vector3[] LivePositions(ProceduralMeshRenderer host)
        {
            float[] live = new float[host.VertexCount * 6];
            host.Resource.Live.DynamicVertices.GetData(live);
            Vector3[] positions = new Vector3[host.VertexCount];
            for (int point = 0; point < positions.Length; point++)
                positions[point] = new Vector3(live[point * 6], live[point * 6 + 1], live[point * 6 + 2]);
            return positions;
        }

        private static Vector3[] Read(GraphicsBuffer buffer, int count)
        {
            Vector3[] values = new Vector3[count];
            buffer.GetData(values);
            return values;
        }

        private static ReadOnlySpan<Vector3> Deltas(ReactiveModelContent content, string shape) =>
            content.shapes.Deltas(content.shapes.IndexOf(shape));

        [Test]
        public void Shapes_OnTheSurfaceStage_AddTheirDeltas()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset model = Load(ModelFixtures.ShapesAssetPath);
            ProceduralMeshRenderer host = Host(
                new ImportedModelGeneratorSettings(model, usePaths: false) { useSurface = true });
            Assert.That(host.Shapes, Is.Not.Null);
            Assert.That(host.Shapes.Shapes.Names, Is.EqualTo(new[] { "Bulge", "Lean" }).AsCollection);
            ShapeKeyDeformer lean = AddShape(host, "Lean", 1f);
            AddShape(host, "Bulge", 0.5f);
            Assert.That(lean.ProblemFor(host, host.Resource), Is.Null);
            host.RefreshDeformers();
            host.StepSurfaceDeformation(1f / 60f);

            ReactiveModelContent content = model.Content;
            ReadOnlySpan<Vector3> leanDeltas = Deltas(content, "Lean");
            ReadOnlySpan<Vector3> bulgeDeltas = Deltas(content, "Bulge");
            Vector3[] positions = LivePositions(host);
            for (int point = 0; point < positions.Length; point++)
            {
                Vector3 expected = content.positions[point] + leanDeltas[point] + 0.5f * bulgeDeltas[point];
                Assert.That(Vector3.Distance(positions[point], expected), Is.LessThan(1e-4f), $"point {point}");
            }
            Assert.That(host.Shapes.DispatchCount, Is.EqualTo(2), "One dispatch per shape layer.");
        }

        [Test]
        public void Shape_OnABentPath_TurnsWithTheSkin()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset model = Load(ModelFixtures.ShapesAssetPath);
            ImportedModelGeneratorSettings settings = new(model);
            ProceduralMeshRenderer host = Host(settings);
            Assert.That(host.PathDeformation, Is.Not.Null);
            Assert.That(host.Shapes, Is.Not.Null, "A path-bound model plays its shapes.");
            // Every stage writes its buffers, so the skinned tangents can be read.
            host.PathDeformation.SeparateStages = true;
            PathBendDeformer bend = host.gameObject.AddComponent<PathBendDeformer>();
            bend.Angle = 90f;
            ShapeKeyDeformer bulge = AddShape(host, "Bulge", 1f);
            host.RefreshDeformers();
            host.StepPathDeformation(1f / 60f);
            int count = host.VertexCount;
            Vector3[] shaped = LivePositions(host);
            Vector3[] tangents = Read(host.PathDeformation.Buffers.BaseTangents, count);
            bulge.Weight = 0f;
            host.StepPathDeformation(1f / 60f);
            Vector3[] plain = LivePositions(host);

            ReactiveModelContent content = model.Content;
            PathSkinningData binding = settings.CreatePathBinding(host.Generator);
            ShapeSetData shapes = host.Shapes.Shapes;
            Vector3[] inFrames = shapes.DeltasInRestFrames(binding.Paths, binding.Skin);
            int index = shapes.Find("Bulge");
            ReadOnlySpan<Vector3> rest = Deltas(content, "Bulge");
            float turned = 0f, frameTurn = 0f;
            int moved = 0;
            for (int point = 0; point < count; point++)
            {
                Vector3 frame = inFrames[index * count + point];
                Vector3 difference = shaped[point] - plain[point];
                Assert.That(difference.magnitude, Is.EqualTo(rest[point].magnitude).Within(1e-4f), $"length {point}");
                Assert.That(Vector3.Dot(difference, tangents[point]), Is.EqualTo(frame.x).Within(1e-4f),
                    $"part along the skinned tangent {point}");
                if (rest[point].sqrMagnitude < 1e-10f)
                    continue;
                moved++;
                // Radial at rest: across the path, and still across it once bent.
                Assert.That(Mathf.Abs(frame.x), Is.LessThan(0.2f * rest[point].magnitude), $"radial {point}");
                turned = Mathf.Max(turned, Vector3.Angle(difference, rest[point]));
                SkinBindingData.BlendRestFrame(binding.Paths, binding.Skin.Indices[point], binding.Skin.Weights[point],
                    out _, out Vector3 restTangent, out _, out _);
                frameTurn = Mathf.Max(frameTurn, Vector3.Angle(tangents[point], restTangent));
            }
            Assert.That(moved, Is.EqualTo(40));
            // A radial delta turns by at most what its frame turns, and by all of it where it lies
            // across the axis of the bend: over a ring, the largest turn is the frame's.
            Assert.That(frameTurn, Is.GreaterThan(5f), "The bend turns the frames under the bulge.");
            Assert.That(turned, Is.EqualTo(frameTurn).Within(0.15f * frameTurn), "The bulge turns with its frame.");
        }

        [Test]
        public void MaskedShape_MovesOnlyWhereTheMaskIs()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset model = Load(ModelFixtures.ShapesAssetPath);
            ReactiveModelContent content = model.Content;
            Assert.That(content.TryFindAttribute("DistanceFromRoot", out ImportedAttribute distance), Is.True);
            ProceduralMeshRenderer host = Host(
                new ImportedModelGeneratorSettings(model, usePaths: false) { useSurface = true });
            ShapeKeyDeformer bulge = AddShape(host, "Bulge", 1.5f);
            AttributeWeightSettings mask = AttributeWeightSettings.Default("DistanceFromRoot", AttributeWeightShape.Band);
            mask.position = 0.45f;
            mask.width = 0.12f;
            bulge.Mask = mask;
            Assert.That(bulge.ProblemFor(host, host.Resource), Is.Null);
            host.RefreshDeformers();
            host.StepSurfaceDeformation(1f / 60f);

            AttributeWeight weight = new();
            weight.Configure(mask, 0f);
            float minimum = distance.hasRange ? distance.minimum : 0f;
            float maximum = distance.hasRange ? distance.maximum : 1f;
            ReadOnlySpan<Vector3> deltas = Deltas(content, "Bulge");
            Vector3[] positions = LivePositions(host);
            int moved = 0, masked = 0;
            for (int point = 0; point < positions.Length; point++)
            {
                float w = weight.Evaluate(distance.values[point], minimum, maximum);
                Vector3 expected = content.positions[point] + 1.5f * w * deltas[point];
                Assert.That(Vector3.Distance(positions[point], expected), Is.LessThan(1e-4f), $"point {point}");
                bool moves = Vector3.Distance(positions[point], content.positions[point]) > 1e-6f;
                if (moves)
                {
                    moved++;
                    Assert.That(deltas[point].sqrMagnitude, Is.GreaterThan(0f), $"outside the key's support {point}");
                }
                else if (deltas[point].sqrMagnitude > 0f)
                    masked++;
            }
            Assert.That(moved, Is.GreaterThan(0));
            Assert.That(masked, Is.GreaterThan(0), "The band leaves part of the key's support at rest.");
            Assert.That(moved + masked, Is.EqualTo(content.shapes.moving[content.shapes.IndexOf("Bulge")]),
                "The points the key moves are the ones the import report counts.");
        }

        [Test]
        public void Bounds_HoldTheMeshAtTheWeightLimits(
            [Values(true, false)] bool paths, [Values(-1f, 2f)] float limit)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset model = Load(ModelFixtures.ShapesAssetPath);
            ProceduralMeshRenderer host = Host(
                new ImportedModelGeneratorSettings(model, usePaths: paths) { useSurface = !paths });
            // Asked for beyond the range, given the limit.
            ShapeKeyDeformer lean = AddShape(host, "Lean", limit * 3f);
            ShapeKeyDeformer bulge = AddShape(host, "Bulge", limit * 3f);
            Assert.That(lean.EffectiveWeight, Is.EqualTo(limit));
            Assert.That(bulge.EffectiveWeight, Is.EqualTo(limit));
            host.RefreshDeformers();
            if (paths)
                host.StepPathDeformation(1f / 60f);
            else
                host.StepSurfaceDeformation(1f / 60f);

            Bounds bounds = host.Resource.Mesh.bounds;
            Vector3[] positions = LivePositions(host);
            float farthest = 0f;
            ReactiveModelContent content = model.Content;
            for (int point = 0; point < positions.Length; point++)
            {
                Assert.That(bounds.Contains(positions[point]), Is.True, $"point {point} at {positions[point]}");
                farthest = Mathf.Max(farthest, Vector3.Distance(positions[point], content.positions[point]));
            }
            Assert.That(farthest, Is.GreaterThan(0.1f), "The shapes moved the mesh.");
        }

        [Test]
        public void MissingShape_IsReportedAndTheSurfaceRests()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset model = Load(ModelFixtures.ShapesAssetPath);
            ProceduralMeshRenderer host = Host(
                new ImportedModelGeneratorSettings(model, usePaths: false) { useSurface = true });
            ShapeKeyDeformer missing = AddShape(host, "Swell", 1f);
            host.RefreshDeformers();
            host.StepSurfaceDeformation(1f / 60f);
            Assert.That(missing.Problem, Does.Contain("'Swell'").And.Contain("Bulge and Lean"));
            Assert.That(missing.ProblemFor(host, host.Resource), Does.Contain("'Swell'"));
            Assert.That(host.Shapes.DispatchCount, Is.Zero);
            Vector3[] positions = LivePositions(host);
            for (int point = 0; point < positions.Length; point++)
                Assert.That(Vector3.Distance(positions[point], model.Content.positions[point]), Is.LessThan(1e-6f));

            // A model without shape keys gives its host no shape pass.
            ProceduralMeshRenderer plain = Host(new ImportedModelGeneratorSettings(Load(ModelFixtures.TentacleAssetPath)));
            Assert.That(plain.Shapes, Is.Null);
            ShapeKeyDeformer orphan = AddShape(plain, "Bulge", 1f);
            Assert.That(orphan.ProblemFor(plain, plain.Resource), Does.Contain("no shapes"));
        }

        [Test]
        public void WithoutAShape_ThePathPipelineKeepsItsFusedOrders()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset model = Load(ModelFixtures.ShapesAssetPath);
            ImportedModelGeneratorSettings settings = new(model);
            settings.pathDeformation.normals = PathNormalMode.Skinned;
            ProceduralMeshRenderer host = Host(settings);
            host.StepPathDeformation(1f / 60f);
            int unshaped = host.PathDeformation.CoreDispatchCount;
            Assert.That(host.Shapes.DispatchCount, Is.Zero);

            ShapeKeyDeformer lean = AddShape(host, "Lean", 0f);
            host.RefreshDeformers();
            host.StepPathDeformation(1f / 60f);
            Assert.That(host.Shapes.DispatchCount, Is.Zero, "A weight of 0 adds no layer.");
            Assert.That(host.PathDeformation.CoreDispatchCount, Is.EqualTo(unshaped));

            lean.Weight = 1f;
            host.StepPathDeformation(1f / 60f);
            Assert.That(host.Shapes.DispatchCount, Is.EqualTo(1));
            Assert.That(host.PathDeformation.CoreDispatchCount, Is.EqualTo(unshaped),
                "A shape adds its own dispatch and changes none of the pipeline's.");
            Vector3[] positions = LivePositions(host);
            ReadOnlySpan<Vector3> deltas = Deltas(model.Content, "Lean");
            for (int point = 0; point < positions.Length; point++)
            {
                // Unbent paths: the skin is the identity, so the shape is its delta exactly.
                Vector3 expected = model.Content.positions[point] + deltas[point];
                Assert.That(Vector3.Distance(positions[point], expected), Is.LessThan(1e-4f), $"point {point}");
            }
        }

        /// <summary>
        /// Use case 3 (bloom): the coral's Open key, sculpted at its twigs' tips, moves the points
        /// the import counted and no other, on the coral's paths.
        /// </summary>
        [Test]
        public void LocalShape_MovesOnlyItsSupport_AsTheImportCounted()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset model = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>("Assets/Models/Coral.rglb");
            Assume.That(model != null && model.IsValid && model.Content.shapes.HasShapes,
                "Assets/Models/Coral.rglb with its Open key is not in this project.");
            ProceduralMeshRenderer host = Host(new ImportedModelGeneratorSettings(model));
            Assert.That(host.PathDeformation, Is.Not.Null);
            ShapeKeyDeformer open = AddShape(host, "Open", 0f);
            host.RefreshDeformers();
            host.StepPathDeformation(1f / 60f);
            Vector3[] closed = LivePositions(host);
            open.Weight = 1f;
            host.StepPathDeformation(1f / 60f);
            Vector3[] opened = LivePositions(host);

            ReactiveModelContent content = model.Content;
            ReadOnlySpan<Vector3> deltas = Deltas(content, "Open");
            int moved = 0;
            for (int point = 0; point < opened.Length; point++)
            {
                float distance = Vector3.Distance(opened[point], closed[point]);
                // Unbent paths: the skin is the identity, so each point moves by its delta.
                Assert.That(distance, Is.EqualTo(deltas[point].magnitude).Within(1e-4f), $"point {point}");
                // Outside the support only the skin's rounding is left: with a layer active its
                // arithmetic differs by a few ulps (3e-6 m measured on the coral's 2 m).
                if (deltas[point] == Vector3.zero)
                    Assert.That(distance, Is.LessThan(1e-5f), $"outside the key's support {point}");
                // The import counts the points that move by more than 1e-6 (the smoothstep's tail
                // leaves a few below it).
                if (deltas[point].magnitude > 1e-6f)
                    moved++;
            }
            Assert.That(moved, Is.EqualTo(content.shapes.moving[content.shapes.IndexOf("Open")]),
                "The points the key moves are the ones the import report counts.");
            Assert.That(moved, Is.LessThan(opened.Length / 10), "A local key: the tips only.");
        }

        [Test]
        public void ShapedUpdates_DoNotAllocate([Values(true, false)] bool paths)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset model = Load(ModelFixtures.ShapesAssetPath);
            ProceduralMeshRenderer host = Host(
                new ImportedModelGeneratorSettings(model, usePaths: paths) { useSurface = !paths });
            AddShape(host, "Lean", 0.7f);
            ShapeKeyDeformer bulge = AddShape(host, "Bulge", 1.2f);
            bulge.Mask = AttributeWeightSettings.Default("DistanceFromRoot", AttributeWeightShape.Band);
            host.RefreshDeformers();
            void Step()
            {
                for (int frame = 0; frame < 30; frame++)
                {
                    if (paths)
                        host.StepPathDeformation(1f / 60f);
                    else
                        host.StepSurfaceDeformation(1f / 60f);
                }
            }
            Step();
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < 3 && smallest > 0; attempt++)
            {
                using Unity.Profiling.ProfilerRecorder recorder = Unity.Profiling.ProfilerRecorder.StartNew(
                    Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                long start = recorder.CurrentValue;
                Step();
                smallest = Math.Min(smallest, recorder.CurrentValue - start);
            }
            Assert.That(host.Shapes.DispatchCount, Is.EqualTo(2));
            Assert.That(smallest, Is.Zero, "Steady-state shaped updates must not allocate.");
        }
    }
}
