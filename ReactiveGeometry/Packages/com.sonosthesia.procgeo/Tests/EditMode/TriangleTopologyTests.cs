using System;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    public sealed class TriangleTopologyTests
    {
        private static readonly Vector3Int[] Tetrahedron =
        {
            new(0, 2, 1), new(0, 1, 3), new(0, 3, 2), new(1, 2, 3)
        };

        [Test]
        public void ClosedSurface_CountsEdgesAndIsAcceptable()
        {
            TriangleTopologySummary summary = TriangleTopology.Analyse(Tetrahedron, 4);
            Assert.That(summary.EdgeCount, Is.EqualTo(6));
            Assert.That(summary.Closed, Is.True);
            Assert.That(summary.Acceptable, Is.True);
            Assert.That(summary.InconsistentEdgeCount, Is.Zero);
            Assert.That(summary.FirstNonManifoldEdge, Is.EqualTo(new Vector2Int(-1, -1)));
            Assert.That(summary.FirstDegenerateTriangle, Is.EqualTo(-1));
        }

        [Test]
        public void OpenSurface_CountsBoundaryEdges()
        {
            Vector3Int[] strip = { new(0, 1, 2), new(2, 1, 3) };
            TriangleTopologySummary summary = TriangleTopology.Analyse(strip, 4);
            Assert.That((summary.EdgeCount, summary.BoundaryEdgeCount), Is.EqualTo((5, 4)));
            Assert.That(summary.Closed, Is.False);
            Assert.That(summary.Acceptable, Is.True);
        }

        [Test]
        public void Problems_AreCountedAndLocated()
        {
            // Three triangles on edge 0-1, one degenerate triangle, one unused vertex.
            Vector3Int[] fan = { new(0, 1, 2), new(1, 0, 3), new(0, 1, 4), new(5, 5, 2) };
            TriangleTopologySummary summary = TriangleTopology.Analyse(fan, 7);
            Assert.That(summary.NonManifoldEdgeCount, Is.EqualTo(1));
            Assert.That(summary.FirstNonManifoldEdge, Is.EqualTo(new Vector2Int(0, 1)));
            Assert.That((summary.DegenerateTriangleCount, summary.FirstDegenerateTriangle), Is.EqualTo((1, 3)));
            Assert.That(summary.UnusedVertexCount, Is.EqualTo(1),
                "Vertex 6 is unused; vertex 5 is referenced, if only by the degenerate triangle.");
            Assert.That(summary.Acceptable, Is.False);
        }

        [Test]
        public void FlippedTriangle_IsInconsistent()
        {
            Vector3Int[] flipped = (Vector3Int[])Tetrahedron.Clone();
            flipped[0] = new Vector3Int(0, 1, 2);
            TriangleTopologySummary summary = TriangleTopology.Analyse(flipped, 4);
            Assert.That(summary.InconsistentEdgeCount, Is.EqualTo(3));
            Assert.That(summary.EdgeCount, Is.EqualTo(6));
        }

        [Test]
        public void MissingVertex_Throws()
        {
            Assert.Throws<ArgumentException>(
                () => TriangleTopology.Analyse(new[] { new Vector3Int(0, 1, 9) }, 3));
        }

        [Test]
        public void CpuGeometry_AcceptsAnyFormatAndDomain()
        {
            Vector3[] positions = { Vector3.zero, Vector3.right, Vector3.up };
            CpuGeometryData data = new(
                "Triangle", positions, new Vector3[3], new Vector4[3], new Vector2[3],
                new[] { new Vector3Int(0, 1, 2) }, new uint[1], 3, 2, 2, default, false);

            AttributeMetadata metadata = new(-1f, 1f, "metres", "test");
            data.AddVertexAttribute(new AttributeId("Flow"), new Vector3[3]);
            data.AddVertexAttribute(new AttributeId("Bands"), new Vector4[3]);
            data.AddAttribute(
                new AttributeDescriptor(new AttributeId("FaceValue"), AttributeDomain.Primitive,
                    AttributeFormat.Float, metadata: metadata),
                new float[1]);
            data.AddAttribute(
                new AttributeDescriptor(new AttributeId("RegionTint"), AttributeDomain.Region, AttributeFormat.Float4),
                new Vector4[2]);

            Assert.Throws<ArgumentException>(() => data.AddAttribute(
                    new AttributeDescriptor(new AttributeId("WrongType"), AttributeDomain.Vertex, AttributeFormat.Float3),
                    new float[3]),
                "The element type must match the format.");
            Assert.Throws<ArgumentException>(() => data.AddAttribute(
                    new AttributeDescriptor(new AttributeId("WrongCount"), AttributeDomain.Primitive, AttributeFormat.Float),
                    new float[3]),
                "The length must match the domain.");

            GeometryLayout layout = data.CreateLayout();
            AttributeDescriptor face = null;
            foreach (AttributeDescriptor descriptor in layout.Attributes)
            {
                if (descriptor.Id.Value == "FaceValue")
                    face = descriptor;
            }
            Assert.That(face, Is.Not.Null);
            Assert.That((face.Metadata.HasRange, face.Metadata.Minimum, face.Metadata.Maximum, face.Metadata.Unit),
                Is.EqualTo((true, -1f, 1f, "metres")));
            Assert.Throws<ArgumentException>(() => new AttributeMetadata(1f, 0f));
        }
    }
}
