using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Geometry built on the CPU: mesh streams, the standard rest attributes and any
    /// number of extra per-vertex or per-primitive attributes. Uploaded to a
    /// <see cref="GeometryResource"/> by <see cref="CpuGeometryUpload"/> without
    /// temporary GPU buffers or copy kernels. Edge data, boundary weights, neighbour
    /// counts and curvature are still derived on the GPU by the topology builder and
    /// attribute processor.
    /// </summary>
    public sealed class CpuGeometryData
    {
        private readonly List<ExtraAttribute> _extras = new();

        public CpuGeometryData(
            string name,
            Vector3[] positions,
            Vector3[] normals,
            Vector4[] tangents,
            Vector2[] coordinates,
            Vector3Int[] triangles,
            uint[] regions,
            int edgeCount,
            int regionCount,
            int maximumDegree,
            Bounds bounds,
            bool closed)
        {
            Name = string.IsNullOrEmpty(name) ? "CpuGeometry" : name;
            Positions = positions ?? throw new ArgumentNullException(nameof(positions));
            Normals = normals ?? throw new ArgumentNullException(nameof(normals));
            Tangents = tangents ?? throw new ArgumentNullException(nameof(tangents));
            Coordinates = coordinates ?? throw new ArgumentNullException(nameof(coordinates));
            Triangles = triangles ?? throw new ArgumentNullException(nameof(triangles));
            Regions = regions ?? throw new ArgumentNullException(nameof(regions));
            int vertexCount = positions.Length;
            if (vertexCount == 0 || triangles.Length == 0)
                throw new ArgumentException("CPU geometry needs vertices and triangles.");
            if (normals.Length != vertexCount || tangents.Length != vertexCount ||
                coordinates.Length != vertexCount)
                throw new ArgumentException("Vertex streams must have matching lengths.");
            if (regions.Length != triangles.Length)
                throw new ArgumentException("Region ids must have one entry per triangle.");
            int[] incident = new int[vertexCount];
            for (int i = 0; i < triangles.Length; i++)
            {
                Vector3Int t = triangles[i];
                if ((uint)t.x >= (uint)vertexCount || (uint)t.y >= (uint)vertexCount ||
                    (uint)t.z >= (uint)vertexCount)
                    throw new ArgumentException($"Triangle {i} references a missing vertex.");
                incident[t.x]++;
                incident[t.y]++;
                incident[t.z]++;
            }
            // The topology builder sorts directed half-edges per vertex: a vertex with
            // k incident triangles has at most k + 1 neighbours, each in both directions.
            int requiredDegree = 0;
            for (int i = 0; i < vertexCount; i++)
                requiredDegree = Mathf.Max(requiredDegree, 2 * (incident[i] + 1));
            EdgeCount = Mathf.Max(0, edgeCount);
            RegionCount = Mathf.Max(1, regionCount);
            MaximumDegree = Mathf.Max(requiredDegree, maximumDegree);
            Bounds = bounds;
            Closed = closed;
            Masses = Fill(vertexCount, 1f);
            DeformationWeights = Fill(vertexCount, 1f);
        }

        public string Name { get; }
        public Vector3[] Positions { get; }
        public Vector3[] Normals { get; }
        public Vector4[] Tangents { get; }
        public Vector2[] Coordinates { get; }
        public Vector3Int[] Triangles { get; }
        public uint[] Regions { get; }
        public int EdgeCount { get; }
        public int RegionCount { get; }
        public int MaximumDegree { get; }
        public Bounds Bounds { get; }
        public bool Closed { get; }
        public int VertexCount => Positions.Length;
        public int PrimitiveCount => Triangles.Length;
        /// <summary>Generator-declared flags; GPU validation replaces them later.</summary>
        public GeometryFlags HeaderFlags =>
            GeometryFlags.Manifold | (Closed ? GeometryFlags.Closed : GeometryFlags.HasBoundary);

        /// <summary>Per-vertex mass; defaults to 1.</summary>
        public float[] Masses { get; private set; }
        /// <summary>Per-vertex deformation weight; defaults to 1.</summary>
        public float[] DeformationWeights { get; private set; }

        public IReadOnlyList<ExtraAttribute> ExtraAttributes => _extras;

        public CpuGeometryData WithMasses(float[] masses)
        {
            Masses = RequireVertexArray(masses, nameof(masses));
            return this;
        }

        public CpuGeometryData WithDeformationWeights(float[] weights)
        {
            DeformationWeights = RequireVertexArray(weights, nameof(weights));
            return this;
        }

        public CpuGeometryData AddVertexAttribute(AttributeId id, float[] values) =>
            AddExtra(new AttributeDescriptor(id, AttributeDomain.Vertex, AttributeFormat.Float),
                RequireVertexArray(values, nameof(values)));

        public CpuGeometryData AddVertexAttribute(AttributeId id, uint[] values) =>
            AddExtra(new AttributeDescriptor(id, AttributeDomain.Vertex, AttributeFormat.UInt,
                    AttributeInterpolation.Flat),
                RequireVertexArray(values, nameof(values)));

        /// <summary>The layout: standard attributes first, then the extra ones in order.</summary>
        public GeometryLayout CreateLayout()
        {
            List<AttributeDescriptor> attributes = new()
            {
                new(AttributeIds.RestPosition, AttributeDomain.Vertex, AttributeFormat.Float3),
                new(AttributeIds.RestNormal, AttributeDomain.Vertex, AttributeFormat.Float3),
                new(AttributeIds.RestTangent, AttributeDomain.Vertex, AttributeFormat.Float4),
                new(AttributeIds.LocalCoord, AttributeDomain.Vertex, AttributeFormat.Float2),
                new(AttributeIds.Mass, AttributeDomain.Vertex, AttributeFormat.Float),
                new(AttributeIds.DeformationWeight, AttributeDomain.Vertex, AttributeFormat.Float),
                new(AttributeIds.RegionId, AttributeDomain.Primitive, AttributeFormat.UInt,
                    AttributeInterpolation.Flat),
                new(AttributeIds.BoundaryWeight, AttributeDomain.Vertex, AttributeFormat.Float),
                new(AttributeIds.NeighbourCount, AttributeDomain.Vertex, AttributeFormat.UInt,
                    AttributeInterpolation.Flat),
                new(AttributeIds.Curvature, AttributeDomain.Vertex, AttributeFormat.Float),
                new(AttributeIds.EdgeRestLength, AttributeDomain.Edge, AttributeFormat.Float)
            };
            foreach (ExtraAttribute extra in _extras)
                attributes.Add(extra.Descriptor);
            return new GeometryLayout(
                Name,
                PrimitiveTopology.Triangles,
                VertexCount,
                PrimitiveCount,
                EdgeCount,
                RegionCount,
                MaximumDegree,
                attributes.ToArray());
        }

        private CpuGeometryData AddExtra(AttributeDescriptor descriptor, Array values)
        {
            foreach (ExtraAttribute extra in _extras)
            {
                if (extra.Descriptor.Id.Equals(descriptor.Id))
                    throw new ArgumentException($"Attribute '{descriptor.Id}' was added twice.");
            }
            _extras.Add(new ExtraAttribute(descriptor, values));
            return this;
        }

        private T[] RequireVertexArray<T>(T[] values, string name)
        {
            if (values == null) throw new ArgumentNullException(name);
            if (values.Length != VertexCount)
                throw new ArgumentException("Vertex attribute length must match the vertex count.", name);
            return values;
        }

        private static float[] Fill(int count, float value)
        {
            float[] values = new float[count];
            Array.Fill(values, value);
            return values;
        }

        public readonly struct ExtraAttribute
        {
            public ExtraAttribute(AttributeDescriptor descriptor, Array values)
            {
                Descriptor = descriptor;
                Values = values;
            }

            public AttributeDescriptor Descriptor { get; }
            public Array Values { get; }
        }
    }

    /// <summary>Records the upload of <see cref="CpuGeometryData"/> into a resource.</summary>
    public static class CpuGeometryUpload
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct DynamicVertex
        {
            public Vector3 Position;
            public Vector3 Normal;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StaticVertex
        {
            public Vector4 Tangent;
            public Vector2 Coordinate;
        }

        public static void Record(CommandBuffer command, GeometryResource resource, CpuGeometryData data)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (resource == null) throw new ArgumentNullException(nameof(resource));
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (resource.Layout.VertexCount != data.VertexCount ||
                resource.Layout.PrimitiveCount != data.PrimitiveCount)
                throw new ArgumentException("The target resource does not match the geometry.", nameof(resource));

            int vertexCount = data.VertexCount;
            DynamicVertex[] dynamicVertices = new DynamicVertex[vertexCount];
            StaticVertex[] staticVertices = new StaticVertex[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                dynamicVertices[i] = new DynamicVertex { Position = data.Positions[i], Normal = data.Normals[i] };
                staticVertices[i] = new StaticVertex { Tangent = data.Tangents[i], Coordinate = data.Coordinates[i] };
            }
            command.SetBufferData(resource.Live.DynamicVertices, dynamicVertices);
            command.SetBufferData(resource.StaticVertices, staticVertices);
            command.SetBufferData(resource.Indices, data.Triangles);

            AttributeSet attributes = resource.Attributes;
            command.SetBufferData(attributes.Require(AttributeIds.RestPosition).Buffer, data.Positions);
            command.SetBufferData(attributes.Require(AttributeIds.RestNormal).Buffer, data.Normals);
            command.SetBufferData(attributes.Require(AttributeIds.RestTangent).Buffer, data.Tangents);
            command.SetBufferData(attributes.Require(AttributeIds.LocalCoord).Buffer, data.Coordinates);
            command.SetBufferData(attributes.Require(AttributeIds.Mass).Buffer, data.Masses);
            command.SetBufferData(attributes.Require(AttributeIds.DeformationWeight).Buffer, data.DeformationWeights);
            command.SetBufferData(attributes.Require(AttributeIds.RegionId).Buffer, data.Regions);
            foreach (CpuGeometryData.ExtraAttribute extra in data.ExtraAttributes)
                command.SetBufferData(attributes.Require(extra.Descriptor.Id).Buffer, extra.Values);

            GeometryHeader header = new(
                (uint)vertexCount,
                (uint)data.PrimitiveCount,
                (uint)data.EdgeCount,
                (uint)data.RegionCount,
                data.Bounds.min,
                (uint)data.HeaderFlags,
                data.Bounds.max,
                (uint)data.MaximumDegree);
            command.SetBufferData(resource.Header, new[] { header });
            command.SetBufferData(resource.DrawArgs, new[] { (uint)data.PrimitiveCount * 3u, 1u, 0u, 0u, 0u });
            resource.MarkUpdated(data.Bounds);
        }
    }

    /// <summary>
    /// Base for generators that build their geometry on the CPU. Subclasses build a
    /// <see cref="CpuGeometryData"/> once; planning and upload are shared.
    /// </summary>
    public abstract class CpuGeometryGenerator : IGeometryGenerator
    {
        private bool _disposed;

        public abstract CpuGeometryData Geometry { get; }

        public GeometryLayout Plan() => Geometry.CreateLayout();

        public void Record(CommandBuffer command, GeometryResource target)
        {
            if (_disposed) throw new ObjectDisposedException(GetType().Name);
            CpuGeometryUpload.Record(command, target, Geometry);
        }

        public void Dispose() => _disposed = true;
    }
}
