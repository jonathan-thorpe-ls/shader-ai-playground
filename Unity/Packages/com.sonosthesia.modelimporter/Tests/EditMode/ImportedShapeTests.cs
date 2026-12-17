using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sonosthesia.ModelImporter.Editor;
using Sonosthesia.ModelImporter.Format;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// Shape keys carried as point attributes (model importer phase 2, M12): reading, the
    /// checks against the manifest, and the deltas of the fixture against their closed form.
    /// </summary>
    public sealed class ImportedShapeTests
    {
        private const float Bulge = 0.1f;
        private static readonly Vector3 Lean = ModelBaker.BlenderToUnity(0.15f, 0f, 0f);

        private static ReactiveModelContent Shapes()
        {
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(ModelFixtures.ShapesAssetPath);
            Assert.That(asset, Is.Not.Null, "The .rglb importer did not produce an asset for the shapes fixture.");
            Assert.That(asset.IsValid, Is.True, string.Join("; ", asset.Report.errors));
            return asset.Content;
        }

        [Test]
        public void Fixture_ImportsBothShapes_AndKeepsThemOutOfTheAttributes()
        {
            ReactiveModelContent content = Shapes();
            ImportedShapeSet shapes = content.shapes;
            Assert.That(shapes.names, Is.EqualTo(new[] { "Bulge", "Lean" }));
            Assert.That(shapes.moving, Is.EqualTo(new[] { 40, 57 }));
            Assert.That(shapes.pointCount, Is.EqualTo(content.PointCount));
            Assert.That(shapes.deltas.Length, Is.EqualTo(2 * content.PointCount));
            Assert.That(shapes.largest[1], Is.EqualTo(0.15f).Within(1e-6f));
            Assert.That(shapes.Largest, Is.EqualTo(0.15f).Within(1e-6f));
            Assert.That(content.report.shapes, Is.EqualTo(2));
            Assert.That(content.report.profile, Is.EqualTo(1), "Shapes need no new profile.");
            Assert.That(content.attributes.Select(attribute => attribute.id),
                Has.None.StartsWith(ModelReader.ShapeIdPrefix));
            Assert.That(content.paths.HasPaths, Is.True, "The fixture keeps its armature.");

            Assert.That(shapes.IndexOf("Lean"), Is.EqualTo(1));
            Assert.That(shapes.IndexOf("Missing"), Is.EqualTo(-1));
            Assert.That(shapes.Deltas(1).Length, Is.EqualTo(content.PointCount));
        }

        [Test]
        public void Lean_IsOneSidewaysOffset_InUnityAxes()
        {
            ReactiveModelContent content = Shapes();
            int moving = 0;
            foreach (Vector3 delta in content.shapes.Deltas(1))
            {
                if (delta == Vector3.zero)
                    continue;
                moving++;
                Assert.That(Vector3.Distance(delta, Lean), Is.LessThan(1e-6f), $"delta {delta}");
            }
            Assert.That(moving, Is.EqualTo(57));
        }

        [Test]
        public void Bulge_IsRadial_ATenthOfTheRadius()
        {
            ReactiveModelContent content = Shapes();
            Assert.That(content.TryFindAttribute("BranchRadius", out ImportedAttribute radius), Is.True);
            int moving = 0;
            for (int point = 0; point < content.PointCount; point++)
            {
                Vector3 delta = content.shapes.Deltas(0)[point];
                if (delta == Vector3.zero)
                    continue;
                moving++;
                Assert.That(delta.magnitude, Is.EqualTo(Bulge * radius.values[point]).Within(1e-5f), $"point {point}");
                // Outwards: along the point's normal, which on a tube is nearly radial.
                Assert.That(Vector3.Dot(delta.normalized, content.normals[point]), Is.GreaterThan(0.95f),
                    $"point {point}");
            }
            Assert.That(moving, Is.EqualTo(40));
        }

        [Test]
        public void ShapesThatDisagreeWithTheManifest_AreRejectedWithAReason()
        {
            byte[] file = ModelFixtures.Bytes(ModelFixtures.ShapesAssetPath);
            Assert.DoesNotThrow(() => ModelBaker.Bake(ModelReader.Read(file)));

            static JObject Extras(JObject json) =>
                (JObject)json["meshes"].First(mesh => mesh["extras"]?[ModelReader.ExtrasKey] != null)["extras"][ModelReader.ExtrasKey];
            static JArray Shapes(JObject json) => (JArray)Extras(json)["manifest"]["shapes"];
            static JObject Lean(JObject json) => (JObject)Extras(json)["attributes"]["_SK_LEAN"];

            void Rejects(System.Action<JObject> edit, string reason)
            {
                ModelFormatException exception = Assert.Throws<ModelFormatException>(
                    () => ModelBaker.Bake(ModelReader.Read(ModelFixtures.Rewrite(file, edit))), reason);
                Assert.That(exception.Message, Does.Contain(reason));
            }

            Rejects(json => Shapes(json)[1]["moving"] = 56, "Blender counted 56");
            Rejects(json => Shapes(json)[0]["largest"] = 0.5, "Blender measured");
            Rejects(json => Shapes(json).RemoveAt(1), "the manifest lists 1");
            Rejects(json => Shapes(json)[1]["name"] = "Bulge", "twice");
            Rejects(json => Lean(json)["kind"] = "data", "kind 'displacement'");
            Rejects(json => Lean(json)["shape"] = "Tilt", "has id 'Shape.Lean'");
            Rejects(json => Lean(json).Remove("role"), "has no shape role");
        }
    }
}
