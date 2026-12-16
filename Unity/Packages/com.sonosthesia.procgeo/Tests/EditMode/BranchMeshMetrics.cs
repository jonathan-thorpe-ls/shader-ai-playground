using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Triangle-shape figures of a branch mesh, each worst value with where it is (Phase 7 M2):
    /// shared by <see cref="BranchMeshQualityTests"/> and <see cref="BranchMeshQualityReport"/>.
    /// </summary>
    internal readonly struct BranchMeshMetrics
    {
        public readonly int Vertices;
        public readonly int Triangles;
        public readonly float MeanQuality;
        public readonly float WorstQuality;
        public readonly string WorstQualityAt;
        public readonly float WorstAreaRatio;
        public readonly string WorstAreaRatioAt;
        public readonly float WorstAngle;
        public readonly string WorstAngleAt;
        /// <summary>The smallest triangle area divided by the square of the mesh cell size.</summary>
        public readonly float MinimumArea;
        public readonly string MinimumAreaAt;

        private BranchMeshMetrics(
            int vertices, int triangles, float meanQuality,
            float worstQuality, string worstQualityAt,
            float worstAreaRatio, string worstAreaRatioAt,
            float worstAngle, string worstAngleAt,
            float minimumArea, string minimumAreaAt)
        {
            Vertices = vertices;
            Triangles = triangles;
            MeanQuality = meanQuality;
            WorstQuality = worstQuality;
            WorstQualityAt = worstQualityAt;
            WorstAreaRatio = worstAreaRatio;
            WorstAreaRatioAt = worstAreaRatioAt;
            WorstAngle = worstAngle;
            WorstAngleAt = worstAngleAt;
            MinimumArea = minimumArea;
            MinimumAreaAt = minimumAreaAt;
        }

        public static BranchMeshMetrics Measure(BranchGeometryGenerator generator, float cellSize)
        {
            Vector3[] p = generator.DebugPositions;
            Vector3Int[] triangles = generator.DebugTriangles;
            BranchTriangleKind[] kinds = generator.DebugTriangleKinds;
            uint[] regions = generator.Geometry.Regions;
            uint[] depths = Attribute<uint>(generator.Geometry, AttributeIds.GenerationDepth);
            float cellArea = cellSize * cellSize;

            float meanQuality = 0f;
            float worstQuality = float.MaxValue;
            int worstQualityTriangle = 0;
            float minimumArea = float.MaxValue;
            int minimumAreaTriangle = 0;
            for (int t = 0; t < triangles.Length; t++)
            {
                Vector3Int tri = triangles[t];
                float quality = Quality(p[tri.x], p[tri.y], p[tri.z]);
                meanQuality += quality;
                if (quality < worstQuality)
                {
                    worstQuality = quality;
                    worstQualityTriangle = t;
                }
                float area = 0.5f * Vector3.Cross(p[tri.y] - p[tri.x], p[tri.z] - p[tri.x]).magnitude / cellArea;
                if (area < minimumArea)
                {
                    minimumArea = area;
                    minimumAreaTriangle = t;
                }
            }
            meanQuality /= triangles.Length;

            Dictionary<long, int> firstTriangle = new(EdgeKeyComparer.Instance);
            float worstAreaRatio = 1f;
            Vector2Int worstAreaRatioPair = Vector2Int.zero;
            float worstAngle = 0f;
            Vector2Int worstAnglePair = Vector2Int.zero;
            for (int t = 0; t < triangles.Length; t++)
            {
                Vector3Int tri = triangles[t];
                Visit(tri.x, tri.y, t);
                Visit(tri.y, tri.z, t);
                Visit(tri.z, tri.x, t);
            }

            return new BranchMeshMetrics(
                p.Length, triangles.Length, meanQuality,
                worstQuality, Where(worstQualityTriangle),
                worstAreaRatio, Where(worstAreaRatioPair.x) + " / " + Where(worstAreaRatioPair.y),
                worstAngle, Where(worstAnglePair.x) + " / " + Where(worstAnglePair.y),
                minimumArea, Where(minimumAreaTriangle));

            void Visit(int a, int b, int t)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (!firstTriangle.TryGetValue(key, out int other))
                {
                    firstTriangle[key] = t;
                    return;
                }
                Vector3 n0 = Cross(triangles[t]);
                Vector3 n1 = Cross(triangles[other]);
                float a0 = n0.magnitude;
                float a1 = n1.magnitude;
                float ratio = Mathf.Max(a0, a1) / Mathf.Max(Mathf.Min(a0, a1), 1e-12f);
                if (ratio > worstAreaRatio)
                {
                    worstAreaRatio = ratio;
                    worstAreaRatioPair = new Vector2Int(t, other);
                }
                float angle = Vector3.Angle(n0, n1);
                if (angle > worstAngle)
                {
                    worstAngle = angle;
                    worstAnglePair = new Vector2Int(t, other);
                }
            }

            Vector3 Cross(Vector3Int tri) => Vector3.Cross(p[tri.y] - p[tri.x], p[tri.z] - p[tri.x]);

            // "junction 3 d1": the step that made the triangle, its branch (or the junction's
            // parent branch) and the generation depth of its first vertex.
            string Where(int t) =>
                $"{Kind(kinds[t])} {regions[t]} d{depths[triangles[t].x]}";
        }

        public static string Kind(BranchTriangleKind kind) => kind switch
        {
            BranchTriangleKind.Cap => "cap",
            BranchTriangleKind.Junction => "junction",
            _ => "tube"
        };

        public static float Quality(Vector3 a, Vector3 b, Vector3 c)
        {
            float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            float squares = (b - a).sqrMagnitude + (c - b).sqrMagnitude + (a - c).sqrMagnitude;
            return squares > 0f ? 4f * Mathf.Sqrt(3f) * area / squares : 0f;
        }

        public static T[] Attribute<T>(CpuGeometryData geometry, AttributeId id)
        {
            foreach (CpuGeometryData.ExtraAttribute extra in geometry.ExtraAttributes)
            {
                if (extra.Descriptor.Id.Equals(id))
                    return (T[])extra.Values;
            }
            throw new InvalidOperationException($"Attribute {id} is missing.");
        }
    }
}
