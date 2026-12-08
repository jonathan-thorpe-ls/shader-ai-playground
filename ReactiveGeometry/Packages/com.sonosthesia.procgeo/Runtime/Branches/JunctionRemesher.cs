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

        private readonly List<Vector3> _positions;
        private readonly List<bool> _deleted = new();
        private readonly List<float> _size = new();
        private readonly Dictionary<long, Vector2Int> _edges = new();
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
            for (int i = 0; i < positions.Count; i++)
            {
                _deleted.Add(false);
                _size.Add(sizing(positions[i]));
            }
        }

        public IReadOnlyList<Vector3> Positions => _positions;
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
            Compact();
        }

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
                dirty[tris.x] = dirty[tris.y] = true;
                int m = AddVertex(Project(0.5f * (_positions[a] + _positions[b])));
                SplitTriangle(tris.x, a, b, m);
                SplitTriangle(tris.y, a, b, m);
                any = true;
            }
            return any;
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
                if (!CanCollapse(remove, keep, target, targetSize))
                    continue;
                if (!IsFixed(keep))
                    target = Project(target);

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

        private bool CanCollapse(int remove, int keep, Vector3 target, float targetSize)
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
                if (v != keep && (target - _positions[v]).sqrMagnitude > Squared(SplitRatio * 0.5f * (targetSize + _size[v])))
                    return false;
            }
            if (!IsFixed(keep))
            {
                foreach (int v in _keepNeighbours)
                {
                    if (v != remove && (target - _positions[v]).sqrMagnitude > Squared(SplitRatio * 0.5f * (targetSize + _size[v])))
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
                    if (Quality(p0, p1, p2) < 0.2f) return false;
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
                for (int v = _boundaryCount; v < count; v++)
                {
                    if (_deleted[v] || area[v] <= 0f) continue;
                    Vector3 p = _positions[v];
                    Vector3 n = normal[v].normalized;
                    Vector3 move = centroid[v] / area[v] - p;
                    _positions[v] = Project(p + move - Vector3.Dot(move, n) * n);
                    _size[v] = _sizing(_positions[v]);
                }
            }
        }

        private Vector3 Project(Vector3 point)
        {
            for (int step = 0; step < 6; step++)
            {
                float value = _field(point, out Vector3 gradient);
                float length = gradient.sqrMagnitude;
                if (length < 1e-12f) break;
                point -= value * gradient / length;
                if (Mathf.Abs(value) < 1e-5f) break;
            }
            return point;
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
