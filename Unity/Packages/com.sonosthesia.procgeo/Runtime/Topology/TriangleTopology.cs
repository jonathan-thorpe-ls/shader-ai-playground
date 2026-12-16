using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// What a triangle list amounts to as a surface, counted on the CPU. Generators know
    /// these numbers analytically; anything that receives triangles from outside (an
    /// imported model) has to count them, because a <see cref="GeometryLayout"/> needs
    /// the exact unique edge count before the GPU topology builder runs.
    /// </summary>
    public readonly struct TriangleTopologySummary
    {
        public TriangleTopologySummary(
            int edgeCount,
            int boundaryEdgeCount,
            int nonManifoldEdgeCount,
            int inconsistentEdgeCount,
            int degenerateTriangleCount,
            int unusedVertexCount,
            Vector2Int firstNonManifoldEdge,
            int firstDegenerateTriangle)
        {
            EdgeCount = edgeCount;
            BoundaryEdgeCount = boundaryEdgeCount;
            NonManifoldEdgeCount = nonManifoldEdgeCount;
            InconsistentEdgeCount = inconsistentEdgeCount;
            DegenerateTriangleCount = degenerateTriangleCount;
            UnusedVertexCount = unusedVertexCount;
            FirstNonManifoldEdge = firstNonManifoldEdge;
            FirstDegenerateTriangle = firstDegenerateTriangle;
        }

        /// <summary>Unique undirected edges.</summary>
        public int EdgeCount { get; }
        /// <summary>Edges with exactly one triangle.</summary>
        public int BoundaryEdgeCount { get; }
        /// <summary>Edges with more than two triangles. GPU validation rejects these.</summary>
        public int NonManifoldEdgeCount { get; }
        /// <summary>Edges whose two triangles traverse them in the same direction.</summary>
        public int InconsistentEdgeCount { get; }
        /// <summary>Triangles that repeat a vertex.</summary>
        public int DegenerateTriangleCount { get; }
        /// <summary>Vertices no triangle refers to.</summary>
        public int UnusedVertexCount { get; }
        /// <summary>The first edge with more than two triangles, or (-1, -1).</summary>
        public Vector2Int FirstNonManifoldEdge { get; }
        /// <summary>The first triangle that repeats a vertex, or -1.</summary>
        public int FirstDegenerateTriangle { get; }

        public bool Closed => BoundaryEdgeCount == 0;
        /// <summary>True when the GPU topology builder and validation will accept the surface.</summary>
        public bool Acceptable =>
            NonManifoldEdgeCount == 0 && DegenerateTriangleCount == 0 && UnusedVertexCount == 0;
    }

    public static class TriangleTopology
    {
        public static TriangleTopologySummary Analyse(IReadOnlyList<Vector3Int> triangles, int vertexCount)
        {
            if (triangles == null) throw new ArgumentNullException(nameof(triangles));
            if (vertexCount < 0) throw new ArgumentOutOfRangeException(nameof(vertexCount));

            // Per undirected edge: low 16 bits count triangles, the next 16 count
            // traversals from the lower to the higher vertex index.
            Dictionary<ulong, int> edges = new(triangles.Count * 3 / 2 + 1, EdgeKeyComparer.Instance);
            bool[] used = new bool[vertexCount];
            int degenerate = 0;
            int firstDegenerate = -1;
            for (int index = 0; index < triangles.Count; index++)
            {
                Vector3Int triangle = triangles[index];
                if ((uint)triangle.x >= (uint)vertexCount || (uint)triangle.y >= (uint)vertexCount ||
                    (uint)triangle.z >= (uint)vertexCount)
                    throw new ArgumentException($"Triangle {index} references a missing vertex.", nameof(triangles));
                used[triangle.x] = true;
                used[triangle.y] = true;
                used[triangle.z] = true;
                if (triangle.x == triangle.y || triangle.y == triangle.z || triangle.z == triangle.x)
                {
                    if (degenerate++ == 0)
                        firstDegenerate = index;
                    continue;
                }
                Count(edges, triangle.x, triangle.y);
                Count(edges, triangle.y, triangle.z);
                Count(edges, triangle.z, triangle.x);
            }

            int boundary = 0;
            int nonManifold = 0;
            int inconsistent = 0;
            Vector2Int firstNonManifold = new(-1, -1);
            foreach (KeyValuePair<ulong, int> edge in edges)
            {
                int faces = edge.Value & 0xFFFF;
                int forward = edge.Value >> 16;
                if (faces == 1)
                    boundary++;
                else if (faces > 2)
                {
                    if (nonManifold++ == 0 ||
                        edge.Key < Key(firstNonManifold.x, firstNonManifold.y))
                        firstNonManifold = new Vector2Int((int)(edge.Key >> 32), (int)(edge.Key & 0xFFFFFFFF));
                }
                else if (forward != 1)
                    inconsistent++;
            }

            int unused = 0;
            for (int vertex = 0; vertex < vertexCount; vertex++)
            {
                if (!used[vertex])
                    unused++;
            }

            return new TriangleTopologySummary(
                edges.Count, boundary, nonManifold, inconsistent, degenerate, unused,
                firstNonManifold, firstDegenerate);
        }

        private static void Count(Dictionary<ulong, int> edges, int from, int to)
        {
            ulong key = Key(from, to);
            edges.TryGetValue(key, out int value);
            edges[key] = value + 1 + (from < to ? 1 << 16 : 0);
        }

        private static ulong Key(int a, int b) =>
            a < b ? ((ulong)(uint)a << 32) | (uint)b : ((ulong)(uint)b << 32) | (uint)a;
    }
}
