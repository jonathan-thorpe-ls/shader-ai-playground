using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sonosthesia.ModelImporter.Editor;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// Paths drawn as curves in Blender and carried without an armature (model profile 2,
    /// phase 2, M11): reading, baking, binding, and the paths running on the GPU.
    /// </summary>
    public sealed class ImportedCurveTests
    {
        private const float Step = 1f / 60f;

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

        private static ReactiveModelAsset Load(string path)
        {
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
            Assert.That(asset, Is.Not.Null, $"The .rglb importer did not produce an asset for {path}.");
            Assert.That(asset.IsValid, Is.True, string.Join("; ", asset.Report.errors));
            return asset;
        }

        private ProceduralMeshRenderer Host(string name, GeometryGeneratorSettings settings)
        {
            GameObject hostObject = new(name);
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(settings);
            Assert.That(host.GenerationError, Is.Null);
            return host;
        }

        private static Vector3[] FinalPositions(ProceduralMeshRenderer host)
        {
            Vector3[] positions = new Vector3[host.VertexCount];
            host.PathDeformation.Buffers.FinalPositions.GetData(positions);
            return positions;
        }

        private static float LargestDistance(Vector3[] a, Vector3[] b)
        {
            float largest = 0f;
            for (int index = 0; index < a.Length; index++)
                largest = Mathf.Max(largest, Vector3.Distance(a[index], b[index]));
            return largest;
        }

        // --- Reading and baking ---------------------------------------------------

        [Test]
        public void Fixtures_ImportTheirPathsFromCurves()
        {
            ReactiveModelContent tube = Load(ModelFixtures.CurveTubeAssetPath).Content;
            Assert.That(tube.report.profile, Is.EqualTo(ModelReader.CurvesProfile));
            Assert.That(tube.report.curvePaths, Is.True);
            Assert.That(tube.report.joints, Is.Zero);
            Assert.That(tube.paths.PathCount, Is.EqualTo(1));
            Assert.That(tube.paths.SampleCount, Is.EqualTo(17));
            Assert.That(tube.paths.IsClosed(0), Is.False);
            // Along Blender -X, which is Unity +X, from x = -2 to x = 2.
            Assert.That(Vector3.Distance(tube.paths.samplePositions[0], new Vector3(-2f, 0f, 0f)), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(tube.paths.samplePositions[16], new Vector3(2f, 0f, 0f)), Is.LessThan(1e-5f));
            Assert.That(tube.paths.pathRestLengths[0], Is.EqualTo(4f).Within(1e-4f));
            Assert.That(tube.attributes.Any(attribute => attribute.id == "PathId" || attribute.id == "PathParameter"),
                Is.False, "The binding is consumed, not passed on as an extra attribute.");

            ReactiveModelContent ring = Load(ModelFixtures.RingAssetPath).Content;
            Assert.That(ring.paths.PathCount, Is.EqualTo(1));
            Assert.That(ring.paths.SampleCount, Is.EqualTo(16));
            Assert.That(ring.paths.IsClosed(0), Is.True);
            Assert.That(ring.report.closedPaths, Is.EqualTo(1));
            // A circle of radius 1 through 16 samples: the rest length closes the loop.
            Assert.That(ring.paths.pathRestLengths[0], Is.EqualTo(32f * Mathf.Sin(Mathf.PI / 16f)).Within(1e-4f));

            ImportedPathSet branch = Load(ModelFixtures.CurveBranchAssetPath).Content.paths;
            Assert.That(branch.PathCount, Is.EqualTo(3));
            Assert.That(branch.pathSampleCounts, Is.EqualTo(new[] { 9, 5, 5 }));
            Assert.That(branch.pathParents, Is.EqualTo(new[] { -1, 0, 0 }));
            Assert.That(branch.pathParentSamples, Is.EqualTo(new[] { -1, 4, 6 }));
            Assert.That(branch.pathDepths, Is.EqualTo(new[] { 0, 1, 1 }));
            for (int path = 1; path < 3; path++)
                Assert.That(Vector3.Distance(branch.samplePositions[branch.pathSampleOffsets[path]],
                    branch.samplePositions[branch.pathParentSamples[path]]), Is.LessThan(1e-5f),
                    $"path {path} starts on its parent's sample");
            // The trunk holds its base and frees its top.
            Assert.That(branch.sampleResponses[0], Is.Zero);
            Assert.That(branch.sampleResponses[8], Is.EqualTo(1f));
        }

        [Test]
        public void EveryPointOfARing_IsBoundToItsSample()
        {
            ReactiveModelContent tube = Load(ModelFixtures.CurveTubeAssetPath).Content;
            ImportedPathSet paths = tube.paths;
            for (int point = 0; point < tube.positions.Length; point++)
            {
                Vector4 weights = paths.skinWeights[point];
                Assert.That(weights.x, Is.EqualTo(1f).Within(1e-4f), $"point {point}");
                int sample = paths.skinIndices[point * 4];
                // A ring sits on its sample, in the plane across the path.
                Assert.That(Mathf.Abs(tube.positions[point].x - paths.samplePositions[sample].x), Is.LessThan(1e-4f),
                    $"point {point}");
                Assert.That(Vector3.Distance(tube.positions[point], paths.samplePositions[sample]),
                    Is.EqualTo(0.3f).Within(1e-4f), $"point {point}");
            }
        }

        [Test]
        public void Binding_BlendsTwoSamples_AndWrapsOnAClosedPath()
        {
            ModelCurves curves = Curves(
                (new ModelCurvePath { Name = "loop", Closed = true }, 4),
                (new ModelCurvePath { Name = "line" }, 3));
            CurvePathBaker.Result result = CurvePathBaker.Bake(
                curves, new[] { 0f, 0f, 1f, 1f }, new[] { 0.9f, 0.25f, 1f, 0.25f });
            ImportedPathSet paths = result.Paths;

            // 0.9 of four samples round a loop is 3.6: sample 0 (after the last) at 0.6, sample 3 at 0.4.
            Assert.That(paths.skinIndices.Take(2), Is.EqualTo(new[] { 0, 3 }));
            Assert.That(paths.skinWeights[0].x, Is.EqualTo(0.6f).Within(1e-5f));
            Assert.That(paths.skinWeights[0].y, Is.EqualTo(0.4f).Within(1e-5f));
            // On the loop, 0.25 is exactly sample 1.
            Assert.That(paths.skinIndices[4], Is.EqualTo(1));
            Assert.That(paths.skinWeights[1].x, Is.EqualTo(1f).Within(1e-5f));
            // On the open line of three, 1 is its last sample, and 0.25 is halfway between its first two.
            Assert.That(paths.skinIndices[8], Is.EqualTo(4 + 2));
            Assert.That(paths.skinWeights[2].x, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(new[] { paths.skinIndices[12], paths.skinIndices[13] }, Is.EquivalentTo(new[] { 4, 5 }));
            Assert.That(paths.skinWeights[3].x + paths.skinWeights[3].y, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(paths.IsClosed(0), Is.True);
            Assert.That(paths.IsClosed(1), Is.False);
            Assert.That(result.ClosedPaths, Is.EqualTo(1));
        }

        [Test]
        public void Paths_ArePackedByDepth_WhateverTheFileOrder()
        {
            // File order: a root, its child, then a second root. The framework needs depth
            // never to decrease, so the second root moves before the child.
            ModelCurves curves = Curves(
                (new ModelCurvePath { Name = "first" }, 3),
                (new ModelCurvePath { Name = "child", Parent = 0, ParentSample = 1 }, 2),
                (new ModelCurvePath { Name = "second" }, 2));
            CurvePathBaker.Result result = CurvePathBaker.Bake(curves, new[] { 1f, 2f }, new[] { 1f, 0f });
            ImportedPathSet paths = result.Paths;
            Assert.That(paths.pathNames, Is.EqualTo(new[] { "first", "second", "child" }));
            Assert.That(paths.pathDepths, Is.EqualTo(new[] { 0, 0, 1 }));
            Assert.That(paths.pathParents, Is.EqualTo(new[] { -1, -1, 0 }));
            Assert.That(paths.pathParentSamples, Is.EqualTo(new[] { -1, -1, 1 }));
            Assert.That(paths.pathSampleOffsets, Is.EqualTo(new[] { 0, 3, 5 }));
            // Point 0 is on the child (file path 1), at its end; point 1 on the second root, at its start.
            Assert.That(paths.skinIndices[0], Is.EqualTo(6));
            Assert.That(paths.skinIndices[4], Is.EqualTo(3));
            Assert.That(result.Depth, Is.EqualTo(1));
            Assert.DoesNotThrow(() => paths.CreatePathSet());
        }

        [Test]
        public void ClosedPath_IsNeverInextensible()
        {
            ImportedPathSet ring = Load(ModelFixtures.RingAssetPath).Content.paths;
            PathSetData set = ring.CreatePathSet(PathFlags.Inextensible);
            Assert.That(set.Paths[0].Closed, Is.True);
            Assert.That(set.Paths[0].Inextensible, Is.False);
            PathSetData tube = Load(ModelFixtures.CurveTubeAssetPath).Content.paths.CreatePathSet(PathFlags.Inextensible);
            Assert.That(tube.Paths[0].Closed, Is.False);
            Assert.That(tube.Paths[0].Inextensible, Is.True);
        }

        [Test]
        public void MalformedCarriers_AreRejectedWithAReason()
        {
            byte[] file = ModelFixtures.Bytes(ModelFixtures.CurveBranchAssetPath);
            Assert.DoesNotThrow(() => ModelReader.Read(file));

            static JObject Carrier(JObject json) =>
                (JObject)json["meshes"].First(mesh => mesh["extras"]?[ModelReader.CarrierKey] != null);
            static JArray Rows(JObject json) => (JArray)Carrier(json)["extras"][ModelReader.CarrierKey]["paths"];
            static JObject Model(JObject json) =>
                (JObject)json["meshes"].First(mesh => mesh["extras"]?[ModelReader.ExtrasKey] != null);

            void Rejects(System.Action<JObject> edit, string reason)
            {
                ModelFormatException exception = Assert.Throws<ModelFormatException>(
                    () => ModelReader.Read(ModelFixtures.Rewrite(file, edit)), reason);
                Assert.That(exception.Message, Does.Contain(reason));
            }

            Rejects(json => Model(json)["extras"][ModelReader.ExtrasKey]["profile"] = 1, "need model profile 2");
            Rejects(json => ((JObject)Carrier(json)["extras"]).Remove(ModelReader.CarrierKey), "no mesh of curve paths");
            Rejects(json => Carrier(json)["primitives"][0]["mode"] = 4, "not a list of lines");
            Rejects(json => ((JObject)Carrier(json)["primitives"][0]["attributes"]).Remove("_RESPONSE"), "_RESPONSE");
            Rejects(json => Rows(json)[1]["parent"] = 2, "does not come before it");
            Rejects(json => Rows(json)[1]["parent_sample"] = 9, "which its parent does not have");
            Rejects(json => Rows(json)[1]["closed"] = true, "a closed path is a root");
            Rejects(json => Rows(json).RemoveAt(2), "_PATH_ID");
        }

        [Test]
        public void BindingWithoutCurves_IsRejected()
        {
            ModelDocument document = ModelReader.Read(ModelFixtures.Bytes(ModelFixtures.CurveTubeAssetPath));
            document.Curves = null;
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("no curve paths"));
        }

        // --- On the GPU -------------------------------------------------------------

        [Test]
        public void CurveModels_ReproduceTheirRestPose_AndDoNotJumpOnTheFirstDeformation()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            foreach (string path in new[]
                     { ModelFixtures.CurveTubeAssetPath, ModelFixtures.RingAssetPath, ModelFixtures.CurveBranchAssetPath })
            {
                ReactiveModelAsset asset = Load(path);
                foreach (bool preserveLength in new[] { false, true })
                {
                    ImportedModelGeneratorSettings settings = new(asset, preserveLength: preserveLength);
                    Assert.That(settings.IsPathBound, Is.True, path);
                    ProceduralMeshRenderer host = Host($"{asset.name} {preserveLength}", settings);
                    // The validator expects a closed surface; the open tube has a boundary by design.
                    if (asset.Content.closed)
                        Assert.That(TopologyValidator.Validate(host.Resource), Is.Empty, path);
                    host.StepPathDeformation(Step);
                    Assert.That(LargestDistance(FinalPositions(host), asset.Content.positions), Is.LessThan(1e-5f),
                        $"{path}: undeformed, the model is exactly as it was modelled");

                    PathOffsetDeformer offset = host.gameObject.AddComponent<PathOffsetDeformer>();
                    offset.Offset = new Vector3(1e-4f, 0f, 0f);
                    host.RefreshDeformers();
                    host.StepPathDeformation(Step);
                    Assert.That(LargestDistance(FinalPositions(host), asset.Content.positions), Is.LessThan(1e-3f),
                        $"{path} (preserve length {preserveLength}): a tenth of a millimetre must not make it jump");
                }
            }
        }

        [Test]
        public void ClosedRing_HasNoSeam_WhenAWaveRunsRoundIt()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.RingAssetPath);
            ProceduralMeshRenderer host = Host("Imported Ring", new ImportedModelGeneratorSettings(asset));
            Assert.That(host.PathData.Paths[0].Closed, Is.True);
            PathWaveDeformer wave = host.gameObject.AddComponent<PathWaveDeformer>();
            wave.Amplitude = 0.2f;
            PathTwistDeformer twist = host.gameObject.AddComponent<PathTwistDeformer>();
            twist.Angle = 90f;
            host.RefreshDeformers();
            for (int step = 0; step < 5; step++)
                host.StepPathDeformation(Step);

            // The gap between the rings either side of the seam is like the gap between any
            // two neighbouring rings: there is no tear and no fold where the loop closes.
            ImportedPathSet paths = asset.Content.paths;
            Vector3[] live = FinalPositions(host);
            Vector3[] centres = new Vector3[16];
            int[] counts = new int[16];
            for (int point = 0; point < live.Length; point++)
            {
                int sample = paths.skinIndices[point * 4];
                centres[sample] += live[point];
                counts[sample]++;
            }
            float[] gaps = new float[16];
            for (int sample = 0; sample < 16; sample++)
            {
                centres[sample] /= counts[sample];
                Assert.That(counts[sample], Is.EqualTo(8));
            }
            for (int sample = 0; sample < 16; sample++)
                gaps[sample] = Vector3.Distance(centres[sample], centres[(sample + 1) % 16]);
            float seam = gaps[15];
            float typical = gaps.Take(15).Average();
            float moved = LargestDistance(live, asset.Content.positions);
            Assert.That(moved, Is.GreaterThan(0.05f), "The deformers must have moved the ring.");
            Assert.That(seam, Is.EqualTo(typical).Within(0.25f * typical), $"seam gap {seam}, typical {typical}");
            Assert.That(gaps.Max() / gaps.Min(), Is.LessThan(1.6f), string.Join(", ", gaps));

            // Normals agree across the seam as they do anywhere else.
            Vector3[] normals = new Vector3[live.Length];
            host.PathDeformation.Buffers.FinalNormals.GetData(normals);
            foreach (Vector3 normal in normals)
                Assert.That(normal.magnitude, Is.EqualTo(1f).Within(1e-3f));
        }

        [Test]
        public void Branches_StayOnTheirTrunk_WhenItBends()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.CurveBranchAssetPath);
            ProceduralMeshRenderer host = Host("Imported Branch", new ImportedModelGeneratorSettings(asset));
            Assert.That(host.PathCount, Is.EqualTo(3));
            Assert.That(host.PathData.MaximumDepth, Is.EqualTo(1));
            PathBendDeformer bend = host.gameObject.AddComponent<PathBendDeformer>();
            bend.Angle = 40f;
            host.RefreshDeformers();
            host.StepPathDeformation(Step);
            Vector3[] live = host.CaptureLivePathPositions();
            Vector3[] rest = host.PathData.Positions;
            ImportedPathSet paths = asset.Content.paths;
            float moved = 0f;
            for (int sample = 0; sample < live.Length; sample++)
                moved = Mathf.Max(moved, Vector3.Distance(live[sample], rest[sample]));
            Assert.That(moved, Is.GreaterThan(0.1f), "The bend must have moved the paths.");
            for (int path = 1; path < paths.PathCount; path++)
                Assert.That(
                    Vector3.Distance(live[paths.pathSampleOffsets[path]], live[paths.pathParentSamples[path]]),
                    Is.LessThan(1e-4f), $"path {path} stays attached to its parent");
            Assert.That(Vector3.Distance(live[0], rest[0]), Is.LessThan(1e-5f), "The trunk's base is held.");
            foreach (Vector3 position in FinalPositions(host))
                Assert.That(float.IsFinite(position.x + position.y + position.z), Is.True);
        }

        [Test]
        public void CurveTube_DeformsLikeAProceduralTube()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ParametricGeometrySettings tube = ParametricGeometrySettings.Default;
            tube.uSegments = 16;
            tube.vSegments = 12;
            tube.curveLength = 4f;
            tube.tubeRadius = 0.3f;
            ProceduralMeshRenderer procedural = Host(
                "Procedural Tube", new ParametricGeneratorSettings(ParametricGeometryType.LineTube, tube));
            ReactiveModelAsset asset = Load(ModelFixtures.CurveTubeAssetPath);
            ProceduralMeshRenderer imported = Host(
                "Curve Tube", new ImportedModelGeneratorSettings(asset, preserveLength: false));

            Vector3[] proceduralPath = procedural.PathData.Positions;
            Vector3[] importedPath = imported.PathData.Positions;
            Assert.That(importedPath.Length, Is.EqualTo(proceduralPath.Length));
            Assert.That(LargestDistance(importedPath, proceduralPath), Is.LessThan(1e-4f));

            // Pair the rings' points by their angle round the path: the two tubes need not
            // start their rings at the same angle, so they are compared on the path's frame.
            procedural.StepPathDeformation(0f);
            imported.StepPathDeformation(0f);
            foreach (ProceduralMeshRenderer host in new[] { procedural, imported })
            {
                host.gameObject.AddComponent<PathBendDeformer>().Angle = 70f;
                host.gameObject.AddComponent<PathWaveDeformer>().Amplitude = 0.2f;
                host.gameObject.AddComponent<PathTwistDeformer>().Angle = 120f;
                host.RefreshDeformers();
            }
            for (int step = 0; step < 3; step++)
            {
                procedural.StepPathDeformation(Step);
                imported.StepPathDeformation(Step);
            }
            // The paths deform alike...
            Vector3[] proceduralLive = procedural.CaptureLivePathPositions();
            Vector3[] importedLive = imported.CaptureLivePathPositions();
            float moved = LargestDistance(importedLive, importedPath);
            Assert.That(moved, Is.GreaterThan(0.2f), "The deformers must have moved the tube.");
            Assert.That(LargestDistance(importedLive, proceduralLive), Is.LessThan(1e-3f));
            // ...and every imported point stays on the procedural surface: as far from its
            // deformed sample as the radius, and on the same ring.
            Vector3[] surface = FinalPositions(imported);
            Vector3[] proceduralSurface = FinalPositions(procedural);
            ImportedPathSet paths = asset.Content.paths;
            for (int point = 0; point < surface.Length; point++)
            {
                int sample = paths.skinIndices[point * 4];
                Assert.That(Vector3.Distance(surface[point], importedLive[sample]), Is.EqualTo(0.3f).Within(2e-3f),
                    $"point {point}");
                float nearest = proceduralSurface.Min(other => Vector3.Distance(surface[point], other));
                Assert.That(nearest, Is.LessThan(0.3f * 2f * Mathf.Sin(Mathf.PI / 12f) + 1e-3f), $"point {point}");
            }
        }

        // --- Helpers ----------------------------------------------------------------------

        /// <summary>Curve paths along X, one after the other, each sample a unit step on.</summary>
        private static ModelCurves Curves(params (ModelCurvePath description, int count)[] paths)
        {
            int total = paths.Sum(entry => entry.count);
            ModelCurves curves = new()
            {
                Positions = new float[total * 3],
                PathIds = new int[total],
                Responses = Enumerable.Repeat(1f, total).ToArray(),
                Offsets = new int[paths.Length],
                Counts = new int[paths.Length]
            };
            int sample = 0;
            for (int path = 0; path < paths.Length; path++)
            {
                curves.Paths.Add(paths[path].description);
                curves.Offsets[path] = sample;
                curves.Counts[path] = paths[path].count;
                for (int index = 0; index < paths[path].count; index++, sample++)
                {
                    float angle = paths[path].description.Closed ? index * Mathf.PI * 2f / paths[path].count : 0f;
                    curves.Positions[sample * 3] = paths[path].description.Closed ? Mathf.Cos(angle) : index;
                    curves.Positions[sample * 3 + 1] = path;
                    curves.Positions[sample * 3 + 2] = paths[path].description.Closed ? Mathf.Sin(angle) : 0f;
                    curves.PathIds[sample] = path;
                }
            }
            // An attached path starts on its parent's sample.
            for (int path = 0; path < paths.Length; path++)
            {
                ModelCurvePath description = paths[path].description;
                if (description.Parent < 0)
                    continue;
                int from = (curves.Offsets[description.Parent] + description.ParentSample) * 3;
                int to = curves.Offsets[path] * 3;
                for (int index = 0; index < curves.Counts[path]; index++)
                {
                    curves.Positions[to + index * 3] = curves.Positions[from] + 0f;
                    curves.Positions[to + index * 3 + 1] = curves.Positions[from + 1] + index;
                    curves.Positions[to + index * 3 + 2] = curves.Positions[from + 2];
                }
            }
            return curves;
        }
    }
}
