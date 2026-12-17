using System.Linq;
using NUnit.Framework;
using Sonosthesia.ModelImporter.Editor;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Tests
{
    public sealed class ModelBakerTests
    {
        [Test]
        public void Tetrahedron_WeldsToFourPointsFacingOutward()
        {
            ReactiveModelContent content = ModelBaker.Bake(ModelFixtures.Tetrahedron());

            Assert.That(content.report.valid, Is.True);
            Assert.That((content.PointCount, content.TriangleCount, content.edgeCount, content.regionCount),
                Is.EqualTo((4, 4, 6, 4)));
            Assert.That(content.closed, Is.True);
            Assert.That(content.RenderVertexCount, Is.EqualTo(12));
            Assert.That(content.report.smoothedPoints, Is.EqualTo(4), "Every corner joins three flat faces.");
            Assert.That(content.regions, Is.EquivalentTo(new uint[] { 0, 1, 2, 3 }));

            // Mirrored into Unity space: x changes sign.
            Assert.That(content.positions[0], Is.EqualTo(new Vector3(-1f, 1f, 1f)));
            foreach (Vector3Int triangle in content.triangles)
            {
                Vector3 a = content.positions[triangle.x];
                Vector3 b = content.positions[triangle.y];
                Vector3 c = content.positions[triangle.z];
                // Unity's front face: the same cross product, pointing outward.
                Assert.That(Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c), Is.GreaterThan(0f));
            }
            for (int point = 0; point < 4; point++)
            {
                Assert.That(Vector3.Dot(content.normals[point], content.positions[point].normalized),
                    Is.GreaterThan(0.99f), "Averaged face normals point along the corner.");
                Vector3 tangent = content.tangents[point];
                Assert.That(Mathf.Abs(Vector3.Dot(tangent, content.normals[point])), Is.LessThan(1e-4f));
                Assert.That(tangent.magnitude, Is.EqualTo(1f).Within(1e-4f));
            }
        }

        [Test]
        public void Directions_AreConvertedFromBlenderAxes()
        {
            ReactiveModelContent content = ModelBaker.Bake(ModelFixtures.Tetrahedron());
            Assert.That(content.TryFindAttribute("Up", out ImportedAttribute up), Is.True);
            Assert.That((up.domain, up.format), Is.EqualTo((AttributeDomain.Vertex, AttributeFormat.Float3)));
            Vector3[] values = (Vector3[])up.CreateArray();
            Assert.That(values, Has.All.EqualTo(Vector3.up), "Blender +Z is Unity +Y.");

            Assert.That(ModelBaker.BlenderToUnity(1f, 0f, 0f), Is.EqualTo(Vector3.left));
            Assert.That(ModelBaker.BlenderToUnity(0f, -1f, 0f), Is.EqualTo(Vector3.forward),
                "Blender's front (-Y) is Unity's forward.");
        }

        [Test]
        public void DataVectors_AreLeftAlone()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            ModelFixtures.Attribute(document, "_UP").Kind = "data";
            ReactiveModelContent content = ModelBaker.Bake(document);
            content.TryFindAttribute("Up", out ImportedAttribute up);
            Assert.That((Vector3[])up.CreateArray(), Has.All.EqualTo(new Vector3(0f, 0f, 1f)));
        }

        [Test]
        public void Displacements_AreConverted_AndKeepTheirLength()
        {
            // A displacement (a shape-key delta, a flow with a magnitude) turns like a
            // direction and keeps its length like a position difference.
            ModelDocument document = ModelFixtures.Tetrahedron();
            ModelAttribute attribute = ModelFixtures.Attribute(document, "_UP");
            attribute.Kind = "displacement";
            for (int index = 0; index < attribute.Values.Length; index += 3)
            {
                attribute.Values[index] = 0f;
                attribute.Values[index + 1] = -0.5f;
                attribute.Values[index + 2] = 2f;
            }
            ReactiveModelContent content = ModelBaker.Bake(document);
            content.TryFindAttribute("Up", out ImportedAttribute up);
            Assert.That(up.kind, Is.EqualTo("displacement"));
            Assert.That((Vector3[])up.CreateArray(), Has.All.EqualTo(new Vector3(0f, 2f, 0.5f)));
            Assert.That(ModelBaker.ConvertsAxes("displacement"), Is.True);
            Assert.That(ModelBaker.ConvertsAxes("data"), Is.False);
        }

        [Test]
        public void ManifestMismatch_IsAnError()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            document.Manifest.Edges = 7;
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("7 edges").And.Contain("6"));
        }

        [Test]
        public void InterpolatedPointIds_AreAnError()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            ModelFixtures.Attribute(document, "_POINT_ID").Values[5] = 1.5f;
            Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
        }

        [Test]
        public void PointIdsOnDifferentPositions_AreAnError()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            document.Positions[0] += 0.25f;
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("different positions"));
        }

        [Test]
        public void RegionThatVariesWithinATriangle_IsAnError()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            ModelFixtures.Attribute(document, "_REGION_ID").Values[1] = 3f;
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("_REGION_ID"));
        }

        [Test]
        public void FlippedTriangle_IsAnError()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            (document.Indices[0], document.Indices[1]) = (document.Indices[1], document.Indices[0]);
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("opposite ways"));
        }

        [Test]
        public void OpenSurface_MustMatchTheManifest()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            document.Indices = document.Indices.Take(9).ToArray();
            document.Manifest = new ModelManifest { Points = 4, Triangles = 3, Edges = 6, Regions = 3, Closed = true };
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("boundary"));

            document.Manifest.Closed = false;
            ReactiveModelContent content = ModelBaker.Bake(document);
            Assert.That((content.closed, content.report.boundaryEdges), Is.EqualTo((false, 3)));
        }

        [Test]
        public void ReservedAttributeIds_AreRejected()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            ModelAttribute up = ModelFixtures.Attribute(document, "_UP");
            up.Id = "Curvature";
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("Curvature"));
        }

        [Test]
        public void Fixture_BakesToTheBlenderCounts()
        {
            ReactiveModelContent content = ModelBaker.Bake(ModelReader.Read(ModelFixtures.BlobBytes()));
            ImportReport report = content.report;

            Assert.That((report.points, report.triangles, report.edges, report.regions, report.closed),
                Is.EqualTo((162, 320, 480, 4, true)));
            Assert.That(report.renderVertices, Is.GreaterThan(report.points));
            Assert.That(report.seamPoints, Is.GreaterThan(0), "The blob has a UV seam.");
            Assert.That(report.warnings.Any(warning => warning.Contains("UV seam")), Is.True);
            Assert.That(report.blender, Does.StartWith("5.2"));

            Assert.That(content.masses.Length, Is.EqualTo(162));
            Assert.That(content.masses.Min(), Is.GreaterThanOrEqualTo(1f));
            Assert.That(content.masses.Max(), Is.LessThanOrEqualTo(3f));
            Assert.That(content.deformationWeights.Length, Is.EqualTo(162));
            Assert.That(content.attributes.Select(attribute => attribute.id), Is.EquivalentTo(new[]
            {
                "Stiffness", "DistanceFromRoot", "FlowDirection", "Tint"
            }));

            // The lowest point is the distance source, and the recipe weights the base heaviest.
            content.TryFindAttribute("DistanceFromRoot", out ImportedAttribute distance);
            int lowest = 0;
            for (int point = 1; point < content.PointCount; point++)
            {
                if (content.positions[point].y < content.positions[lowest].y)
                    lowest = point;
            }
            Assert.That(distance.values[lowest], Is.EqualTo(0f));
            Assert.That(content.masses[lowest], Is.EqualTo(3f).Within(1e-4f));
            Assert.That(distance.hasRange && distance.unit == "metres", Is.True);
        }

        [Test]
        public void Fixture_IsOrientedForUnity()
        {
            ReactiveModelContent content = ModelBaker.Bake(ModelReader.Read(ModelFixtures.BlobBytes()));
            Vector3 centre = content.bounds.center;

            foreach (Vector3Int triangle in content.triangles)
            {
                Vector3 a = content.positions[triangle.x];
                Vector3 b = content.positions[triangle.y];
                Vector3 c = content.positions[triangle.z];
                Vector3 face = Vector3.Cross(b - a, c - a);
                Assert.That(Vector3.Dot(face, content.normals[triangle.x]), Is.GreaterThan(0f),
                    "Triangle winding and normals agree.");
            }

            // The recipe's flow is a swirl about Blender's vertical axis, built as
            // cross(up, position). A mirror reverses cross products, so in Unity the
            // same field is -cross(up, position): this ties the vector conversion to
            // the position conversion.
            content.TryFindAttribute("FlowDirection", out ImportedAttribute flow);
            Vector3[] directions = (Vector3[])flow.CreateArray();
            int outward = 0;
            int bitangentUp = 0;
            int counted = 0;
            for (int point = 0; point < content.PointCount; point++)
            {
                Vector3 radial = content.positions[point] - new Vector3(0f, content.positions[point].y, 0f);
                if (Vector3.Dot(content.normals[point], content.positions[point] - centre) > 0f)
                    outward++;
                if (radial.magnitude < 0.2f)
                    continue;
                Vector3 expected = -Vector3.Cross(Vector3.up, radial).normalized;
                Assert.That(Vector3.Dot(directions[point], expected), Is.GreaterThan(0.999f));

                // V runs up the blob, so the bitangent must point up too.
                Vector4 tangent = content.tangents[point];
                Vector3 bitangent = Vector3.Cross(content.normals[point], tangent) * tangent.w;
                counted++;
                if (bitangent.y > 0f)
                    bitangentUp++;
            }
            Assert.That(outward, Is.GreaterThan(content.PointCount * 9 / 10));
            Assert.That(bitangentUp, Is.GreaterThan(counted * 9 / 10), "Tangent handedness survives the mirror.");
        }
    }
}
