using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// A closed tetrahedron round the origin, unit normals pointing out, for tests that
    /// need a small CPU geometry with rest attributes and extra attributes of their own.
    /// </summary>
    internal sealed class TestTetrahedron : CpuGeometryGenerator
    {
        public static readonly Vector3[] Positions =
        {
            new(1f, 1f, 1f), new(-1f, -1f, 1f), new(-1f, 1f, -1f), new(1f, -1f, -1f)
        };

        public TestTetrahedron(Func<CpuGeometryData, CpuGeometryData> configure = null)
        {
            Vector3[] normals = new Vector3[4];
            Vector4[] tangents = new Vector4[4];
            Vector2[] uvs = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                normals[i] = Positions[i].normalized;
                Vector3 tangent = Vector3.Cross(Vector3.up, normals[i]).normalized;
                tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, i % 2 == 0 ? 1f : -1f);
            }
            Vector3Int[] triangles =
            {
                new(0, 2, 1), new(0, 1, 3), new(0, 3, 2), new(1, 2, 3)
            };
            CpuGeometryData data = new(
                "TestTetrahedron", (Vector3[])Positions.Clone(), normals, tangents, uvs, triangles,
                new uint[] { 0, 1, 2, 3 }, 6, 4, 1,
                new Bounds(Vector3.zero, Vector3.one * 2f), closed: true);
            Geometry = configure != null ? configure(data) : data;
        }

        public override CpuGeometryData Geometry { get; }

        public static void Upload(IGeometryGenerator generator, GeometryResource resource)
        {
            using GeometryCommandScheduler scheduler = new("Test Tetrahedron Upload");
            scheduler.Record(command =>
            {
                generator.Record(command, resource);
                new TopologyBuilder().Record(command, resource);
                new AttributeProcessor().Record(command, resource);
            });
            scheduler.ExecuteOnce();
        }

        /// <summary>Positions and normals of the dynamic stream, as the mesh draws them.</summary>
        public static void ReadLive(GeometryResource resource, out Vector3[] positions, out Vector3[] normals)
        {
            int count = resource.Layout.VertexCount;
            float[] live = new float[count * 6];
            resource.Live.DynamicVertices.GetData(live);
            positions = new Vector3[count];
            normals = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                positions[i] = new Vector3(live[i * 6], live[i * 6 + 1], live[i * 6 + 2]);
                normals[i] = new Vector3(live[i * 6 + 3], live[i * 6 + 4], live[i * 6 + 5]);
            }
        }

        /// <summary>The tangents of the static stream (float4 tangent, float2 uv per vertex).</summary>
        public static Vector4[] ReadTangents(GeometryResource resource)
        {
            int count = resource.Layout.VertexCount;
            float[] values = new float[count * 6];
            resource.StaticVertices.GetData(values);
            Vector4[] tangents = new Vector4[count];
            for (int i = 0; i < count; i++)
                tangents[i] = new Vector4(values[i * 6], values[i * 6 + 1], values[i * 6 + 2], values[i * 6 + 3]);
            return tangents;
        }
    }
}
