using System.Linq;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using Sonosthesia.ModelImporter.Format;

namespace Sonosthesia.ModelImporter.Tests
{
    public sealed class ModelReaderTests
    {
        [Test]
        public void Fixture_ReadsStreamsAttributesAndManifest()
        {
            ModelDocument document = ModelReader.Read(ModelFixtures.BlobBytes());

            Assert.That(document.Profile, Is.EqualTo(1));
            Assert.That(document.Name, Is.EqualTo("FixtureBlob"));
            Assert.That(document.Exporter, Is.Not.Empty);
            Assert.That(document.Generator, Does.Contain("glTF"));
            Assert.That(document.RenderVertexCount, Is.GreaterThan(162), "Regions and the UV seam split points.");
            Assert.That(document.Positions.Length, Is.EqualTo(document.RenderVertexCount * 3));
            Assert.That(document.Normals.Length, Is.EqualTo(document.RenderVertexCount * 3));
            Assert.That(document.Tangents.Length, Is.EqualTo(document.RenderVertexCount * 4));
            Assert.That(document.Coordinates.Length, Is.EqualTo(document.RenderVertexCount * 2));
            Assert.That(document.Indices.Length, Is.EqualTo(320 * 3));

            Assert.That(document.Attributes.Select(attribute => attribute.Id), Is.EquivalentTo(new[]
            {
                "PointId", "Mass", "DeformationWeight", "Stiffness", "DistanceFromRoot", "FlowDirection",
                "Tint", "RegionId"
            }));
            ModelAttribute flow = ModelFixtures.Attribute(document, "_FLOW_DIRECTION");
            Assert.That((flow.Width, flow.Kind, flow.Format), Is.EqualTo((3, "direction", "Float3")));
            ModelAttribute stiffness = ModelFixtures.Attribute(document, "_STIFFNESS");
            Assert.That((stiffness.HasRange, stiffness.Minimum, stiffness.Maximum, stiffness.Unit),
                Is.EqualTo((true, 0f, 1f, "normalised")));
            Assert.That(document.FindRole(ModelRoles.RegionId).Domain, Is.EqualTo("Primitive"));

            ModelManifest manifest = document.Manifest;
            Assert.That((manifest.Points, manifest.Triangles, manifest.Edges, manifest.Regions, manifest.Closed),
                Is.EqualTo((162, 320, 480, 4, true)));
        }

        [Test]
        public void NotGlb_IsRejectedWithAReason()
        {
            ModelFormatException exception = Assert.Throws<ModelFormatException>(
                () => ModelReader.Read(new byte[64]));
            Assert.That(exception.Message, Does.Contain("magic"));
        }

        [Test]
        public void TruncatedFile_IsRejected()
        {
            byte[] bytes = ModelFixtures.BlobBytes();
            byte[] truncated = bytes.Take(bytes.Length / 2).ToArray();
            Assert.Throws<ModelFormatException>(() => ModelReader.Read(truncated));
        }

        [Test]
        public void GlbWithoutModelExtras_IsRejected()
        {
            byte[] plain = ModelFixtures.Glb(
                "{\"asset\":{\"version\":\"2.0\"},\"nodes\":[{\"mesh\":0}]," +
                "\"meshes\":[{\"primitives\":[{\"attributes\":{}}]}]}");
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelReader.Read(plain));
            Assert.That(exception.Message, Does.Contain("sonosthesia_rgeo"));
        }

        [Test]
        public void UnsupportedProfileAndRequiredExtensions_AreRejected()
        {
            const string mesh =
                "\"nodes\":[{\"mesh\":0}],\"meshes\":[{\"extras\":{\"sonosthesia_rgeo\":{\"profile\":7}}," +
                "\"primitives\":[{\"attributes\":{}}]}]";
            ModelFormatException profile = Assert.Throws<ModelFormatException>(
                () => ModelReader.Read(ModelFixtures.Glb("{\"asset\":{\"version\":\"2.0\"}," + mesh + "}")));
            Assert.That(profile.Message, Does.Contain("profile 7"));

            ModelFormatException extension = Assert.Throws<ModelFormatException>(
                () => ModelReader.Read(ModelFixtures.Glb(
                    "{\"asset\":{\"version\":\"2.0\"},\"extensionsRequired\":[\"KHR_draco_mesh_compression\"]," +
                    mesh + "}")));
            Assert.That(extension.Message, Does.Contain("KHR_draco_mesh_compression"));
        }

