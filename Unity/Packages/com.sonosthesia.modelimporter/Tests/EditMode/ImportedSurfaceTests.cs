using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// The surface stage on imported models (phase 2, M7): a model with neither paths
    /// nor regions runs vertex deformers on its rest surface when its settings ask for it.
    /// </summary>
    public sealed class ImportedSurfaceTests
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
            GameObject hostObject = new("Surface Host");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(settings);
            Assert.That(host.GenerationError, Is.Null);
            return host;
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

        [Test]
        public void Blob_RunsVertexNormalOffsetDeformerInSurfaceMode()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset blob = Load(ModelFixtures.BlobAssetPath);
            ImportedModelGeneratorSettings settings = new(blob) { useSurface = true };
            Assert.That(settings.UsesSurfaceStage, Is.True);
            ProceduralMeshRenderer host = Host(settings);
            Assert.That(host.SurfaceDeformation, Is.Not.Null);
            Assert.That(host.Simulation, Is.Null, "The surface stage replaces the simulation.");
            Assert.That(host.PathDeformation, Is.Null);
            Assert.That(host.RegionDeformation, Is.Null);

            // At rest the mesh is the model.
            Vector3[] rest = blob.Content.positions;
            Vector3[] normals = blob.Content.normals;
            Vector3[] positions = LivePositions(host);
            for (int point = 0; point < rest.Length; point++)
                Assert.That(Vector3.Distance(positions[point], rest[point]), Is.LessThan(1e-5f), $"Rest {point}");

            VertexNormalOffsetDeformer deformer = host.gameObject.AddComponent<VertexNormalOffsetDeformer>();
            deformer.Amplitude = 0.05f;
            host.RefreshDeformers();
            host.StepSurfaceDeformation(0.1f);
            Assert.That(host.SurfaceDeformationTime, Is.EqualTo(0.1f).Within(1e-6f));
            positions = LivePositions(host);
            int moved = 0;
            for (int point = 0; point < rest.Length; point++)
            {
                Vector3 offset = positions[point] - rest[point];
                Assert.That(offset.magnitude, Is.LessThanOrEqualTo(0.05f + 1e-5f), $"Point {point}");
                // The offset runs along the model's normal.
                Assert.That(Vector3.Cross(offset, normals[point]).magnitude, Is.LessThan(1e-4f), $"Along {point}");
                if (offset.magnitude > 1e-3f)
                    moved++;
            }
            Assert.That(moved, Is.GreaterThan(rest.Length / 2), "Most points move.");

            host.ResetSurfaceDeformation();
            Assert.That(host.SurfaceDeformationTime, Is.Zero);
            deformer.enabled = false;
            host.StepSurfaceDeformation(0f);
            positions = LivePositions(host);
            for (int point = 0; point < rest.Length; point++)
                Assert.That(Vector3.Distance(positions[point], rest[point]), Is.LessThan(1e-5f), $"Back at rest {point}");
        }

        [Test]
        public void SurfaceStage_GivesWayToPathsAndRegions_AndIsOffByDefault()
        {
            ReactiveModelAsset blob = Load(ModelFixtures.BlobAssetPath);
            ReactiveModelAsset tentacle = Load(ModelFixtures.TentacleAssetPath);
            ReactiveModelAsset shell = Load(ModelFixtures.ShellAssetPath);
            Assert.That(new ImportedModelGeneratorSettings(blob).UsesSurfaceStage, Is.False, "Off by default");
            Assert.That(new ImportedModelGeneratorSettings(tentacle) { useSurface = true }.UsesSurfaceStage,
                Is.False, "Paths come first");
            Assert.That(new ImportedModelGeneratorSettings(tentacle) { useSurface = true, usePaths = false }
                .UsesSurfaceStage, Is.True);
            Assert.That(new ImportedModelGeneratorSettings(shell) { useSurface = true, useRegions = true }
                .UsesSurfaceStage, Is.False, "Regions come before the surface");
            Assert.That(new ImportedModelGeneratorSettings(shell) { useSurface = true }.UsesSurfaceStage, Is.True);
        }
    }
}
