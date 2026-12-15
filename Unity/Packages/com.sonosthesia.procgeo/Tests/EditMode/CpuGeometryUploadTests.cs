using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    public sealed class CpuGeometryUploadTests
    {
        [Test]
        public void UploadWritesMeshStreamsAttributesHeaderAndDrawArgs()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            TetrahedronGenerator generator = new();
            using GeometryResource resource = new(generator.Plan());
            using (GeometryCommandScheduler scheduler = new("Cpu Upload Test"))
            {
                scheduler.Record(command =>
                {
                    generator.Record(command, resource);
                    new TopologyBuilder().Record(command, resource);
                    new AttributeProcessor().Record(command, resource);
                    new GeometryValidator().Record(command, resource);
                });
                scheduler.ExecuteOnce();
            }

            CpuGeometryData data = generator.Geometry;
            float[] dynamicVertices = Read<float>(resource.Live.DynamicVertices, data.VertexCount * 6);
            float[] staticVertices = Read<float>(resource.StaticVertices, data.VertexCount * 6);
            for (int i = 0; i < data.VertexCount; i++)
            {
                Vector3 position = new(dynamicVertices[i * 6], dynamicVertices[i * 6 + 1], dynamicVertices[i * 6 + 2]);
                Vector3 normal = new(dynamicVertices[i * 6 + 3], dynamicVertices[i * 6 + 4], dynamicVertices[i * 6 + 5]);
                Vector2 uv = new(staticVertices[i * 6 + 4], staticVertices[i * 6 + 5]);
                Assert.That(Vector3.Distance(position, data.Positions[i]), Is.LessThan(1e-6f), $"Position {i}");
                Assert.That(Vector3.Distance(normal, data.Normals[i]), Is.LessThan(1e-6f), $"Normal {i}");
                Assert.That(staticVertices[i * 6 + 3], Is.EqualTo(data.Tangents[i].w), $"Tangent sign {i}");
                Assert.That(Vector2.Distance(uv, data.Coordinates[i]), Is.LessThan(1e-6f), $"UV {i}");
            }

            int[] indices = Read<int>(resource.Indices, data.PrimitiveCount * 3);
            for (int t = 0; t < data.PrimitiveCount; t++)
            {
                Assert.That(indices[t * 3], Is.EqualTo(data.Triangles[t].x));
                Assert.That(indices[t * 3 + 1], Is.EqualTo(data.Triangles[t].y));
                Assert.That(indices[t * 3 + 2], Is.EqualTo(data.Triangles[t].z));
            }

            Assert.That(
                Read<float>(resource.Attributes.Require(AttributeIds.BranchRadius).Buffer, data.VertexCount),
                Is.EqualTo(new[] { 0.1f, 0.2f, 0.3f, 0.4f }));
            Assert.That(
                Read<float>(resource.Attributes.Require(AttributeIds.Mass).Buffer, data.VertexCount),
                Is.EqualTo(new[] { 2f, 2f, 2f, 2f }));
            Assert.That(
                Read<uint>(resource.Attributes.Require(AttributeIds.RegionId).Buffer, data.PrimitiveCount),
                Is.EqualTo(data.Regions));
            Assert.That(Read<uint>(resource.DrawArgs, 5), Is.EqualTo(new uint[] { 12, 1, 0, 0, 0 }));

            GeometryHeader[] header = Read<GeometryHeader>(resource.Header, 1);
            Assert.That(header[0].VertexCount, Is.EqualTo(4u));
            Assert.That(header[0].PrimitiveCount, Is.EqualTo(4u));
            Assert.That(header[0].EdgeCount, Is.EqualTo(6u));
            IReadOnlyList<string> errors = TopologyValidator.Validate(resource);
            Assert.That(errors, Is.Empty, string.Join(Environment.NewLine, errors));
        }

        [Test]
        public void GeometryDataRejectsInconsistentInput()
        {
            Vector3[] positions = { Vector3.zero, Vector3.right, Vector3.up };
            Vector3[] normals = { Vector3.back, Vector3.back, Vector3.back };
            Vector4[] tangents = new Vector4[3];
            Vector2[] uvs = new Vector2[3];
            Assert.Throws<ArgumentException>(() => new CpuGeometryData(
                "Bad", positions, normals, tangents, uvs,
                new[] { new Vector3Int(0, 1, 3) }, new uint[1], 3, 1, 2, default, false));
            CpuGeometryData valid = new(
                "Good", positions, normals, tangents, uvs,
                new[] { new Vector3Int(0, 1, 2) }, new uint[1], 3, 1, 2, default, false);
            Assert.Throws<ArgumentException>(() => valid.AddVertexAttribute(AttributeIds.TipWeight, new float[2]));
            valid.AddVertexAttribute(AttributeIds.TipWeight, new float[3]);
            Assert.Throws<ArgumentException>(() => valid.AddVertexAttribute(AttributeIds.TipWeight, new float[3]));
        }

        private static T[] Read<T>(GraphicsBuffer buffer, int count) where T : struct
        {
            T[] values = new T[count];
            buffer.GetData(values);
            return values;
        }

        private sealed class TetrahedronGenerator : CpuGeometryGenerator
        {
            public TetrahedronGenerator()
            {
                Vector3[] positions =
                {
                    new(1f, 1f, 1f), new(-1f, -1f, 1f), new(-1f, 1f, -1f), new(1f, -1f, -1f)
                };
                Vector3[] normals = new Vector3[4];
                Vector4[] tangents = new Vector4[4];
                Vector2[] uvs = new Vector2[4];
                for (int i = 0; i < 4; i++)
                {
                    normals[i] = positions[i].normalized;
                    tangents[i] = new Vector4(1f, 0f, 0f, i % 2 == 0 ? 1f : -1f);
                    uvs[i] = new Vector2(i * 0.25f, 1f - i * 0.25f);
                }
                Vector3Int[] triangles =
                {
                    new(0, 2, 1), new(0, 1, 3), new(0, 3, 2), new(1, 2, 3)
                };
                Geometry = new CpuGeometryData(
                        "Tetrahedron", positions, normals, tangents, uvs, triangles,
                        new uint[] { 0, 1, 2, 3 }, 6, 4, 1,
                        new Bounds(Vector3.zero, Vector3.one * 2f), closed: true)
                    .WithMasses(new[] { 2f, 2f, 2f, 2f })
                    .AddVertexAttribute(AttributeIds.BranchRadius, new[] { 0.1f, 0.2f, 0.3f, 0.4f });
            }

            public override CpuGeometryData Geometry { get; }
        }
    }
}
