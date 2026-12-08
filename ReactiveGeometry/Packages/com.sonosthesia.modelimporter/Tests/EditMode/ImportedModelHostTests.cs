using System.Linq;
using NUnit.Framework;
using Sonosthesia.ModelImporter.Editor;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Tests
{
    public sealed class ImportedModelHostTests
    {
        private GameObject _hostObject;

        [TearDown]
        public void TearDown()
        {
            if (_hostObject != null)
                Object.DestroyImmediate(_hostObject);
        }

        private static ReactiveModelAsset LoadBlob()
        {
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(ModelFixtures.BlobAssetPath);
            Assert.That(asset, Is.Not.Null, "The .rglb importer did not produce an asset.");
            return asset;
        }

        private ProceduralMeshRenderer Generate(ReactiveModelAsset asset)
        {
            _hostObject = new GameObject("Imported Model Host");
            ProceduralMeshRenderer host = _hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(new ImportedModelGeneratorSettings(asset));
            return host;
        }

        [Test]
        public void Importer_ProducesAValidAssetWithAReport()
        {
            ReactiveModelAsset asset = LoadBlob();
            Assert.That(asset.IsValid, Is.True, string.Join("; ", asset.Report.errors));
            Assert.That(AssetDatabase.GetMainAssetTypeAtPath(ModelFixtures.BlobAssetPath),
                Is.EqualTo(typeof(ReactiveModelAsset)));
            Assert.That(asset.Content.PointCount, Is.EqualTo(162));
            Assert.That(ReactiveModelAssetEditor.Summary(asset.Content), Does.Contain("Points: 162"));
            Assert.That(ReactiveModelAssetEditor.AttributeTable(asset.Content), Does.Contain("FlowDirection"));
        }

        [Test]
        public void Host_GeneratesSimulatesAndExposesImportedAttributes()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = LoadBlob();
            ProceduralMeshRenderer host = Generate(asset);

            Assert.That(host.GenerationError, Is.Null);
            Assert.That(host.IsGenerated, Is.True);
            Assert.That((host.VertexCount, host.TriangleCount), Is.EqualTo((162, 320)));
            Assert.That(host.Simulation, Is.Not.Null, "An imported model without paths can be simulated.");
            Assert.That(host.PathDeformation, Is.Null);

            GeometryResource resource = host.Resource;
            Assert.That(resource.Layout.EdgeCapacity, Is.EqualTo(480));
            Assert.That(resource.Layout.RegionCount, Is.EqualTo(4));

            AttributeSet.Entry stiffness = resource.Attributes.Require(new AttributeId("Stiffness"));
            Assert.That((stiffness.Descriptor.Domain, stiffness.Descriptor.Format),
                Is.EqualTo((AttributeDomain.Vertex, AttributeFormat.Float)));
            Assert.That(stiffness.Descriptor.Metadata.HasRange, Is.True);
            Assert.That(stiffness.Descriptor.Metadata.Unit, Is.EqualTo("normalised"));
            Assert.That(stiffness.Descriptor.Metadata.Producer, Is.EqualTo("model:FixtureBlob"));
            Assert.That(resource.Attributes.Require(new AttributeId("FlowDirection")).Descriptor.Format,
                Is.EqualTo(AttributeFormat.Float3));
            Assert.That(resource.Attributes.Require(new AttributeId("Tint")).Descriptor.Format,
                Is.EqualTo(AttributeFormat.Float4));

            // What reached the GPU is what the file held.
            float[] masses = new float[162];
            resource.Attributes.Require(AttributeIds.Mass).Buffer.GetData(masses);
            Assert.That(masses, Is.EqualTo(asset.Content.masses));
            Vector3[] flow = new Vector3[162];
            resource.Attributes.Require(new AttributeId("FlowDirection")).Buffer.GetData(flow);
            asset.Content.TryFindAttribute("FlowDirection", out ImportedAttribute imported);
            Assert.That(flow, Is.EqualTo((Vector3[])imported.CreateArray()));
            uint[] regions = new uint[320];
            resource.Attributes.Require(AttributeIds.RegionId).Buffer.GetData(regions);
            Assert.That(regions.Distinct().Count(), Is.EqualTo(4));

            Assert.That(TopologyValidator.Validate(resource), Is.Empty);

            host.ApplyImpulse(0, Vector3.up, 1f);
            host.SingleStepSimulation();
            Assert.That(host.ReadSimulationStatus().InvalidValueCount, Is.Zero);
        }

        [Test]
        public void DebugAttribute_UsesTheImportedRange()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ProceduralMeshRenderer host = Generate(LoadBlob());
            host.SetDebugAttribute(new AttributeId("DistanceFromRoot"));
            Material material = _hostObject.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(material.shader.name, Is.EqualTo("Sonosthesia/ProcGeo/AttributeDebug"));
            LoadBlob().Content.TryFindAttribute("DistanceFromRoot", out ImportedAttribute distance);
            Assert.That(material.GetFloat("_DebugRange"), Is.EqualTo(distance.maximum).Within(1e-4f));
            host.ShowLitMaterial();
        }

        [Test]
        public void MissingOrRejectedModel_ReportsWhy()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            _hostObject = new GameObject("Imported Model Host");
            ProceduralMeshRenderer host = _hostObject.AddComponent<ProceduralMeshRenderer>();
            Assert.Throws<GeometryGenerationException>(
                () => host.SetGeneratorSettings(new ImportedModelGeneratorSettings()));
            Assert.That(host.GenerationError, Does.Contain("No model"));
            Assert.That(host.IsGenerated, Is.False);

            ReactiveModelAsset rejected = ScriptableObject.CreateInstance<ReactiveModelAsset>();
            rejected.name = "Rejected";
            rejected.SetContent(ModelBaker.Failed("Rejected", "it has two materials"));
            try
            {
                GeometryGenerationException exception = Assert.Throws<GeometryGenerationException>(
                    () => host.SetGeneratorSettings(new ImportedModelGeneratorSettings(rejected)));
                Assert.That(exception.Message, Does.Contain("two materials"));
            }
            finally
            {
                Object.DestroyImmediate(rejected);
            }
        }

        [Test]
        public void SyntheticContent_GeneratesWithoutAFile()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = ScriptableObject.CreateInstance<ReactiveModelAsset>();
            asset.SetContent(ModelBaker.Bake(ModelFixtures.Tetrahedron()));
            try
            {
                ProceduralMeshRenderer host = Generate(asset);
                Assert.That(host.IsGenerated, Is.True);
                Assert.That((host.VertexCount, host.TriangleCount), Is.EqualTo((4, 4)));
                Assert.That(host.Resource.Attributes.TryGet(new AttributeId("Up"), out _), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(_hostObject);
                Object.DestroyImmediate(asset);
            }
        }
    }
}
