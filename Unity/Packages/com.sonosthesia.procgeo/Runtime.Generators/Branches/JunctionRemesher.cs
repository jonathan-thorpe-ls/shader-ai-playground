using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Remeshes a patch bounded by fixed ring vertices onto an implicit surface: a branch
    /// junction (the smooth union of the incident branch capsules) or a tip cap (one
    /// capsule's hemisphere).
    /// <para>
    /// Each round splits long edges, collapses short ones and flips edges towards regular
    /// valence against a sizing field (isotropic remeshing), then relaxes free vertices
    /// tangentially and projects them onto the surface. The surface equals each tube at its
    /// ring, so the patch continues every tube smoothly.
    /// </para>
    /// </summary>
    internal sealed class JunctionRemesher
    {
        /// <summary>Signed distance-like field: negative inside, with its gradient.</summary>
        public delegate float Field(Vector3 point, out Vector3 gradient);

        private const float SplitRatio = 4f / 3f;
        private const float CollapseRatio = 4f / 5f;
        /// <summary>A split or a relaxation move may turn a triangle by at most 60 degrees.</summary>
        private const float MinimumTurnCosine = 0.5f;
        /// <summary>A split or a relaxation move may not leave a triangle worse than this.</summary>
        private const float MinimumQuality = 0.1f;
        /// <summary>Cosine between a triangle's normal and the surface gradient below which it counts as turned away.</summary>
        private const float MinimumFacing = 0.3f;
        /// <summary>Below this quality the last pass tries to remove a triangle.</summary>
        private const float SliverQuality = 0.15f;
        /// <summary>
        /// Vertex budget per patch, as a multiple of the count an ideal mesh of the initial
        /// patch area would have at the boundary's edge length. A safety net: work is bounded.
        /// </summary>
        private const float VertexBudgetFactor = 8f;
        private readonly int _vertexBudget;

        private readonly List<Vector3> _positions;
        private readonly List<bool> _deleted = new();
        private readonly List<float> _size = new();
        private readonly Dictionary<long, Vector2Int> _edges = new(EdgeKeyComparer.Instance);
        private readonly List<int> _removeNeighbours = new(16);
        private readonly List<int> _keepNeighbours = new(16);
        private int[] _incidenceStart = Array.Empty<int>();
        private int[] _incidence = Array.Empty<int>();
        private readonly List<Vector3Int> _triangles;
        private readonly int _boundaryCount;
        private readonly Func<Vector3, float> _sizing;
        private readonly Field _field;

        /// <param name="positions">Patch vertices; the first <paramref name="boundaryCount"/> are fixed ring vertices.</param>
        /// <param name="triangles">Outward-wound patch triangles.</param>
        /// <param name="sizing">Target edge length at a point.</param>
        /// <param name="field">The surface to project onto.</param>
        public JunctionRemesher(
            List<Vector3> positions, List<Vector3Int> triangles, int boundaryCount,
            Func<Vector3, float> sizing, Field field)
        {
            _positions = positions;
            _triangles = triangles;
            _boundaryCount = boundaryCount;
            _sizing = sizing;
            _field = field;
            float smallest = float.MaxValue;
            for (int i = 0; i < positions.Count; i++)
            {
                _deleted.Add(false);
                _size.Add(sizing(positions[i]));
                if (i < boundaryCount) smallest = Mathf.Min(smallest, _size[i]);
            }
            float area = 0f;
            foreach (Vector3Int t in triangles)
                area += 0.5f * Vector3.Cross(positions[t.y] - positions[t.x], positions[t.z] - positions[t.x]).magnitude;
            // An ideal mesh has about two triangles per vertex, each of area sqrt(3)/4 s^2.
            float ideal = area / (0.866f * smallest * smallest);
            _vertexBudget = positions.Count + Mathf.CeilToInt(VertexBudgetFactor * ideal) + 64;
        }

        public IReadOnlyList<Vector3> Positions => _positions;
        /// <summary>True when splitting stopped at the vertex budget (it never should).</summary>
        public bool BudgetReached { get; private set; }
        public IReadOnlyList<Vector3Int> Triangles => _triangles;
        public int BoundaryCount => _boundaryCount;

        public void Run(int rounds)
        {
            for (int round = 0; round < rounds; round++)
            {
                for (int pass = 0; pass < 16 && SplitLongEdges(); pass++)
                {
                }
                for (int pass = 0; pass < 2 && CollapseShortEdges(); pass++)
                {
                }
                for (int pass = 0; pass < 3 && FlipTowardsRegularValence(); pass++)
                {
                }
                RelaxAndProject(round == 0 ? 1 : 2);
            }
            for (int pass = 0; pass < 4 && RemoveSlivers(); pass++)
            {
            }
            Settle(3);
            Compact();
            WorstSurfaceOffset = 0f;
            for (int v = _boundaryCount; v < _positions.Count; v++)
            {
                float offset = Mathf.Abs(_field(_positions[v], out _)) / Mathf.Max(_size[v], 1e-8f);
                WorstSurfaceOffset = Mathf.Max(WorstSurfaceOffset, offset);
            }
        }

        /// <summary>
        /// After <see cref="Run"/>, the largest distance of a free vertex from the surface, in
        /// target edge lengths (a measurement for the quality report, Phase 7 M3).
        /// </summary>
        public float WorstSurfaceOffset { get; private set; }

        private bool IsFixed(int v) => v < _boundaryCount;

        private float Target(int a, int b) => 0.5f * (_size[a] + _size[b]);

        private static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        private Dictionary<long, Vector2Int> EdgeTriangles()
        {
            Dictionary<long, Vector2Int> edges = _edges;
            edges.Clear();
            for (int t = 0; t < _triangles.Count; t++)
            {
                Vector3Int tri = _triangles[t];
                if (tri.x < 0) continue;
                Add(tri.x, tri.y, t);
                Add(tri.y, tri.z, t);
                Add(tri.z, tri.x, t);
            }
            return edges;

            void Add(int a, int b, int t)
            {
                long key = Key(a, b);
                edges[key] = edges.TryGetValue(key, out Vector2Int pair)
                    ? new Vector2Int(pair.x, t)
                    : new Vector2Int(t, -1);
            }
        }

        // Vertex-to-triangle incidence in compressed rows: triangles of v are
        // _incidence[_incidenceStart[v] .. _incidenceStart[v + 1]).
        private void BuildIncidence()
        {
            int count = _positions.Count;
            if (_incidenceStart.Length < count + 1)
                _incidenceStart = new int[Mathf.NextPowerOfTwo(count + 1)];
            Array.Clear(_incidenceStart, 0, count + 1);
            int total = 0;
            foreach (Vector3Int tri in _triangles)
            {
                if (tri.x < 0) continue;
                _incidenceStart[tri.x + 1]++;
                _incidenceStart[tri.y + 1]++;
                _incidenceStart[tri.z + 1]++;
                total += 3;
            }
            for (int v = 0; v < count; v++)
                _incidenceStart[v + 1] += _incidenceStart[v];
            if (_incidence.Length < total)
                _incidence = new int[Mathf.NextPowerOfTwo(total)];
            int[] cursor = new int[count];
            for (int t = 0; t < _triangles.Count; t++)
            {
                Vector3Int tri = _triangles[t];
                if (tri.x < 0) continue;
                _incidence[_incidenceStart[tri.x] + cursor[tri.x]++] = t;
                _incidence[_incidenceStart[tri.y] + cursor[tri.y]++] = t;
                _incidence[_incidenceStart[tri.z] + cursor[tri.z]++] = t;
            }
        }

        // Rotates a triangle so it starts at the given vertex.
        private static Vector3Int StartAt(Vector3Int t, int v) =>
            t.x == v ? t : t.y == v ? new Vector3Int(t.y, t.z, t.x) : new Vector3Int(t.z, t.x, t.y);

        private static bool HasDirected(Vector3Int t, int a, int b) =>
            (t.x == a && t.y == b) || (t.y == a && t.z == b) || (t.z == a && t.x == b);

        private static int Opposite(Vector3Int t, int a, int b) =>
            t.x != a && t.x != b ? t.x : t.y != a && t.y != b ? t.y : t.z;

        private Vector3 Normal(Vector3Int t) =>
            Vector3.Cross(_positions[t.y] - _positions[t.x], _positions[t.z] - _positions[t.x]);

        private static float Quality(Vector3 a, Vector3 b, Vector3 c)
        {
            float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            float squares = (b - a).sqrMagnitude + (c - b).sqrMagnitude + (a - c).sqrMagnitude;
            return squares > 0f ? 4f * Mathf.Sqrt(3f) * area / squares : 0f;
        }

        // ---- Split -----------------------------------------------------------------

        private bool SplitLongEdges()
        {
            Dictionary<long, Vector2Int> edges = EdgeTriangles();
            List<(float ratio, int a, int b, Vector2Int tris)> candidates = new();
            foreach (KeyValuePair<long, Vector2Int> edge in edges)
            {
                if (edge.Value.y < 0) continue; // ring edge: shared with the tube, never split
                int a = (int)(edge.Key >> 32);
                int b = (int)(edge.Key & 0xffffffff);
                float ratio = Vector3.Distance(_positions[a], _positions[b]) / Target(a, b);
                if (ratio > SplitRatio)
                    candidates.Add((ratio, a, b, edge.Value));
            }
            if (candidates.Count == 0) return false;
            candidates.Sort((p, q) => q.ratio.CompareTo(p.ratio));
            int stableCount = _triangles.Count;
            bool[] dirty = new bool[stableCount];
            bool any = false;
            foreach ((float _, int a, int b, Vector2Int tris) in candidates)
            {
                if (dirty[tris.x] || dirty[tris.y]) continue;
                if (_positions.Count >= _vertexBudget)
                {
                    BudgetReached = true;
                    break;
                }
                dirty[tris.x] = dirty[tris.y] = true;
                // The chord midpoint always splits both triangles cleanly; the projected point
                // is used only if neither half folds or collapses (Phase 7 M2).
                Vector3 chord = 0.5f * (_positions[a] + _positions[b]);
                Vector3 projected = Project(chord, Vector3.Distance(_positions[a], _positions[b]));
                bool clean = SplitKeepsShape(tris.x, a, b, projected) && SplitKeepsShape(tris.y, a, b, projected);
                int m = AddVertex(clean ? projected : chord);
                SplitTriangle(tris.x, a, b, m);
                SplitTriangle(tris.y, a, b, m);
                any = true;
            }
            return any;
        }

        // Whether splitting triangle t at a point on edge (a, b) keeps both halves facing the
        // way t faces and not degenerate.
        private bool SplitKeepsShape(int t, int a, int b, Vector3 point)
        {
            Vector3Int tri = _triangles[t];
            int u = HasDirected(tri, a, b) ? a : b;
            int v = u == a ? b : a;
            int w = Opposite(tri, a, b);
            Vector3 before = Normal(tri).normalized;
            float facing = TriangleFacing(tri);
            return Keeps(_positions[u], point, _positions[w]) && Keeps(point, _positions[v], _positions[w]);

            bool Keeps(Vector3 p0, Vector3 p1, Vector3 p2) =>
                Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0).normalized, before) >= MinimumTurnCosine &&
                Quality(p0, p1, p2) >= MinimumQuality &&
                StillFaces(p0, p1, p2, facing);
        }

        private void SplitTriangle(int t, int a, int b, int m)
        {
            Vector3Int tri = _triangles[t];
            int u = HasDirected(tri, a, b) ? a : b;
            int v = u == a ? b : a;
            int w = Opposite(tri, a, b);
            _triangles[t] = new Vector3Int(u, m, w);
            _triangles.Add(new Vector3Int(m, v, w));
        }

        private int AddVertex(Vector3 position)
        {
            _positions.Add(position);
            _deleted.Add(false);
            _size.Add(_sizing(position));
            return _positions.Count - 1;
        }

        // ---- Collapse --------------------------------------------------------------

        private bool CollapseShortEdges()
        {
            Dictionary<long, Vector2Int> edges = EdgeTriangles();
            List<(float ratio, int a, int b)> candidates = new();
            foreach (KeyValuePair<long, Vector2Int> edge in edges)
            {
                if (edge.Value.y < 0) continue;
                int a = (int)(edge.Key >> 32);
                int b = (int)(edge.Key & 0xffffffff);
                if (IsFixed(a) && IsFixed(b)) continue;
                float ratio = Vector3.Distance(_positions[a], _positions[b]) / Target(a, b);
                if (ratio < CollapseRatio)
                    candidates.Add((ratio, a, b));
            }
            if (candidates.Count == 0) return false;
            candidates.Sort((p, q) => p.ratio.CompareTo(q.ratio));
            BuildIncidence();
            bool[] touched = new bool[_positions.Count];
            bool any = false;
            foreach ((float _, int a, int b) in candidates)
            {
                if (touched[a] || touched[b]) continue;
                int remove = IsFixed(a) ? b : a;
                int keep = remove == a ? b : a;
                Vector3 target = IsFixed(keep) ? _positions[keep] : 0.5f * (_positions[a] + _positions[b]);
                float targetSize = IsFixed(keep) ? _size[keep] : Target(a, b);
                // Checked at the projected position, where the vertex will be (Phase 7 M2).
                if (!IsFixed(keep))
                    target = Project(target, targetSize);
                if (!CanCollapse(remove, keep, target, targetSize))
                    continue;

                ApplyCollapse(remove, keep, target, targetSize);
                Touch(remove);
                Touch(keep);
                any = true;
            }
            return any;

            void Touch(int v)
            {
                touched[v] = true;
                for (int i = _incidenceStart[v]; i < _incidenceStart[v + 1]; i++)
                {
                    Vector3Int tri = _triangles[_incidence[i]];
                    if (tri.x < 0) continue;
                    touched[tri.x] = touched[tri.y] = touched[tri.z] = true;
                }
            }
        }

        // Merges remove into keep at target. Needs the incidence of BuildIncidence.
        private void ApplyCollapse(int remove, int keep, Vector3 target, float targetSize)
        {
            for (int i = _incidenceStart[remove]; i < _incidenceStart[remove + 1]; i++)
            {
                int t = _incidence[i];
                Vector3Int tri = _triangles[t];
                if (tri.x < 0) continue;
                if (tri.x == keep || tri.y == keep || tri.z == keep)
                {
                    _triangles[t] = new Vector3Int(-1, -1, -1);
                    continue;
                }
                _triangles[t] = new Vector3Int(
                    tri.x == remove ? keep : tri.x,
                    tri.y == remove ? keep : tri.y,
                    tri.z == remove ? keep : tri.z);
            }
            _positions[keep] = target;
            _size[keep] = targetSize;
            _deleted[remove] = true;
        }

        private bool CanCollapse(int remove, int keep, Vector3 target, float targetSize,
            float minimumQuality = 0.2f, float reach = SplitRatio, float minimumFacing = MinimumFacing)
        {
            // Link condition: the edge's two opposite vertices are the only shared neighbours.
            Neighbours(remove, _removeNeighbours);
            Neighbours(keep, _keepNeighbours);
            int shared = 0;
            foreach (int v in _removeNeighbours)
            {
                if (_keepNeighbours.Contains(v)) shared++;
            }
            if (shared != 2) return false;

            foreach (int v in _removeNeighbours)
            {
                if (v != keep && (target - _positions[v]).sqrMagnitude > Squared(reach * 0.5f * (targetSize + _size[v])))
                    return false;
            }
            if (!IsFixed(keep))
            {
                foreach (int v in _keepNeighbours)
                {
                    if (v != remove && (target - _positions[v]).sqrMagnitude > Squared(reach * 0.5f * (targetSize + _size[v])))
                        return false;
                }
            }

            // No surviving triangle may flip or become a sliver.
            return Survives(remove) && Survives(keep);

            bool Survives(int vertex)
            {
                for (int i = _incidenceStart[vertex]; i < _incidenceStart[vertex + 1]; i++)
                {
                    Vector3Int tri = _triangles[_incidence[i]];
                    if (tri.x < 0) continue;
                    bool hasRemove = tri.x == remove || tri.y == remove || tri.z == remove;
                    bool hasKeep = tri.x == keep || tri.y == keep || tri.z == keep;
                    if (hasRemove && hasKeep) continue;
                    Vector3 before = Normal(tri);
                    Vector3 p0 = Moved(tri.x), p1 = Moved(tri.y), p2 = Moved(tri.z);
                    Vector3 after = Vector3.Cross(p1 - p0, p2 - p0);
                    if (Vector3.Dot(before.normalized, after.normalized) < 0.5f) return false;
                    if (Quality(p0, p1, p2) < minimumQuality) return false;
                    if (Facing(p0, p1, p2) < Mathf.Min(minimumFacing, TriangleFacing(tri)) - 1e-4f) return false;
                }
                return true;
            }

            Vector3 Moved(int v) => v == remove || v == keep ? target : _positions[v];
        }

        private static float Squared(float x) => x * x;

        private void Neighbours(int v, List<int> result)
        {
            result.Clear();
            for (int i = _incidenceStart[v]; i < _incidenceStart[v + 1]; i++)
            {
                Vector3Int tri = _triangles[_incidence[i]];
                if (tri.x < 0) continue;
                AddUnique(tri.x);
                AddUnique(tri.y);
                AddUnique(tri.z);
            }

            void AddUnique(int u)
            {
                if (u != v && !result.Contains(u)) result.Add(u);
            }
        }

        // ---- Flip ------------------------------------------------------------------

        private bool FlipTowardsRegularValence()
        {
            Dictionary<long, Vector2Int> edges = EdgeTriangles();
            int[] valence = new int[_positions.Count];
            foreach (long key in edges.Keys)
            {
                valence[(int)(key >> 32)]++;
                valence[(int)(key & 0xffffffff)]++;
            }
            bool[] dirty = new bool[_triangles.Count];
            List<long> keys = new(edges.Keys);
            bool any = false;
            foreach (long key in keys)
            {
                Vector2Int tris = edges[key];
                if (tris.y < 0 || dirty[tris.x] || dirty[tris.y]) continue;
                int a0 = (int)(key >> 32);
                int b0 = (int)(key & 0xffffffff);
                Vector3Int t0 = _triangles[tris.x];
                Vector3Int t1 = _triangles[tris.y];
                int a = HasDirected(t0, a0, b0) ? a0 : b0;
                int b = a == a0 ? b0 : a0;
                int c = Opposite(t0, a, b);
                int d = Opposite(t1, a, b);
                if (c == d || edges.ContainsKey(Key(c, d))) continue;

                int before = Deviation(a, 0) + Deviation(b, 0) + Deviation(c, 0) + Deviation(d, 0);
                int after = Deviation(a, -1) + Deviation(b, -1) + Deviation(c, 1) + Deviation(d, 1);
                if (after >= before) continue;

                Vector3Int n0 = new(a, d, c);
                Vector3Int n1 = new(d, b, c);
                Vector3 average = (Normal(t0).normalized + Normal(t1).normalized).normalized;
                if (Vector3.Dot(Normal(n0).normalized, average) < 0.5f ||
                    Vector3.Dot(Normal(n1).normalized, average) < 0.5f)
                    continue;
                float oldFacing = Mathf.Min(TriangleFacing(t0), TriangleFacing(t1));
                if (!StillFaces(n0, oldFacing) || !StillFaces(n1, oldFacing))
                    continue;
                float oldQuality = Mathf.Min(TriangleQuality(t0), TriangleQuality(t1));
                float newQuality = Mathf.Min(TriangleQuality(n0), TriangleQuality(n1));
                if (newQuality < 0.5f * oldQuality || newQuality < 0.1f) continue;

                _triangles[tris.x] = n0;
                _triangles[tris.y] = n1;
                dirty[tris.x] = dirty[tris.y] = true;
                valence[a]--; valence[b]--; valence[c]++; valence[d]++;
                edges.Remove(key);
                edges[Key(c, d)] = new Vector2Int(tris.x, tris.y);
                any = true;

                int Deviation(int v, int change)
                {
                    int target = IsFixed(v) ? 4 : 6;
                    int delta = valence[v] + change - target;
                    return delta * delta;
                }
            }
            return any;
        }

        private float TriangleQuality(Vector3Int t) =>
            Quality(_positions[t.x], _positions[t.y], _positions[t.z]);

        // ---- Slivers ---------------------------------------------------------------
        // After the rounds, a triangle below SliverQuality has its longest edge flipped (a
        // cap: one wide angle) or, failing that, its shortest edge collapsed (a needle), with
        // the same checks as the rounds (Phase 7 M2).

        private bool RemoveSlivers()
        {
            Dictionary<long, Vector2Int> edges = EdgeTriangles();
            BuildIncidence();
            bool[] dirty = new bool[_triangles.Count];
            bool[] touched = new bool[_positions.Count];
            bool any = false;
            // Worst first, so the operations on milder slivers do not lock the worst ones.
            List<(float quality, int triangle)> slivers = new();
            for (int t = 0; t < _triangles.Count; t++)
            {
                Vector3Int candidate = _triangles[t];
                if (candidate.x < 0) continue;
                float quality = TriangleQuality(candidate);
                if (quality < SliverQuality) slivers.Add((quality, t));
            }
            slivers.Sort((p, q) => p.quality.CompareTo(q.quality));
            foreach ((float _, int t) in slivers)
            {
                Vector3Int tri = _triangles[t];
                if (tri.x < 0 || dirty[t]) continue;
                Vector2Int longest = default, shortest = default;
                float most = -1f, least = float.MaxValue;
                for (int e = 0; e < 3; e++)
                {
                    int a = tri[e];
                    int b = tri[(e + 1) % 3];
                    float length = (_positions[a] - _positions[b]).sqrMagnitude;
                    if (length > most) { most = length; longest = new Vector2Int(a, b); }
                    if (length < least) { least = length; shortest = new Vector2Int(a, b); }
                }
                if (TryFlip(t, longest.x, longest.y) || TryMergeAcross(t, longest.x, longest.y) ||
                    TryCollapse(shortest.x, shortest.y))
                    any = true;
            }
            return any;

            bool TryFlip(int t, int a0, int b0)
            {
                if (touched[a0] || touched[b0]) return false;
                if (!edges.TryGetValue(Key(a0, b0), out Vector2Int pair) || pair.y < 0) return false;
                int other = pair.x == t ? pair.y : pair.x;
                if (dirty[other]) return false;
                Vector3Int t0 = _triangles[t];
                Vector3Int t1 = _triangles[other];
                int a = HasDirected(t0, a0, b0) ? a0 : b0;
                int b = a == a0 ? b0 : a0;
                int c = Opposite(t0, a, b);
                int d = Opposite(t1, a, b);
                if (c == d || edges.ContainsKey(Key(c, d))) return false;
                Vector3Int n0 = new(a, d, c);
                Vector3Int n1 = new(d, b, c);
                float before = Mathf.Min(TriangleQuality(t0), TriangleQuality(t1));
                if (Mathf.Min(TriangleQuality(n0), TriangleQuality(n1)) <= before) return false;
                float facing = Mathf.Min(TriangleFacing(t0), TriangleFacing(t1));
                if (!StaysOutward(n0, facing) || !StaysOutward(n1, facing)) return false;
                _triangles[t] = n0;
                _triangles[other] = n1;
                dirty[t] = dirty[other] = true;
                touched[a] = touched[b] = touched[c] = touched[d] = true;
                edges.Remove(Key(a0, b0));
                edges[Key(c, d)] = pair;
                return true;
            }

            // Two caps back to back across their long edge (a thin quadrilateral): a flip
            // gives two needles, so merge the two vertices beside the edge instead, which
            // deletes both triangles (a flip and a collapse in one checked step).
            bool TryMergeAcross(int t, int a, int b)
            {
                if (touched[a] || touched[b]) return false;
                if (!edges.TryGetValue(Key(a, b), out Vector2Int pair) || pair.y < 0) return false;
                int other = pair.x == t ? pair.y : pair.x;
                if (dirty[other]) return false;
                int v1 = Opposite(_triangles[t], a, b);
                int v2 = Opposite(_triangles[other], a, b);
                if (v1 == v2 || touched[v1] || touched[v2] || (IsFixed(v1) && IsFixed(v2))) return false;
                int remove = IsFixed(v1) ? v2 : v1;
                int keep = remove == v1 ? v2 : v1;
                Neighbours(remove, _removeNeighbours);
                Neighbours(keep, _keepNeighbours);
                if (_keepNeighbours.Contains(remove)) return false;
                int shared = 0;
                foreach (int v in _removeNeighbours)
                {
                    if (_keepNeighbours.Contains(v)) shared++;
                }
                if (shared != 2) return false;
                float targetSize = IsFixed(keep) ? _size[keep] : 0.5f * (_size[v1] + _size[v2]);
                Vector3 target = IsFixed(keep)
                    ? _positions[keep]
                    : Project(0.5f * (_positions[v1] + _positions[v2]), targetSize);
                if (!Survives(remove) || !Survives(keep)) return false;

                Mark(remove);
                Mark(keep);
                _triangles[t] = new Vector3Int(-1, -1, -1);
                _triangles[other] = new Vector3Int(-1, -1, -1);
                for (int i = _incidenceStart[remove]; i < _incidenceStart[remove + 1]; i++)
                {
                    int u = _incidence[i];
                    Vector3Int tri = _triangles[u];
                    if (tri.x < 0) continue;
                    _triangles[u] = new Vector3Int(
                        tri.x == remove ? keep : tri.x,
                        tri.y == remove ? keep : tri.y,
                        tri.z == remove ? keep : tri.z);
                }
                _positions[keep] = target;
                _size[keep] = targetSize;
                _deleted[remove] = true;
                return true;

                bool Survives(int vertex)
                {
                    for (int i = _incidenceStart[vertex]; i < _incidenceStart[vertex + 1]; i++)
                    {
                        int u = _incidence[i];
                        if (u == t || u == other) continue;
                        Vector3Int tri = _triangles[u];
                        if (tri.x < 0) continue;
                        Vector3 p0 = Moved(tri.x), p1 = Moved(tri.y), p2 = Moved(tri.z);
                        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0).normalized, Normal(tri).normalized) < 0.5f)
                            return false;
                        if (Quality(p0, p1, p2) < 0.05f) return false;
                        if (!StaysOutward(p0, p1, p2, TriangleFacing(tri))) return false;
                    }
                    return true;
                }

                Vector3 Moved(int v) => v == remove || v == keep ? target : _positions[v];
            }

            bool TryCollapse(int a, int b)
            {
                if (touched[a] || touched[b] || (IsFixed(a) && IsFixed(b))) return false;
                int remove = IsFixed(a) ? b : a;
                int keep = remove == a ? b : a;
                Vector3 target = IsFixed(keep) ? _positions[keep] : 0.5f * (_positions[a] + _positions[b]);
                float targetSize = IsFixed(keep) ? _size[keep] : Target(a, b);
                if (!IsFixed(keep))
                    target = Project(target, targetSize);
                // A sliver is worse than anything this leaves: accept survivors above 0.05,
                // and edges up to twice the target length.
                if (!CanCollapse(remove, keep, target, targetSize, 0.05f, 2f * SplitRatio, 0f)) return false;
                Mark(remove);
                Mark(keep);
                ApplyCollapse(remove, keep, target, targetSize);
                return true;
            }

            void Mark(int v)
            {
                touched[v] = true;
                for (int i = _incidenceStart[v]; i < _incidenceStart[v + 1]; i++)
                {
                    int t = _incidence[i];
                    dirty[t] = true;
                    Vector3Int tri = _triangles[t];
                    if (tri.x < 0) continue;
                    touched[tri.x] = touched[tri.y] = touched[tri.z] = true;
                }
            }
        }

        // ---- Facing ----------------------------------------------------------------
        // A triangle faces the surface when its normal points along the field's gradient at
        // its centroid. An operation may not leave a triangle facing worse than the one it
        // replaces, below MinimumFacing: that is what folds a patch (Phase 7 M2).

        private float TriangleFacing(Vector3Int t) =>
            Facing(_positions[t.x], _positions[t.y], _positions[t.z]);

        private float Facing(Vector3 p0, Vector3 p1, Vector3 p2)
        {
            Vector3 normal = Vector3.Cross(p1 - p0, p2 - p0);
            float area = normal.magnitude;
            if (area <= 1e-20f) return -1f;
            _field((p0 + p1 + p2) / 3f, out Vector3 gradient);
            float length = gradient.magnitude;
            return length < 1e-6f ? 1f : Vector3.Dot(normal, gradient) / (area * length);
        }

        private bool StillFaces(Vector3 p0, Vector3 p1, Vector3 p2, float before) =>
            Facing(p0, p1, p2) >= Mathf.Min(MinimumFacing, before) - 1e-4f;

        // The sliver pass only forbids folding: a triangle may not turn to face inward.
        private bool StaysOutward(Vector3 p0, Vector3 p1, Vector3 p2, float before) =>
            Facing(p0, p1, p2) >= Mathf.Min(0f, before) - 1e-4f;

        private bool StaysOutward(Vector3Int t, float before) =>
            StaysOutward(_positions[t.x], _positions[t.y], _positions[t.z], before);

        private bool StillFaces(Vector3Int t, float before) =>
            StillFaces(_positions[t.x], _positions[t.y], _positions[t.z], before);

        // ---- Relaxation and projection ----------------------------------------------

        private void RelaxAndProject(int iterations)
        {
            for (int iteration = 0; iteration < iterations; iteration++)
            {
                int count = _positions.Count;
                Vector3[] centroid = new Vector3[count];
                Vector3[] normal = new Vector3[count];
                float[] area = new float[count];
                foreach (Vector3Int t in _triangles)
                {
                    if (t.x < 0) continue;
                    Vector3 n = Normal(t);
                    float a = n.magnitude;
                    Vector3 c = (_positions[t.x] + _positions[t.y] + _positions[t.z]) / 3f;
                    Add(t.x); Add(t.y); Add(t.z);

                    void Add(int v)
                    {
                        centroid[v] += a * c;
                        normal[v] += n;
                        area[v] += a;
                    }
                }
                BuildIncidence();
                for (int v = _boundaryCount; v < count; v++)
                {
                    if (_deleted[v] || area[v] <= 0f) continue;
                    Vector3 p = _positions[v];
                    Vector3 n = normal[v].normalized;
                    Vector3 move = centroid[v] / area[v] - p;
                    Vector3 moved = Project(p + move - Vector3.Dot(move, n) * n, _size[v]);
                    // A move that folds or collapses a triangle around the vertex is undone
                    // (Phase 7 M2): the vertex waits for the next round.
                    if (!MoveKeepsShape(v, moved)) continue;
                    _positions[v] = moved;
                    _size[v] = _sizing(moved);
                }
            }
        }

        // Projects free vertices onto the surface without moving them along it, with the
        // checks of a relaxation move, after the sliver pass (Phase 7 M3).
        private void Settle(int iterations)
        {
            BuildIncidence();
            for (int iteration = 0; iteration < iterations; iteration++)
            {
                bool any = false;
                for (int v = _boundaryCount; v < _positions.Count; v++)
                {
                    if (_deleted[v]) continue;
                    Vector3 moved = Project(_positions[v], _size[v]);
                    if ((moved - _positions[v]).sqrMagnitude < Squared(1e-3f * _size[v]) || !MoveKeepsShape(v, moved))
                        continue;
                    _positions[v] = moved;
                    any = true;
                }
                if (!any) break;
            }
        }

        private bool MoveKeepsShape(int vertex, Vector3 position)
        {
            for (int i = _incidenceStart[vertex]; i < _incidenceStart[vertex + 1]; i++)
            {
                Vector3Int tri = _triangles[_incidence[i]];
                if (tri.x < 0) continue;
                Vector3 before = Normal(tri).normalized;
                Vector3 p0 = tri.x == vertex ? position : _positions[tri.x];
                Vector3 p1 = tri.y == vertex ? position : _positions[tri.y];
                Vector3 p2 = tri.z == vertex ? position : _positions[tri.z];
                // A triangle that faces the surface afterwards may turn by any angle: the turn
                // limit is relative to the triangle as it is, which is wrong where a vertex sank
                // into the surface, and it held such dents in place (Phase 7 M3).
                if (Facing(p0, p1, p2) < MinimumFacing)
                {
                    if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0).normalized, before) < MinimumTurnCosine)
                        return false;
                    if (!StillFaces(p0, p1, p2, TriangleFacing(tri)))
                        return false;
                }
                if (Quality(p0, p1, p2) < MinimumQuality &&
                    Quality(p0, p1, p2) < Quality(_positions[tri.x], _positions[tri.y], _positions[tri.z]))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Moves a point onto the surface, by at most <paramref name="limit"/> in all. Each step
        /// goes along the normalised gradient by the field value, which is distance-like. A
        /// Newton step (value over the squared gradient length) is not used: in the crotch
        /// between two branches the blended gradient almost cancels, and such a step threw
        /// points onto another part of the surface (Phase 7 M2).
        /// </summary>
        private Vector3 Project(Vector3 point, float limit)
        {
            Vector3 start = point;
            for (int step = 0; step < 8; step++)
            {
                float value = _field(point, out Vector3 gradient);
                float length = gradient.magnitude;
                if (length < 1e-6f) break;
                point -= value * gradient / length;
                if (Mathf.Abs(value) < 1e-5f) break;
            }
            Vector3 offset = point - start;
            float distance = offset.magnitude;
            return distance > limit ? start + offset * (limit / distance) : point;
        }

        // ---- Compaction ------------------------------------------------------------

        private void Compact()
        {
            int[] remap = new int[_positions.Count];
            List<Vector3> positions = new(_positions.Count);
            List<float> sizes = new(_positions.Count);
            for (int v = 0; v < _positions.Count; v++)
            {
                if (_deleted[v] && v >= _boundaryCount)
                {
                    remap[v] = -1;
                    continue;
                }
                remap[v] = positions.Count;
                positions.Add(_positions[v]);
                sizes.Add(_size[v]);
            }
            List<Vector3Int> triangles = new(_triangles.Count);
            foreach (Vector3Int t in _triangles)
            {
                if (t.x < 0) continue;
                triangles.Add(new Vector3Int(remap[t.x], remap[t.y], remap[t.z]));
            }
            _positions.Clear();
            _positions.AddRange(positions);
            _triangles.Clear();
            _triangles.AddRange(triangles);
            _size.Clear();
            _size.AddRange(sizes);
            _deleted.Clear();
            for (int i = 0; i < _positions.Count; i++) _deleted.Add(false);
        }
    }
}
