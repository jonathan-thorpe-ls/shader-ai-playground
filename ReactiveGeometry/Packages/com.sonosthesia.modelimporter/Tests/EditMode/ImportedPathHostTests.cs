using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>Imported models with bone chains, running the path pipeline on the GPU.</summary>
    public sealed class ImportedPathHostTests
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

        [Test]
        public void SkinnedModel_IsPathBoundAndReproducesItsRestPose()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.TentacleAssetPath);
            ImportedModelGeneratorSettings settings = new(asset);
            Assert.That(settings.IsPathBound, Is.True);
            ProceduralMeshRenderer host = Host("Imported Tentacle", settings);

            Assert.That(host.PathDeformation, Is.Not.Null);
            Assert.That(host.Simulation, Is.Null);
            Assert.That(host.PathCount, Is.EqualTo(1));
            Assert.That(host.PathData.SampleCount, Is.EqualTo(7));
            Assert.That(host.PathData.Paths[0].Inextensible, Is.True, "Length is preserved unless turned off.");
            Assert.That(TopologyValidator.Validate(host.Resource), Is.Empty);

            host.StepPathDeformation(Step);
            Assert.That(LargestDistance(FinalPositions(host), asset.Content.positions), Is.LessThan(1e-5f),
                "With nothing deforming it, the model is exactly as it was modelled.");
        }

        [Test]
        public void FirstSmallDeformation_DoesNotMakeTheSurfaceJump()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            // The pipeline copies rest frames while nothing contributes and rebuilds
            // them from live positions as soon as something does. If the importer's
            // rest frames were not the ones that rebuild produces, a contribution of a
            // tenth of a millimetre would move the surface by centimetres.
            ReactiveModelAsset asset = Load(ModelFixtures.TentacleAssetPath);
            foreach (bool preserveLength in new[] { false, true })
            {
                ProceduralMeshRenderer host = Host(
                    $"Imported Tentacle {preserveLength}",
                    new ImportedModelGeneratorSettings(asset, preserveLength: preserveLength));
                PathOffsetDeformer offset = host.gameObject.AddComponent<PathOffsetDeformer>();
                offset.Offset = new Vector3(1e-4f, 0f, 0f);
                host.RefreshDeformers();
                host.StepPathDeformation(Step);

                Vector3[] live = host.CaptureLivePathPositions();
                Assert.That(Vector3.Distance(live[6], host.PathData.Positions[6]), Is.GreaterThan(5e-5f),
                    "The deformer must have reached the path, or this test proves nothing.");
                Assert.That(LargestDistance(FinalPositions(host), asset.Content.positions), Is.LessThan(1e-3f),
                    $"preserveLength {preserveLength}");
            }
        }

        [Test]
        public void Offset_MovesEachSampleByItsResponse()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.TentacleAssetPath);
            ProceduralMeshRenderer host = Host(
                "Imported Tentacle", new ImportedModelGeneratorSettings(asset, preserveLength: false));
            PathOffsetDeformer offset = host.gameObject.AddComponent<PathOffsetDeformer>();
            offset.Offset = new Vector3(0f, 0f, 0.5f);
            host.RefreshDeformers();
            host.StepPathDeformation(Step);

            Vector3[] rest = host.PathData.Positions;
            Vector3[] live = host.CaptureLivePathPositions();
            float[] responses = asset.Content.paths.sampleResponses;
            for (int sample = 0; sample < rest.Length; sample++)
                Assert.That(Vector3.Distance(live[sample], rest[sample] + offset.Offset * responses[sample]),
                    Is.LessThan(1e-4f), $"sample {sample}");
            Assert.That(Vector3.Distance(live[0], rest[0]), Is.LessThan(1e-6f), "The base is held.");
        }

        [Test]
        public void BranchingModel_FollowsItsTrunk()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.CoralAssetPath);
            ProceduralMeshRenderer host = Host("Imported Coral", new ImportedModelGeneratorSettings(asset));
            Assert.That(host.PathCount, Is.EqualTo(3));
            Assert.That(host.PathData.MaximumDepth, Is.EqualTo(1));
            Assert.That(TopologyValidator.Validate(host.Resource), Is.Empty);

            host.StepPathDeformation(Step);
            Assert.That(LargestDistance(FinalPositions(host), asset.Content.positions), Is.LessThan(1e-5f),
                "Undeformed, the model is exactly as it was modelled.");

            PathBendDeformer bend = host.gameObject.AddComponent<PathBendDeformer>();
            bend.Angle = 1e-3f;
            host.RefreshDeformers();
            host.StepPathDeformation(Step);
            Assert.That(LargestDistance(FinalPositions(host), asset.Content.positions), Is.LessThan(1e-3f),
                "A bend of a thousandth of a degree must not make the surface jump.");

            bend.Angle = 40f;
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

            // Segments keep their length while the trunk bends.
            for (int path = 0; path < paths.PathCount; path++)
            {
                int offset = paths.pathSampleOffsets[path];
                for (int sample = offset + 1; sample < offset + paths.pathSampleCounts[path]; sample++)
                    Assert.That(Vector3.Distance(live[sample], live[sample - 1]),
                        Is.EqualTo(Vector3.Distance(rest[sample], rest[sample - 1])).Within(1e-3f),
                        $"segment ending at sample {sample}");
            }

            foreach (Vector3 position in FinalPositions(host))
                Assert.That(float.IsFinite(position.x + position.y + position.z), Is.True);
        }

        [Test]
        public void UsePathsOff_RunsTheSimulationInstead()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.TentacleAssetPath);
            ImportedModelGeneratorSettings settings = new(asset, usePaths: false);
            Assert.That(settings.IsPathBound, Is.False);
            ProceduralMeshRenderer host = Host("Imported Tentacle", settings);
            Assert.That(host.PathDeformation, Is.Null);
            Assert.That(host.Simulation, Is.Not.Null);
        }

        [Test]
        public void ImportedTube_DeformsLikeAProceduralTube()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ParametricGeometrySettings tube = ParametricGeometrySettings.Default;
            tube.uSegments = 16;
            tube.vSegments = 12;
            tube.curveLength = 4f;
            tube.tubeRadius = 0.3f;
            ProceduralMeshRenderer procedural = Host(
                "Procedural Tube", new ParametricGeneratorSettings(ParametricGeometryType.LineTube, tube));
            ReactiveModelAsset asset = Load(ModelFixtures.TubeAssetPath);
            // A procedural tube does not preserve length, so neither does this one.
            ProceduralMeshRenderer imported = Host(
                "Imported Tube", new ImportedModelGeneratorSettings(asset, preserveLength: false));

            // The same samples, in the same order.
            Vector3[] proceduralPath = procedural.PathData.Positions;
            Vector3[] importedPath = imported.PathData.Positions;
            Assert.That(importedPath.Length, Is.EqualTo(proceduralPath.Length));
            Assert.That(LargestDistance(importedPath, proceduralPath), Is.LessThan(1e-4f));

            // The same vertices, in a different order: pair them by rest position.
            procedural.StepPathDeformation(0f);
            imported.StepPathDeformation(0f);
            Vector3[] proceduralRest = FinalPositions(procedural);
            Vector3[] importedRest = FinalPositions(imported);
            Assert.That(importedRest.Length, Is.EqualTo(proceduralRest.Length));
            int[] partner = new int[importedRest.Length];
            HashSet<int> taken = new();
            for (int vertex = 0; vertex < importedRest.Length; vertex++)
            {
                int nearest = 0;
                for (int candidate = 1; candidate < proceduralRest.Length; candidate++)
                {
                    if (Vector3.Distance(importedRest[vertex], proceduralRest[candidate]) <
                        Vector3.Distance(importedRest[vertex], proceduralRest[nearest]))
                        nearest = candidate;
                }
                Assert.That(Vector3.Distance(importedRest[vertex], proceduralRest[nearest]), Is.LessThan(1e-4f),
                    $"vertex {vertex} has no procedural counterpart");
                Assert.That(taken.Add(nearest), Is.True, $"vertex {vertex} shares its counterpart");
                partner[vertex] = nearest;
            }

            // The same deformers on both: a bend, a travelling wave and a twist.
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

            Vector3[] proceduralLive = FinalPositions(procedural);
            Vector3[] importedLive = FinalPositions(imported);
            float moved = 0f;
            float apart = 0f;
            for (int vertex = 0; vertex < importedLive.Length; vertex++)
            {
                moved = Mathf.Max(moved, Vector3.Distance(importedLive[vertex], importedRest[vertex]));
                apart = Mathf.Max(apart, Vector3.Distance(importedLive[vertex], proceduralLive[partner[vertex]]));
            }
            Assert.That(moved, Is.GreaterThan(0.2f), "The deformers must have moved the tube.");
            Assert.That(apart, Is.LessThan(1e-3f), "Imported and procedural tubes must deform alike.");
        }
    }
}
