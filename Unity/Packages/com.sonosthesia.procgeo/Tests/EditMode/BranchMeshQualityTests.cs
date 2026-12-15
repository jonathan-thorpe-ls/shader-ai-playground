using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>CPU checks of the ring-hull branch mesher (Docs/ReactiveGeometry/Done/Rework-AfterPhase6.md section 8).</summary>
    public sealed class BranchMeshQualityTests
    {
        private static IEnumerable<TestCaseData> Presets()
        {
            yield return new TestCaseData(Small((ref BranchGenerationSettings s) => { })).SetName("Default_TwoChildren");
            yield return new TestCaseData(Small((ref BranchGenerationSettings s) => s.branchesPerNode = 1)).SetName("OneChild");
            yield return new TestCaseData(Small((ref BranchGenerationSettings s) => { s.branchesPerNode = 3; s.maximumDepth = 2; })).SetName("ThreeChildren");
            yield return new TestCaseData(Small((ref BranchGenerationSettings s) => { s.branchesPerNode = 4; s.maximumDepth = 2; s.maximumBranches = 64; s.maximumPathSamples = 512; })).SetName("FourChildren");
            yield return new TestCaseData(Small((ref BranchGenerationSettings s) => { s.branchAngle = 18f; })).SetName("SmallAngle18");
            yield return new TestCaseData(Small((ref BranchGenerationSettings s) => { s.radiusScale = 0.35f; s.initialRadius = 0.3f; })).SetName("LargeRadiusRatio");
            yield return new TestCaseData(Small((ref BranchGenerationSettings s) => { s.initialLength = 1.1f; s.lengthScale = 0.55f; s.initialRadius = 0.12f; })).SetName("ShortBranches");
            yield return new TestCaseData(Small((ref BranchGenerationSettings s) => { s.meshCellSize = 0.03f; })).SetName("FineRings");
            yield return new TestCaseData(BranchGenerationSettings.Default).SetName("FullDefault");
        }

        [TestCaseSource(nameof(Presets))]
        public void MeshIsClosedOrientedManifoldAndSimple(BranchGenerationSettings settings)
        {
            BranchGeometryGenerator generator = Generate(settings);
            Vector3[] positions = generator.DebugPositions;
            Vector3Int[] triangles = generator.DebugTriangles;

            // Every edge is used by exactly two triangles, in opposite directions.
            Dictionary<long, int> directed = new();
            foreach (Vector3Int t in triangles)
            {
                AddDirected(t.x, t.y);
                AddDirected(t.y, t.z);
                AddDirected(t.z, t.x);
            }
            foreach (KeyValuePair<long, int> edge in directed)
            {
                int a = (int)(edge.Key >> 32);
                int b = (int)(edge.Key & 0xffffffff);
                Assert.That(edge.Value, Is.EqualTo(1), $"Directed edge {a}->{b} is used {edge.Value} times.");
                Assert.That(directed.ContainsKey(Key(b, a)), Is.True, $"Edge {a}->{b} has no opposite.");
            }

            // One closed component of genus 0: V - E + F = 2, and every vertex is used.
            int edges = directed.Count / 2;
            Assert.That(positions.Length - edges + triangles.Length, Is.EqualTo(2), "Euler characteristic");
            bool[] used = new bool[positions.Length];
            foreach (Vector3Int t in triangles)
                used[t.x] = used[t.y] = used[t.z] = true;
            Assert.That(Array.TrueForAll(used, value => value), Is.True, "Unused vertices");

            // Outward orientation: positive enclosed volume.
            double volume = 0.0;
            foreach (Vector3Int t in triangles)
                volume += Vector3.Dot(positions[t.x], Vector3.Cross(positions[t.y], positions[t.z])) / 6.0;
            Assert.That(volume, Is.GreaterThan(0.0));

            // Triangle quality: 1 for equilateral; no slivers.
            float worst = float.MaxValue;
            foreach (Vector3Int t in triangles)
                worst = Mathf.Min(worst, Quality(positions[t.x], positions[t.y], positions[t.z]));
            Assert.That(worst, Is.GreaterThan(0.02f), "Worst triangle quality");

            int intersections = CountSelfIntersections(positions, triangles, out string first);
            Assert.That(intersections, Is.Zero, first);

            void AddDirected(int a, int b)
            {
                long key = Key(a, b);
                directed[key] = directed.TryGetValue(key, out int count) ? count + 1 : 1;
            }
        }

        [TestCaseSource(nameof(Presets))]
        public void RingsMatchPlannedRadiusAndBindWithinTheirBranch(BranchGenerationSettings settings)
        {
            BranchGeometryGenerator generator = Generate(settings);
            BranchGraphPlan plan = generator.GraphPlan;
            PathSkinningData skinning = generator.CreatePathSkinning();
            float[] radii = Attribute<float>(generator.Geometry, AttributeIds.BranchRadius);
            uint[] branchIds = Attribute<uint>(generator.Geometry, AttributeIds.BranchId);
            int[] junctions = generator.DebugJunctions;
            int rings = 0;
            int junctionVertices = 0;
            for (int v = 0; v < generator.VertexCount; v++)
            {
                SkinInfluences indices = skinning.Skin.Indices[v];
                Vector4 weights = skinning.Skin.Weights[v];
                if (junctions[v] >= 0)
                {
                    // Junction vertices bind only to branches meeting at their junction.
                    junctionVertices++;
                    for (int slot = 0; slot < 4; slot++)
                    {
                        if (weights[slot] <= 0f) continue;
                        uint branch = plan.Samples[indices[slot]].BranchId;
                        bool incident = branch == junctions[v] ||
                            plan.Branches[branch].ParentId == (uint)junctions[v];
                        Assert.That(incident, Is.True, $"Junction vertex {v} binds to branch {branch}");
                    }
                    continue;
                }
                for (int slot = 0; slot < 4; slot++)
                {
                    if (weights[slot] > 0f)
                        Assert.That(plan.Samples[indices[slot]].BranchId, Is.EqualTo(branchIds[v]),
                            $"Vertex {v} binds to another branch");
                }
                Vector3 offset = skinning.Skin.Offsets[v];
                if (Mathf.Abs(offset.x) > 1e-5f)
                    continue; // cap vertex
                rings++;
                float radius = new Vector2(offset.y, offset.z).magnitude;
                Assert.That(radius, Is.EqualTo(radii[v]).Within(1e-4f + radii[v] * 1e-4f), $"Vertex {v}");
            }
            Assert.That(rings, Is.GreaterThan(generator.VertexCount / 2));
            bool hasJunctions = false;
            foreach (BranchRecord branch in plan.Branches)
                hasJunctions |= branch.ParentId != PathRecord.NoParent;
            if (hasJunctions)
                Assert.That(junctionVertices, Is.GreaterThan(0), "Junction patches are refined");
        }

        /// <summary>
        /// The surface is regular and smooth: neighbouring triangles have similar sizes and
        /// meet at shallow angles, including across the rings where junctions meet tubes.
        /// </summary>
        [TestCaseSource(nameof(Presets))]
        public void SurfaceIsRegularAndSmooth(BranchGenerationSettings settings)
        {
            BranchGeometryGenerator generator = Generate(settings);
            Vector3[] p = generator.DebugPositions;
            Vector3Int[] triangles = generator.DebugTriangles;
            Dictionary<long, int> firstTriangle = new();
            float worstAreaRatio = 1f;
            float worstAngle = 0f;
            float meanQuality = 0f;
            string where = string.Empty;
            for (int t = 0; t < triangles.Length; t++)
            {
                Vector3Int tri = triangles[t];
                meanQuality += Quality(p[tri.x], p[tri.y], p[tri.z]);
                Visit(tri.x, tri.y, t);
                Visit(tri.y, tri.z, t);
                Visit(tri.z, tri.x, t);
            }
            meanQuality /= triangles.Length;
            TestContext.WriteLine(
                $"mean quality {meanQuality:F3}, worst area ratio {worstAreaRatio:F2}, worst dihedral {worstAngle:F1} deg {where}");
            Assert.That(meanQuality, Is.GreaterThan(0.85f), "Mean triangle quality");
            Assert.That(worstAreaRatio, Is.LessThan(4f), "Neighbouring triangle area ratio " + where);
            Assert.That(worstAngle, Is.LessThan(40f), "Angle between neighbouring faces " + where);

            void Visit(int a, int b, int t)
            {
                long key = a < b ? Key(a, b) : Key(b, a);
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
                    worstAreaRatio = ratio;
                float angle = Vector3.Angle(n0, n1);
                if (angle > worstAngle)
                {
                    worstAngle = angle;
                    where = $"(edge {a}-{b}, junction {generator.DebugJunctions[a]}/{generator.DebugJunctions[b]})";
                }
            }

            Vector3 Cross(Vector3Int t) => Vector3.Cross(p[t.y] - p[t.x], p[t.z] - p[t.x]);
        }

        [Test]
        public void NearlyParallelSiblingsAreRejected()
        {
            BranchGenerationSettings settings = Small((ref BranchGenerationSettings s) =>
            {
                // No azimuth spread and a tiny branch angle: siblings almost coincide.
                s.branchAngle = 3f;
                s.azimuthSpread = 0f;
                s.initialRadius = 0.3f;
            });
            BranchGraphPlan plan = new TreeBranchGenerator().Plan(settings);
            GeometryGenerationException exception = Assert.Throws<GeometryGenerationException>(
                () => _ = new BranchGeometryGenerator(plan, settings.meshCellSize));
            StringAssert.Contains("cut-back", exception.Message);
        }

        private static BranchGeometryGenerator Generate(BranchGenerationSettings settings)
        {
            BranchGraphPlan plan = new TreeBranchGenerator().Plan(settings);
            return new BranchGeometryGenerator(plan, settings.meshCellSize);
        }

        private delegate void Modify(ref BranchGenerationSettings settings);

        private static BranchGenerationSettings Small(Modify modify)
        {
            BranchGenerationSettings settings = BranchGenerationSettings.Default;
            settings.maximumDepth = 2;
            settings.branchesPerNode = 2;
            settings.minimumSamples = 3;
            settings.samplesPerUnitLength = 3;
            settings.maximumSamplesPerBranch = 10;
            settings.maximumBranches = 32;
            settings.maximumPathSamples = 256;
            settings.seed = 90210;
            modify(ref settings);
            return settings;
        }

        private static T[] Attribute<T>(CpuGeometryData geometry, AttributeId id)
        {
            foreach (CpuGeometryData.ExtraAttribute extra in geometry.ExtraAttributes)
            {
                if (extra.Descriptor.Id.Equals(id))
                    return (T[])extra.Values;
            }
            throw new InvalidOperationException($"Attribute {id} is missing.");
        }

        private static long Key(int a, int b) => ((long)a << 32) | (uint)b;

        private static float Quality(Vector3 a, Vector3 b, Vector3 c)
        {
            float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            float squares = (b - a).sqrMagnitude + (c - b).sqrMagnitude + (a - c).sqrMagnitude;
            return squares > 0f ? 4f * Mathf.Sqrt(3f) * area / squares : 0f;
        }

        // Counts pairs of triangles without a shared vertex where an edge of one crosses the other.
        private static int CountSelfIntersections(Vector3[] p, Vector3Int[] triangles, out string first)
        {
            first = string.Empty;
            // Cells sized from the mean edge: long junction faces span several cells.
            float cell = 0f;
            foreach (Vector3Int t in triangles)
                cell += (p[t.x] - p[t.y]).magnitude + (p[t.y] - p[t.z]).magnitude + (p[t.z] - p[t.x]).magnitude;
            cell = 2f * cell / (3f * triangles.Length);
            Dictionary<Vector3Int, List<int>> grid = new();
            for (int i = 0; i < triangles.Length; i++)
            {
                Vector3Int t = triangles[i];
                Vector3 min = Vector3.Min(p[t.x], Vector3.Min(p[t.y], p[t.z]));
                Vector3 max = Vector3.Max(p[t.x], Vector3.Max(p[t.y], p[t.z]));
                Vector3Int lo = Cell(min, cell);
                Vector3Int hi = Cell(max, cell);
                for (int x = lo.x; x <= hi.x; x++)
                for (int y = lo.y; y <= hi.y; y++)
                for (int z = lo.z; z <= hi.z; z++)
                {
                    Vector3Int key = new(x, y, z);
                    if (!grid.TryGetValue(key, out List<int> list))
                        grid[key] = list = new List<int>();
                    list.Add(i);
                }
            }
            HashSet<long> tested = new();
            int count = 0;
            foreach (List<int> list in grid.Values)
            {
                for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                {
                    int a = Mathf.Min(list[i], list[j]);
                    int b = Mathf.Max(list[i], list[j]);
                    if (!tested.Add(Key(a, b))) continue;
                    Vector3Int ta = triangles[a];
                    Vector3Int tb = triangles[b];
                    if (SharesVertex(ta, tb)) continue;
                    if (EdgesCross(p, ta, tb) || EdgesCross(p, tb, ta))
                    {
                        if (count == 0)
                            first = $"Triangles {a} {ta} and {b} {tb} intersect.";
                        count++;
                    }
                }
            }
            return count;
        }

        private static Vector3Int Cell(Vector3 v, float size) =>
            new(Mathf.FloorToInt(v.x / size), Mathf.FloorToInt(v.y / size), Mathf.FloorToInt(v.z / size));

        private static bool SharesVertex(Vector3Int a, Vector3Int b) =>
            a.x == b.x || a.x == b.y || a.x == b.z ||
            a.y == b.x || a.y == b.y || a.y == b.z ||
            a.z == b.x || a.z == b.y || a.z == b.z;

        private static bool EdgesCross(Vector3[] p, Vector3Int edges, Vector3Int triangle) =>
            SegmentHits(p[edges.x], p[edges.y], p, triangle) ||
            SegmentHits(p[edges.y], p[edges.z], p, triangle) ||
            SegmentHits(p[edges.z], p[edges.x], p, triangle);

        private static bool SegmentHits(Vector3 from, Vector3 to, Vector3[] p, Vector3Int t)
        {
            Vector3 a = p[t.x];
            Vector3 e1 = p[t.y] - a;
            Vector3 e2 = p[t.z] - a;
            Vector3 direction = to - from;
            Vector3 h = Vector3.Cross(direction, e2);
            float det = Vector3.Dot(e1, h);
            // Relative test: a segment parallel to the triangle plane never counts.
            if (Mathf.Abs(det) <= 1e-5f * direction.magnitude * e1.magnitude * e2.magnitude) return false;
            float inverse = 1f / det;
            Vector3 s = from - a;
            float u = Vector3.Dot(s, h) * inverse;
            if (u <= 1e-6f || u >= 1f - 1e-6f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(direction, q) * inverse;
            if (v <= 1e-6f || u + v >= 1f - 1e-6f) return false;
            float along = Vector3.Dot(e2, q) * inverse;
            return along > 1e-6f && along < 1f - 1e-6f;
        }
    }
}
