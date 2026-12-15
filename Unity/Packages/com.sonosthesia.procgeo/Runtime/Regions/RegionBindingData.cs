using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// What the region pipeline needs to move a mesh as rigid pieces: the region each
    /// vertex belongs to, and for each region a centre to turn about and an axis that
    /// says which way is "out". A region is whatever the geometry's per-triangle region
    /// ids say it is: a plate of a fractured shell, a petal, a panel.
    /// </summary>
    public sealed class RegionBindingData
    {
        public RegionBindingData(uint[] vertexRegions, Vector3[] centres, Vector3[] axes, float[] radii)
        {
            VertexRegions = vertexRegions ?? throw new ArgumentNullException(nameof(vertexRegions));
            Centres = centres ?? throw new ArgumentNullException(nameof(centres));
            Axes = axes ?? throw new ArgumentNullException(nameof(axes));
            Radii = radii ?? throw new ArgumentNullException(nameof(radii));
            if (centres.Length == 0)
                throw new ArgumentException("A region binding needs at least one region.", nameof(centres));
            if (axes.Length != centres.Length || radii.Length != centres.Length)
                throw new ArgumentException("Region centres, axes and radii must have matching lengths.");
            for (int vertex = 0; vertex < vertexRegions.Length; vertex++)
            {
                if (vertexRegions[vertex] >= (uint)centres.Length)
                    throw new ArgumentException(
                        $"Vertex {vertex} belongs to region {vertexRegions[vertex]}, and there are {centres.Length}.",
                        nameof(vertexRegions));
            }
            float maximum = 0f;
            for (int region = 0; region < centres.Length; region++)
            {
                Vector3 axis = axes[region];
                if (float.IsNaN(axis.x + axis.y + axis.z) || axis.sqrMagnitude < 1e-12f)
                    throw new ArgumentException($"Region {region} has no axis.", nameof(axes));
                axes[region] = axis.normalized;
                maximum = Mathf.Max(maximum, radii[region]);
            }
            MaximumRadius = maximum;
        }

        /// <summary>The region of every vertex.</summary>
        public uint[] VertexRegions { get; }
        /// <summary>The point each region turns and scales about.</summary>
        public Vector3[] Centres { get; }
        /// <summary>Unit direction a region lifts along and spins about.</summary>
        public Vector3[] Axes { get; }
        /// <summary>Distance from each centre to the farthest vertex of its region.</summary>
        public float[] Radii { get; }
        public float MaximumRadius { get; }
        public int VertexCount => VertexRegions.Length;
        public int RegionCount => Centres.Length;

        /// <summary>
        /// The region of each vertex from per-triangle region ids. A vertex used by
        /// triangles of several regions cannot move with all of them: it goes with the
        /// lowest id, and <paramref name="sharedVertices"/> counts such vertices. Their
        /// triangles stretch when the regions part, so a mesh meant for this pipeline
        /// keeps its regions as separate pieces.
        /// </summary>
        public static uint[] VertexRegionsFromTriangles(
            Vector3Int[] triangles, uint[] triangleRegions, int vertexCount, out int sharedVertices)
        {
            if (triangles == null) throw new ArgumentNullException(nameof(triangles));
            if (triangleRegions == null) throw new ArgumentNullException(nameof(triangleRegions));
            if (triangleRegions.Length != triangles.Length)
                throw new ArgumentException("Region ids must have one entry per triangle.", nameof(triangleRegions));
            const uint none = uint.MaxValue;
            uint[] regions = new uint[vertexCount];
            Array.Fill(regions, none);
            bool[] shared = new bool[vertexCount];
            for (int triangle = 0; triangle < triangles.Length; triangle++)
            {
                uint region = triangleRegions[triangle];
                Vector3Int corners = triangles[triangle];
                for (int corner = 0; corner < 3; corner++)
                {
                    int vertex = corners[corner];
                    if (regions[vertex] == none)
                        regions[vertex] = region;
                    else if (regions[vertex] != region)
                    {
                        shared[vertex] = true;
                        regions[vertex] = Math.Min(regions[vertex], region);
                    }
                }
            }
            sharedVertices = 0;
            for (int vertex = 0; vertex < vertexCount; vertex++)
            {
                if (shared[vertex])
                    sharedVertices++;
                if (regions[vertex] == none)
                    regions[vertex] = 0;
            }
            return regions;
        }

        /// <summary>
        /// A binding from rest positions: each centre is the mean of its region's
        /// vertices. Where <paramref name="axes"/> is null or holds a zero vector, the
        /// axis points from the centre of the whole mesh to the centre of the region,
        /// which is outward for a shell.
        /// </summary>
        public static RegionBindingData FromPositions(
            Vector3[] positions, uint[] vertexRegions, int regionCount, Vector3[] axes = null)
        {
            if (positions == null) throw new ArgumentNullException(nameof(positions));
            if (vertexRegions == null) throw new ArgumentNullException(nameof(vertexRegions));
            if (vertexRegions.Length != positions.Length)
                throw new ArgumentException("There must be one region per vertex.", nameof(vertexRegions));
            if (regionCount < 1)
                throw new ArgumentOutOfRangeException(nameof(regionCount));
            if (axes != null && axes.Length != regionCount)
                throw new ArgumentException("There must be one axis per region.", nameof(axes));

            Vector3[] centres = new Vector3[regionCount];
            int[] counts = new int[regionCount];
            Vector3 middle = Vector3.zero;
            for (int vertex = 0; vertex < positions.Length; vertex++)
            {
                uint region = vertexRegions[vertex];
                if (region >= (uint)regionCount)
                    throw new ArgumentException(
                        $"Vertex {vertex} belongs to region {region}, and there are {regionCount}.",
                        nameof(vertexRegions));
                centres[region] += positions[vertex];
                counts[region]++;
                middle += positions[vertex];
            }
            if (positions.Length > 0)
                middle /= positions.Length;
            for (int region = 0; region < regionCount; region++)
                centres[region] = counts[region] > 0 ? centres[region] / counts[region] : middle;

            float[] radii = new float[regionCount];
            for (int vertex = 0; vertex < positions.Length; vertex++)
            {
                uint region = vertexRegions[vertex];
                radii[region] = Mathf.Max(radii[region], Vector3.Distance(positions[vertex], centres[region]));
            }

            Vector3[] resolved = new Vector3[regionCount];
            for (int region = 0; region < regionCount; region++)
            {
                Vector3 axis = axes != null ? axes[region] : Vector3.zero;
                if (float.IsNaN(axis.x + axis.y + axis.z) || axis.sqrMagnitude < 1e-12f)
                    axis = centres[region] - middle;
                resolved[region] = axis.sqrMagnitude < 1e-12f ? Vector3.up : axis.normalized;
            }
            return new RegionBindingData(vertexRegions, centres, resolved, radii);
        }
    }

    /// <summary>GPU copy of a <see cref="RegionBindingData"/>.</summary>
    public sealed class RegionBindingResource : IDisposable
    {
        private GraphicsBuffer _vertexRegions;
        private GraphicsBuffer _centres;
        private GraphicsBuffer _axes;
        private bool _disposed;

        public RegionBindingResource(string name, RegionBindingData data)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            _vertexRegions = GpuBuffers.Upload(data.VertexRegions, $"{name}.VertexRegions", this);
            _centres = GpuBuffers.Upload(data.Centres, $"{name}.RegionCentres", this);
            _axes = GpuBuffers.Upload(data.Axes, $"{name}.RegionAxes", this);
        }

        public RegionBindingData Data { get; }
        public int RegionCount => Data.RegionCount;
        public GraphicsBuffer VertexRegions => _vertexRegions;
        public GraphicsBuffer Centres => _centres;
        public GraphicsBuffer Axes => _axes;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            GpuBufferRegistry.Release(ref _vertexRegions);
            GpuBufferRegistry.Release(ref _centres);
            GpuBufferRegistry.Release(ref _axes);
        }
    }
}