        [Test]
        public void TransformedMeshNode_IsRejected()
        {
            byte[] moved = ModelFixtures.Glb(
                "{\"asset\":{\"version\":\"2.0\"},\"nodes\":[{\"mesh\":0,\"name\":\"Moved\"," +
                "\"translation\":[0,2,0]}],\"meshes\":[{\"extras\":{\"sonosthesia_rgeo\":{\"profile\":1}}," +
                "\"primitives\":[{\"attributes\":{}}]}]}");
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelReader.Read(moved));
            Assert.That(exception.Message, Does.Contain("Moved"));
        }

        [Test]
        public void SkinnedFixture_ReadsJointsAndInfluences()
        {
            ModelDocument document = ModelReader.Read(ModelFixtures.Bytes(ModelFixtures.TentacleAssetPath));

            Assert.That(document.Manifest.Joints, Is.EqualTo(6));
            ModelSkin skin = document.Skin;
            Assert.That(skin, Is.Not.Null);
            Assert.That(skin.Joints.Select(joint => joint.Name), Is.EqualTo(new[]
            {
                "spine.000", "spine.001", "spine.002", "spine.003", "spine.004", "spine.005"
            }));
            Assert.That(skin.Joints.Select(joint => joint.Parent), Is.EqualTo(new[] { -1, 0, 1, 2, 3, 4 }));
            Assert.That(skin.Joints.All(joint => joint.Chain == "spine" && joint.Length > 0f), Is.True);
            Assert.That(skin.Joints.Select(joint => joint.HasHeadResponse),
                Is.EqualTo(new[] { true, false, false, false, false, false }));
            Assert.That(skin.Joints[0].HeadResponse, Is.Zero);
            Assert.That(skin.Joints[5].Response, Is.EqualTo(1f));
            // A connected bone sits at its parent's tail: (0, length, 0) in the parent.
            Assert.That(skin.Joints[1].Translation[1], Is.EqualTo(skin.Joints[0].Length).Within(1e-5f));

            Assert.That(skin.JointIndices.Length, Is.EqualTo(document.RenderVertexCount * 4));
            Assert.That(skin.JointWeights.Length, Is.EqualTo(document.RenderVertexCount * 4));
            for (int vertex = 0; vertex < document.RenderVertexCount; vertex++)
            {
                float sum = 0f;
                for (int slot = 0; slot < 4; slot++)
                    sum += skin.JointWeights[vertex * 4 + slot];
                Assert.That(sum, Is.EqualTo(1f).Within(1e-4f), $"vertex {vertex}");
            }

            Assert.That(ModelReader.Read(ModelFixtures.BlobBytes()).Skin, Is.Null);
        }

        [Test]
        public void MalformedSkins_AreRejectedWithAReason()
        {
            byte[] file = ModelFixtures.Bytes(ModelFixtures.TentacleAssetPath);
            static JObject Joint(JObject json, string name) =>
                (JObject)json["nodes"].First(node => (string)node["name"] == name);

            ModelFormatException length = Assert.Throws<ModelFormatException>(() => ModelReader.Read(
                ModelFixtures.Rewrite(file, json => ((JObject)Joint(json, "spine.002")["extras"]).Remove("rgeo_length"))));
            Assert.That(length.Message, Does.Contain("spine.002").And.Contain("rgeo_length"));

            ModelFormatException scale = Assert.Throws<ModelFormatException>(() => ModelReader.Read(
                ModelFixtures.Rewrite(file, json => Joint(json, "spine.001")["scale"] = new JArray(2f, 1f, 1f))));
            Assert.That(scale.Message, Does.Contain("spine.001").And.Contain("scaled"));

            ModelFormatException response = Assert.Throws<ModelFormatException>(() => ModelReader.Read(
                ModelFixtures.Rewrite(file, json => Joint(json, "spine.003")["extras"]["rgeo_response"] = 1.5f)));
            Assert.That(response.Message, Does.Contain("rgeo_response"));

            ModelFormatException rig = Assert.Throws<ModelFormatException>(() => ModelReader.Read(
                ModelFixtures.Rewrite(file, json =>
                    Joint(json, "FixtureTentacleRig")["translation"] = new JArray(0f, 1f, 0f))));
            Assert.That(rig.Message, Does.Contain("FixtureTentacleRig"));

            ModelFormatException unskinned = Assert.Throws<ModelFormatException>(() => ModelReader.Read(
                ModelFixtures.Rewrite(file, json => Joint(json, "FixtureTentacle").Remove("skin"))));
            Assert.That(unskinned.Message, Does.Contain("no skin"));
        }
    }
}
