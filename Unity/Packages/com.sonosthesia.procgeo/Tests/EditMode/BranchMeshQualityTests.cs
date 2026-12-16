using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>CPU checks of the ring-hull branch mesher (Docs/ReactiveGeometry/Done/Rework-AfterPhase6.md section 8).</summary>
    public sealed class BranchMeshQualityTests
    {
        /// <summary>Structural: the worst triangle quality allowed (1 is equilateral).</summary>
        internal const float WorstQuality = 0.02f;

        /// <summary>
        /// Structural: the smallest triangle area allowed, as a fraction of the square of the mesh
        /// cell size. The GPU validator calls a triangle of twice-area 1e-7 degenerate, which at
        /// the finest cell size in use (0.03) is 5.6e-5 of a cell; the mesher's smallest after
        /// Phase 7 M2 was 2.1e-4 of a cell. Docs/ReactiveGeometry/Design.md section 15.
        /// </summary>
        internal const float MinimumTriangleArea = 1e-4f;

        // Smoothness thresholds (Phase 7 M3, decision D15): the worst value the quality report
        // measured over these cases and 30 seeds of each preset, with 10 % margin. They guard
        // against regressions; they do not describe a smooth mesh. Crowded junctions (three or
        // more children, splayed children) leave junction vertices above the surface, and those
        // cases set every figure. Docs/ReactiveGeometry/Design.md section 15.

        /// <summary>Mean triangle quality: worst measured 0.825 (FourChildren).</summary>
        internal const float MeanQuality = 0.74f;

        /// <summary>Area ratio of neighbouring triangles: worst measured 211.7 (Medium, seed 221732).</summary>
        internal const float AreaRatio = 233f;

        /// <summary>Angle between neighbouring faces, degrees: worst measured 162.3 (Medium, seed 23757).</summary>
        internal const float FaceAngle = 178.5f;

        /// <summary>
        /// Share of vertices on tube rings: worst measured 0.337 (FourChildren, 2,098 of 6,222),
        /// where large junction patches hold the rest.
        /// </summary>
        internal const float RingShare = 0.3f;

        /// <summary>The settings cases, by name; also measured by <see cref="BranchMeshQualityReport"/>.</summary>
        internal static IEnumerable<(string Name, BranchGenerationSettings Settings)> Cases()
        {
            yield return ("Default_TwoChildren", Small((ref BranchGenerationSettings s) => { }));
            yield return ("OneChild", Small((ref BranchGenerationSettings s) => s.branchesPerNode = 1));
            yield return ("ThreeChildren", Small((ref BranchGenerationSettings s) => { s.branchesPerNode = 3; s.maximumDepth = 2; }));
            yield return ("FourChildren", Small((ref BranchGenerationSettings s) => { s.branchesPerNode = 4; s.maximumDepth = 2; s.maximumBranches = 64; s.maximumPathSamples = 512; }));
            yield return ("SmallAngle18", Small((ref BranchGenerationSettings s) => { s.branchAngle = 18f; }));
            yield return ("LargeRadiusRatio", Small((ref BranchGenerationSettings s) => { s.radiusScale = 0.35f; s.initialRadius = 0.3f; }));
            yield return ("ShortBranches", Small((ref BranchGenerationSettings s) => { s.initialLength = 1.1f; s.lengthScale = 0.55f; s.initialRadius = 0.12f; }));
            yield return ("FineRings", Small((ref BranchGenerationSettings s) => { s.meshCellSize = 0.03f; }));
            yield return ("FullDefault", BranchGenerationSettings.Default);
        }

        private static IEnumerable<TestCaseData> Presets()
        {
            foreach ((string name, BranchGenerationSettings settings) in Cases())
                yield return new TestCaseData(settings).SetName(name);
        }

        [TestCaseSource(nameof(Presets))]
        public void MeshIsClosedOrientedManifoldAndSimple(BranchGenerationSettings settings)
        {
            BranchGeometryGenerator generator = Generate(settings);
            Vector3[] positions = generator.DebugPositions;
            Vector3Int[] triangles = generator.DebugTriangles;

            // Every edge is used by exactly two triangles, in opposite directions.
            Dictionary<long, int> directed = new(EdgeKeyComparer.Instance);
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

            // Triangle quality: 1 for equilateral; no slivers, and no triangle of (nearly) zero area.
            BranchMeshMetrics metrics = BranchMeshMetrics.Measure(generator, settings.meshCellSize);
            Assert.That(metrics.WorstQuality, Is.GreaterThan(WorstQuality), "Worst triangle quality at " + metrics.WorstQualityAt);
            Assert.That(metrics.MinimumArea, Is.GreaterThan(MinimumTriangleArea),
                "Smallest triangle area / cell size squared at " + metrics.MinimumAreaAt);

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
            Assert.That(rings, Is.GreaterThan(RingShare * generator.VertexCount), "Vertices on tube rings");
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
            BranchMeshMetrics metrics = BranchMeshMetrics.Measure(generator, settings.meshCellSize);
            TestContext.WriteLine(
                $"mean quality {metrics.MeanQuality:F3}, worst area ratio {metrics.WorstAreaRatio:F2} ({metrics.WorstAreaRatioAt}), " +
                $"worst face angle {metrics.WorstAngle:F1} deg ({metrics.WorstAngleAt})");
            // Every threshold is checked, so a failing case lists all it misses (the test
            // framework's NUnit has no Assert.Multiple).
            List<string> misses = new();
            if (!(metrics.MeanQuality > MeanQuality))
                misses.Add($"mean triangle quality {metrics.MeanQuality:F3}, limit above {MeanQuality}");
            if (!(metrics.WorstAreaRatio < AreaRatio))
                misses.Add($"neighbouring triangle area ratio {metrics.WorstAreaRatio:F2} at {metrics.WorstAreaRatioAt}, limit under {AreaRatio}");
            if (!(metrics.WorstAngle < FaceAngle))
                misses.Add($"angle between neighbouring faces {metrics.WorstAngle:F1} deg at {metrics.WorstAngleAt}, limit under {FaceAngle}");
            Assert.That(misses, Is.Empty, string.Join("; ", misses));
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
            HashSet<long> tested = new(EdgeKeyComparer.Instance);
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
