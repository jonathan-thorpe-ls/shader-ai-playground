using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Tuning for <see cref="BranchRingHullMesher"/>.</summary>
    public struct BranchMeshSettings
    {
        /// <summary>Target edge length around a ring; sets the ring vertex count per branch.</summary>
        public float targetEdgeLength;
        public int minimumRingVertices;
        public int maximumRingVertices;
        /// <summary>
        /// Ring spacing along a branch as a multiple of the local ring edge length. With
        /// alternate rings turned by half a step, 0.87 (sqrt(3)/2) gives equilateral triangles.
        /// </summary>
        public float ringSpacing;
        /// <summary>Remeshing rounds per junction or cap patch; 0 keeps the initial hull or fan.</summary>
        public int junctionRounds;
        /// <summary>Clearance between a junction ring plane and the other rings, as a fraction of the ring radius.</summary>
        public float supportMargin;
        /// <summary>Largest cut-back at the start of a branch, as a fraction of its length.</summary>
        public float maximumStartCutBack;
        /// <summary>Shortest tube left between a branch's two cut-backs, as a fraction of its length.</summary>
        public float minimumTube;

        public static BranchMeshSettings FromEdgeLength(float edgeLength) => new()
        {
            targetEdgeLength = Mathf.Max(0.005f, edgeLength),
            minimumRingVertices = 6,
            maximumRingVertices = 32,
            ringSpacing = 0.87f,
            junctionRounds = 3,
            supportMargin = 0.03f,
            maximumStartCutBack = 0.75f,
            minimumTube = 0.1f
        };
    }

    /// <summary>
    /// Builds a closed, manifold branch mesh from a branch plan (Docs/ReactiveGeometry/Done/Rework-AfterPhase6.md section 8):
    /// <list type="number">
    /// <item>each branch is swept as rings with a vertex count set by its radius;</item>
    /// <item>at a junction the parent's last ring and each child's first ring are cut back
    /// until every ring plane is a supporting plane of the other rings, with a margin;</item>
    /// <item>the junction patch is the convex hull of those rings plus one apex just outside
    /// each ring, with the apex faces removed, so the hole left is exactly each ring;</item>
    /// <item>the root and the tips are closed with rings shrinking to a pole;</item>
    /// <item>each junction patch is remeshed to the local ring edge length and faired so it
    /// meets every tube tangentially (<see cref="JunctionRemesher"/>).</item>
    /// </list>
    /// Ring vertices bind to the two samples either side of their ring. Junction vertices
    /// blend the bindings of the junction's rings by distance, so they never bind outside
    /// the branches meeting at their junction.
    /// </summary>
    internal static class BranchRingHullMesher
    {
        public static BranchMeshData Build(BranchGraphPlan plan, BranchMeshSettings settings)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            Builder builder = new(plan, settings);
            return builder.Build();
        }

        private readonly struct RingFrame
        {
            public readonly SkinInfluences Indices;
            public readonly Vector4 Weights;
            public readonly int Segment;
            public readonly float Blend;
            public readonly Vector3 Centre;
            public readonly Vector3 Tangent;
            public readonly Vector3 Normal;
            public readonly Vector3 Binormal;
            public readonly float Radius;

            public RingFrame(
                SkinInfluences indices, Vector4 weights, int segment, float blend,
                Vector3 centre, Vector3 tangent, Vector3 normal, Vector3 binormal, float radius)
            {
                Indices = indices;
                Weights = weights;
                Segment = segment;
                Blend = blend;
                Centre = centre;
                Tangent = tangent;
                Normal = normal;
                Binormal = binormal;
                Radius = radius;
            }
        }

        /// <summary>A tapered tube around a sample polyline; distance is negative inside.</summary>
        /// <remarks>
        /// The remesher evaluates it hundreds of thousands of times per tree, so the segments
        /// are stored as plain floats and the distance is written without Vector3 operators,
        /// which are not inlined in the Editor's Debug code (Phase 7 M3: the field took a
        /// third to a half less time there). The operations are those of the Vector3 form, in
        /// the same order; results agree up to rounding.
        /// </remarks>
        private readonly struct Capsule
        {
            // Per segment: start (3), direction (3), squared length clamped away from 0,
            // start radius, end radius.
            private const int Stride = 9;
            private readonly float[] _segments;

            public Capsule(Vector3[] points, float[] radii)
            {
                int count = Mathf.Max(0, points.Length - 1);
                _segments = new float[count * Stride];
                for (int i = 0; i < count; i++)
                {
                    Vector3 a = points[i];
                    Vector3 ab = points[i + 1] - a;
                    int o = i * Stride;
                    _segments[o] = a.x;
                    _segments[o + 1] = a.y;
                    _segments[o + 2] = a.z;
                    _segments[o + 3] = ab.x;
                    _segments[o + 4] = ab.y;
                    _segments[o + 5] = ab.z;
                    _segments[o + 6] = Mathf.Max(ab.x * ab.x + ab.y * ab.y + ab.z * ab.z, 1e-12f);
                    _segments[o + 7] = radii[i];
                    _segments[o + 8] = radii[i + 1];
                }
            }

            public float Distance(Vector3 point, out Vector3 gradient)
            {
                float best = float.MaxValue;
                gradient = Vector3.up;
                float px = point.x, py = point.y, pz = point.z;
                float[] s = _segments;
                for (int o = 0; o < s.Length; o += Stride)
                {
                    float ax = s[o], ay = s[o + 1], az = s[o + 2];
                    float bx = s[o + 3], by = s[o + 4], bz = s[o + 5];
                    float t = ((px - ax) * bx + (py - ay) * by + (pz - az) * bz) / s[o + 6];
                    t = t < 0f ? 0f : t > 1f ? 1f : t;
                    float ox = px - (ax + bx * t);
                    float oy = py - (ay + by * t);
                    float oz = pz - (az + bz * t);
                    float length = (float)Math.Sqrt(ox * ox + oy * oy + oz * oz);
                    float r0 = s[o + 7];
                    float distance = length - (r0 + (s[o + 8] - r0) * t);
                    if (distance < best)
                    {
                        best = distance;
                        if (length > 1e-9f) gradient = new Vector3(ox / length, oy / length, oz / length);
                    }
                }
                return best;
            }
        }

        private sealed class Builder
        {
            private readonly BranchGraphPlan _plan;
            private readonly BranchMeshSettings _settings;
            private readonly PathSetData _paths;
            private readonly int[] _ringVertices;
            private readonly float[] _startCut;
            private readonly float[] _endCut;
            private readonly int[] _startRing;
            private readonly int[] _endRing;
            private readonly List<int>[] _children;
            private readonly MeshLists _mesh = new();

            public Builder(BranchGraphPlan plan, BranchMeshSettings settings)
            {
                _plan = plan;
                _settings = settings;
                _paths = plan.ToPathSetData();
                int count = plan.BranchCount;
                _ringVertices = new int[count];
                _startCut = new float[count];
                _endCut = new float[count];
                _startRing = new int[count];
                _endRing = new int[count];
                _children = new List<int>[count];
                for (int b = 0; b < count; b++)
                    _children[b] = new List<int>();
                for (int b = 0; b < count; b++)
                {
                    BranchRecord branch = plan.Branches[b];
                    if (branch.SampleCount < 2)
                        throw new GeometryGenerationException($"Branch {b} has fewer than two samples.");
                    if (branch.ParentId != PathRecord.NoParent)
                    {
                        BranchRecord parent = plan.Branches[branch.ParentId];
                        if (branch.ParentSample != parent.SampleOffset + parent.SampleCount - 1)
                            throw new GeometryGenerationException(
                                $"Branch {b} attaches before the end of branch {branch.ParentId}; " +
                                "the ring-hull mesher needs children at the parent's last sample.");
                        _children[branch.ParentId].Add(b);
                    }
                    float radius = Mathf.Max(SampleRadius(b, 0), 1e-4f);
                    int segments = Mathf.RoundToInt(2f * Mathf.PI * radius / _settings.targetEdgeLength);
                    _ringVertices[b] = Mathf.Clamp(
                        segments, _settings.minimumRingVertices, _settings.maximumRingVertices);
                }
            }

            public BranchMeshData Build()
            {
                // Cut-backs first: parents before children, so limits use final values.
                for (int b = 0; b < _plan.BranchCount; b++)
                {
                    if (_children[b].Count > 0)
                        SolveJunction(b);
                }
                for (int b = 0; b < _plan.BranchCount; b++)
                    BuildBranch(b);
                // Caps and junction patches are prepared in order (the hull checks may throw),
                // remeshed independently in parallel, then committed in order so the result
                // does not depend on scheduling.
                List<PendingPatch> pending = new();
                for (int b = 0; b < _plan.BranchCount; b++)
                {
                    if (_plan.Branches[b].ParentId == PathRecord.NoParent)
                        pending.Add(BuildCap(b, atStart: true));
                    if (_children[b].Count == 0)
                        pending.Add(BuildCap(b, atStart: false));
                }
                for (int b = 0; b < _plan.BranchCount; b++)
                {
                    if (_children[b].Count > 0)
                        pending.Add(BuildJunction(b));
                }
                int rounds = _settings.junctionRounds;
                System.Threading.Tasks.Parallel.For(0, pending.Count, i => pending[i].Remesher.Run(rounds));
                foreach (PendingPatch patch in pending)
                    patch.Commit();
                BranchMeshData data = _mesh.ToData(_plan.BranchCount);
                foreach (PendingPatch patch in pending)
                {
                    if (patch.Remesher.BudgetReached)
                        data.PatchesAtVertexBudget++;
                    data.WorstPatchSurfaceOffset = Mathf.Max(data.WorstPatchSurfaceOffset, patch.Remesher.WorstSurfaceOffset);
                }
                return data;
            }

            // ---- Junction cut-back -------------------------------------------------------

            private void SolveJunction(int parent)
            {
                List<int> children = _children[parent];
                int count = children.Count + 1;
                float[] distance = new float[count];
                float[] limit = new float[count];
                for (int i = 0; i < count; i++)
                {
                    int branch = IncidentBranch(parent, children, i);
                    float length = Length(branch);
                    distance[i] = 1.25f * NodeRadius(parent, children, i);
                    // A child's start may take most of it; the parent's end gets what its own
                    // start cut-back (solved earlier, parents first) leaves above a minimum tube.
                    limit[i] = i == 0
                        ? length * (1f - _settings.minimumTube) - _startCut[parent]
                        : length * _settings.maximumStartCutBack;
                }

                Vector3[][] vertices = new Vector3[count][];
                RingFrame[] frames = new RingFrame[count];
                for (int iteration = 0; iteration < 500; iteration++)
                {
                    for (int i = 0; i < count; i++)
                    {
                        frames[i] = IncidentFrame(parent, children, i, distance[i]);
                        vertices[i] = RingPositions(frames[i], _ringVertices[IncidentBranch(parent, children, i)]);
                    }
                    bool moved = false;
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 outward = Outward(i, frames[i]);
                        float margin = _settings.supportMargin * frames[i].Radius + 1e-5f;
                        float violation = float.NegativeInfinity;
                        for (int j = 0; j < count; j++)
                        {
                            if (j == i) continue;
                            foreach (Vector3 v in vertices[j])
                                violation = Mathf.Max(violation, Vector3.Dot(v - frames[i].Centre, outward) + margin);
                        }
                        if (violation > 0f)
                        {
                            distance[i] += Mathf.Max(violation, 0.02f * frames[i].Radius);
                            moved = true;
                        }
                    }
                    for (int i = 0; i < count; i++)
                    {
                        if (distance[i] > limit[i])
                        {
                            int branch = IncidentBranch(parent, children, i);
                            throw new GeometryGenerationException(
                                $"The junction at the end of branch {parent} needs a cut-back of " +
                                $"{distance[i]:0.###} on branch {branch} (limit {limit[i]:0.###}). " +
                                "Sibling branches are too close in angle or too thick for their length; " +
                                "increase branchAngle or azimuthSpread, or reduce radii.");
                        }
                    }
                    if (!moved)
                    {
                        _endCut[parent] = distance[0];
                        for (int c = 0; c < children.Count; c++)
                            _startCut[children[c]] = distance[c + 1];
                        return;
                    }
                }
                throw new GeometryGenerationException($"The junction at the end of branch {parent} did not converge.");
            }

            private static int IncidentBranch(int parent, List<int> children, int incident) =>
                incident == 0 ? parent : children[incident - 1];

            private float NodeRadius(int parent, List<int> children, int incident) =>
                incident == 0
                    ? SampleRadius(parent, (int)_plan.Branches[parent].SampleCount - 1)
                    : SampleRadius(children[incident - 1], 0);

            private RingFrame IncidentFrame(int parent, List<int> children, int incident, float distance) =>
                incident == 0
                    ? Frame(parent, Length(parent) - distance)
                    : Frame(children[incident - 1], distance);

            // Ring plane normal pointing away from the junction node.
            private static Vector3 Outward(int incident, RingFrame frame) =>
                incident == 0 ? -frame.Tangent : frame.Tangent;

            // ---- Branch tubes and caps ------------------------------------------------

            private void BuildBranch(int b)
            {
                BranchRecord branch = _plan.Branches[b];
                int n = _ringVertices[b];
                float length = Length(b);
                bool root = branch.ParentId == PathRecord.NoParent;
                bool tip = _children[b].Count == 0;
                float start = root ? 0f : _startCut[b];
                float end = tip ? length : length - _endCut[b];
                if (end - start < 1e-4f)
                    throw new GeometryGenerationException($"Branch {b} is shorter than its junction cut-backs.");

                // Ring positions follow the local edge length: the parameter t(s) counts
                // ring spacings, ds / (ringSpacing * chord(r(s))), and rings sit at whole steps.
                const int Table = 64;
                float[] arc = new float[Table + 1];
                float[] steps = new float[Table + 1];
                for (int i = 0; i <= Table; i++)
                {
                    arc[i] = Mathf.Lerp(start, end, i / (float)Table);
                    if (i > 0)
                    {
                        float mid = 0.5f * (arc[i] + arc[i - 1]);
                        float spacing = _settings.ringSpacing * Chord(RadiusAt(b, mid), n);
                        steps[i] = steps[i - 1] + (arc[i] - arc[i - 1]) / Mathf.Max(spacing, 1e-5f);
                    }
                }
                int count = Mathf.Max(1, Mathf.RoundToInt(steps[Table]));

                List<int> rings = new();
                List<bool> halves = new();
                int cursor = 0;
                for (int step = 0; step <= count; step++)
                {
                    float wanted = steps[Table] * step / count;
                    while (cursor < Table - 1 && steps[cursor + 1] < wanted) cursor++;
                    float span = steps[cursor + 1] - steps[cursor];
                    float s = span > 0f
                        ? Mathf.Lerp(arc[cursor], arc[cursor + 1], (wanted - steps[cursor]) / span)
                        : arc[cursor];
                    if (step == 0) s = start;
                    if (step == count) s = end;
                    bool half = (halves.Count & 1) == 1;
                    int first = AddRing(b, Frame(b, s), n, s, half);
                    rings.Add(first);
                    halves.Add(half);
                    if (step == 0) _startRing[b] = first;
                    if (step == count) _endRing[b] = first;
                }
                for (int r = 0; r + 1 < rings.Count; r++)
                    Stitch(rings[r], halves[r], rings[r + 1], halves[r + 1], n, b);
            }

            // Closes the root (start) or a tip (end) with a dome: a fan from the pole,
            // remeshed onto the hemisphere that ends the branch capsule.
            private readonly struct PendingPatch
            {
                public readonly JunctionRemesher Remesher;
                public readonly Action Commit;

                public PendingPatch(JunctionRemesher remesher, Action commit)
                {
                    Remesher = remesher;
                    Commit = commit;
                }
            }

            private PendingPatch BuildCap(int b, bool atStart)
            {
                int n = _ringVertices[b];
                int ring = atStart ? _startRing[b] : _endRing[b];
                float sEnd = atStart ? 0f : Length(b);
                RingFrame end = Frame(b, sEnd);
                Vector3 axis = atStart ? -end.Tangent : end.Tangent;

                List<Vector3> local = new(n + 1);
                for (int k = 0; k < n; k++)
                    local.Add(_mesh.Positions[ring + k]);
                local.Add(end.Centre + axis * end.Radius);
                List<Vector3Int> fan = new(n);
                for (int k = 0; k < n; k++)
                {
                    int k1 = (k + 1) % n;
                    fan.Add(atStart ? new Vector3Int(n, k1, k) : new Vector3Int(k, k1, n));
                }

                Capsule capsule = atStart
                    ? BranchCapsule(b, 0f, 3f * end.Radius)
                    : BranchCapsule(b, Length(b) - 3f * end.Radius, Length(b));
                float chord = Chord(end.Radius, n);
                JunctionRemesher remesher = new(
                    local, fan, n, _ => chord,
                    (Vector3 point, out Vector3 gradient) => capsule.Distance(point, out gradient));
                return new PendingPatch(remesher, () =>
                {
                    IReadOnlyList<Vector3> refined = remesher.Positions;
                    int[] map = new int[refined.Count];
                    for (int k = 0; k < n; k++)
                        map[k] = ring + k;
                    for (int p = n; p < refined.Count; p++)
                    {
                        capsule.Distance(refined[p], out Vector3 normal);
                        float lift = Vector3.Dot(refined[p] - end.Centre, axis);
                        map[p] = AddVertex(b, end, refined[p], normal, atStart ? -lift : sEnd + lift, 0f);
                    }
                    foreach (Vector3Int face in remesher.Triangles)
                        _mesh.AddTriangle(map[face.x], map[face.y], map[face.z], (uint)b, BranchTriangleKind.Cap);
                });
            }

            // The tapered tube around the samples of branch b between arc lengths from and to.
            private Capsule BranchCapsule(int b, float from, float to)
            {
                BranchRecord branch = _plan.Branches[b];
                int offset = (int)branch.SampleOffset;
                int count = (int)branch.SampleCount;
                int first = 0;
                int last = count - 1;
                while (first < count - 2 && _plan.Samples[offset + first + 1].LocalDistance < from)
                    first++;
                while (last > first + 1 && _plan.Samples[offset + last - 1].LocalDistance > to)
                    last--;
                Vector3[] points = new Vector3[last - first + 1];
                float[] radii = new float[points.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    BranchSample sample = _plan.Samples[offset + first + i];
                    points[i] = sample.Position;
                    radii[i] = sample.Radius;
                }
                return new Capsule(points, radii);
            }

            private int AddRing(int b, RingFrame frame, int n, float s, bool half)
            {
                int first = _mesh.Count;
                Vector3[] positions = RingPositions(frame, n, half);
                for (int k = 0; k < n; k++)
                {
                    Vector3 radial = (positions[k] - frame.Centre) / Mathf.Max(frame.Radius, 1e-8f);
                    AddVertex(b, frame, positions[k], radial, s, k / (float)n);
                }
                return first;
            }

            private static Vector3[] RingPositions(RingFrame frame, int n, bool half = false)
            {
                Vector3[] positions = new Vector3[n];
                for (int k = 0; k < n; k++)
                {
                    float angle = 2f * Mathf.PI * (k + (half ? 0.5f : 0f)) / n;
                    positions[k] = frame.Centre +
                        (frame.Normal * Mathf.Cos(angle) + frame.Binormal * Mathf.Sin(angle)) * frame.Radius;
                }
                return positions;
            }

            // Triangles between ring a (smaller arc length) and ring b, outward-wound. A ring
            // turned by half a step sits between the vertices of its neighbours, which gives
            // near-equilateral triangles instead of split quads.
            private void Stitch(int a, bool aHalf, int b, bool bHalf, int n, int branch)
            {
                for (int k = 0; k < n; k++)
                {
                    int k1 = (k + 1) % n;
                    if (aHalf == bHalf)
                    {
                        _mesh.AddTriangle(a + k, a + k1, b + k1, (uint)branch);
                        _mesh.AddTriangle(a + k, b + k1, b + k, (uint)branch);
                    }
                    else if (bHalf)
                    {
                        _mesh.AddTriangle(a + k, a + k1, b + k, (uint)branch);
                        _mesh.AddTriangle(a + k1, b + k1, b + k, (uint)branch);
                    }
                    else
                    {
                        _mesh.AddTriangle(a + k, b + k1, b + k, (uint)branch);
                        _mesh.AddTriangle(a + k, a + k1, b + k1, (uint)branch);
                    }
                }
            }

            // ---- Junction patch -----------------------------------------------------

            private PendingPatch BuildJunction(int parent)
            {
                List<int> children = _children[parent];
                int count = children.Count + 1;
                List<Vector3d> points = new();
                List<int> globals = new();
                int[] ringStart = new int[count];
                int[] ringSize = new int[count];
                int[] apex = new int[count];
                float scale = 0f;
                for (int i = 0; i < count; i++)
                {
                    int branch = IncidentBranch(parent, children, i);
                    int first = i == 0 ? _endRing[parent] : _startRing[branch];
                    int n = _ringVertices[branch];
                    ringStart[i] = points.Count;
                    ringSize[i] = n;
                    for (int k = 0; k < n; k++)
                    {
                        points.Add(new Vector3d(_mesh.Positions[first + k]));
                        globals.Add(first + k);
                    }
                    RingFrame frame = i == 0
                        ? Frame(parent, Length(parent) - _endCut[parent])
                        : Frame(branch, _startCut[branch]);
                    scale = Mathf.Max(scale, frame.Radius);
                }
                for (int i = 0; i < count; i++)
                {
                    int branch = IncidentBranch(parent, children, i);
                    RingFrame frame = i == 0
                        ? Frame(parent, Length(parent) - _endCut[parent])
                        : Frame(branch, _startCut[branch]);
                    Vector3 outward = Outward(i, frame);
                    apex[i] = points.Count;
                    points.Add(new Vector3d(frame.Centre + outward * (0.001f * frame.Radius)));
                    globals.Add(-1);
                }

                List<Vector3Int> hull = ConvexHull3.Build(points, 1e-9 * scale);
                int apexBase = apex[0];
                int[] apexFaces = new int[count];
                bool[] used = new bool[apexBase];
                List<Vector3Int> patch = new();
                foreach (Vector3Int face in hull)
                {
                    int apexCount = (face.x >= apexBase ? 1 : 0) + (face.y >= apexBase ? 1 : 0) +
                        (face.z >= apexBase ? 1 : 0);
                    if (apexCount > 1)
                        throw JunctionFailure(parent, "a hull face joins two apexes");
                    if (apexCount == 1)
                    {
                        int a = face.x >= apexBase ? face.x : face.y >= apexBase ? face.y : face.z;
                        int ring = a - apexBase;
                        apexFaces[ring]++;
                        int other0 = a == face.x ? face.y : face.x;
                        int other1 = a == face.z ? face.y : face.z;
                        if (!InRing(other0, ring) || !InRing(other1, ring))
                            throw JunctionFailure(parent, "an apex sees a vertex of another ring");
                        continue;
                    }
                    used[face.x] = used[face.y] = used[face.z] = true;
                    patch.Add(face);
                }
                for (int i = 0; i < count; i++)
                {
                    if (apexFaces[i] != ringSize[i])
                        throw JunctionFailure(parent, $"ring {i} is not a hull face ({apexFaces[i]} apex faces, {ringSize[i]} expected)");
                }
                for (int p = 0; p < apexBase; p++)
                {
                    if (!used[p])
                        throw JunctionFailure(parent, "a ring vertex is not on the junction hull");
                }
                RingFrame[] frames = new RingFrame[count];
                int[] branches = new int[count];
                float[] chords = new float[count];
                float[] cuts = new float[count];
                for (int i = 0; i < count; i++)
                {
                    branches[i] = IncidentBranch(parent, children, i);
                    cuts[i] = i == 0 ? Length(parent) - _endCut[parent] : _startCut[branches[i]];
                    frames[i] = Frame(branches[i], cuts[i]);
                    chords[i] = Chord(frames[i].Radius, ringSize[i]);
                }

                List<Vector3> local = new(apexBase);
                for (int p = 0; p < apexBase; p++)
                    local.Add(_mesh.Positions[globals[p]]);

                // The junction surface is the smooth union of the incident capsules: the minimum
                // of their pairwise smooth unions. Each pair's blend radius stays below both
                // rings' clearance from the other capsule, so the surface is exactly each tube
                // at its ring and leaves it tangentially.
                Capsule[] capsules = new Capsule[count];
                for (int i = 0; i < count; i++)
                {
                    // Each capsule runs from the junction node to a little past its ring.
                    float reach = 2f * frames[i].Radius + 2f * chords[i];
                    capsules[i] = i == 0
                        ? BranchCapsule(branches[i], cuts[i] - reach, Length(branches[i]))
                        : BranchCapsule(branches[i], 0f, cuts[i] + reach);
                }
                float[,] blend = new float[count, count];
                for (int i = 0; i < count; i++)
                {
                    for (int j = 0; j < count; j++)
                        blend[i, j] = Mathf.Min(frames[i].Radius, frames[j].Radius);
                }
                for (int i = 0; i < count; i++)
                {
                    for (int k = 0; k < ringSize[i]; k++)
                    {
                        Vector3 point = local[ringStart[i] + k];
                        for (int j = 0; j < count; j++)
                        {
                            if (j == i) continue;
                            float gap = 0.9f * capsules[j].Distance(point, out _);
                            blend[i, j] = Mathf.Min(blend[i, j], gap);
                            blend[j, i] = Mathf.Min(blend[j, i], gap);
                        }
                    }
                }
                float[] values = new float[count];
                Vector3[] gradients = new Vector3[count];

                JunctionRemesher remesher = new(local, patch, apexBase, Sizing, UnionField);
                return new PendingPatch(remesher, () =>
                {
                    IReadOnlyList<Vector3> refined = remesher.Positions;
                    int[] map = new int[refined.Count];
                    for (int p = 0; p < apexBase; p++)
                        map[p] = globals[p];
                    for (int p = apexBase; p < refined.Count; p++)
                    {
                        UnionField(refined[p], out Vector3 normal);
                        map[p] = AddJunctionVertex(parent, refined[p], normal.normalized, frames, branches, cuts);
                    }
                    foreach (Vector3Int face in remesher.Triangles)
                        _mesh.AddTriangle(map[face.x], map[face.y], map[face.z], (uint)parent, BranchTriangleKind.Junction);
                });

                float UnionField(Vector3 point, out Vector3 gradient)
                {
                    for (int i = 0; i < count; i++)
                        values[i] = capsules[i].Distance(point, out gradients[i]);
                    float best = float.MaxValue;
                    gradient = Vector3.up;
                    for (int i = 0; i < count; i++)
                    {
                        for (int j = i + 1; j < count; j++)
                        {
                            // Polynomial smooth minimum; its gradient blends with weight h.
                            float k = Mathf.Max(blend[i, j], 1e-5f);
                            float h = Mathf.Clamp01(0.5f + 0.5f * (values[j] - values[i]) / k);
                            float value = Mathf.Lerp(values[j], values[i], h) - k * h * (1f - h);
                            if (value < best)
                            {
                                best = value;
                                gradient = h * gradients[i] + (1f - h) * gradients[j];
                            }
                        }
                    }
                    return best;
                }

                float Sizing(Vector3 point)
                {
                    float weighted = 0f;
                    float total = 0f;
                    for (int i = 0; i < count; i++)
                    {
                        float w = RingWeight(point, frames[i], Outward(i, frames[i]));
                        weighted += w * chords[i];
                        total += w;
                    }
                    return weighted / total;
                }

                bool InRing(int point, int ring) =>
                    point >= ringStart[ring] && point < ringStart[ring] + ringSize[ring];
            }

            // Inverse squared distance from a point to a ring's circle.
            private static float RingWeight(Vector3 point, RingFrame frame, Vector3 axis)
            {
                Vector3 q = point - frame.Centre;
                float along = Vector3.Dot(q, axis);
                float radial = (q - along * axis).magnitude - frame.Radius;
                float epsilon = 0.05f * frame.Radius;
                return 1f / (along * along + radial * radial + epsilon * epsilon);
            }

            // A junction vertex blends the bindings and attributes of the junction's rings,
            // weighted by inverse squared distance, so it follows the nearest ring's branch.
            private int AddJunctionVertex(
                int parent, Vector3 position, Vector3 normal,
                RingFrame[] frames, int[] branches, float[] cuts)
            {
                int count = frames.Length;
                float[] weights = new float[count];
                float total = 0f;
                int dominant = 0;
                for (int i = 0; i < count; i++)
                {
                    weights[i] = RingWeight(position, frames[i], Outward(i, frames[i]));
                    total += weights[i];
                    if (weights[i] > weights[dominant]) dominant = i;
                }
                Dictionary<uint, float> influences = new();
                VertexValues blended = default;
                Vector3 tangent = Vector3.zero;
                for (int i = 0; i < count; i++)
                {
                    float w = weights[i] / total;
                    weights[i] = w;
                    RingFrame frame = frames[i];
                    Accumulate(frame.Indices.A, frame.Weights.x * w);
                    Accumulate(frame.Indices.B, frame.Weights.y * w);
                    VertexValues values = Values(branches[i], frame);
                    blended.RootDistance += w * values.RootDistance;
                    blended.TipDistance += w * values.TipDistance;
                    blended.LocalDistance += w * values.LocalDistance;
                    blended.LocalPosition += w * values.LocalPosition;
                    blended.Radius += w * values.Radius;
                    blended.TipWeight += w * values.TipWeight;
                    blended.Flexibility += w * values.Flexibility;
                    blended.Stiffness += w * values.Stiffness;
                    tangent += w * frame.Tangent;
                }
                VertexValues main = Values(branches[dominant], frames[dominant]);

                List<KeyValuePair<uint, float>> sorted = new(influences);
                sorted.Sort((p, q) => q.Value.CompareTo(p.Value));
                int used = Mathf.Min(4, sorted.Count);
                float kept = 0f;
                for (int k = 0; k < used; k++) kept += sorted[k].Value;
                uint first = sorted[0].Key;
                SkinInfluences indices = new(
                    first,
                    used > 1 ? sorted[1].Key : first,
                    used > 2 ? sorted[2].Key : first,
                    used > 3 ? sorted[3].Key : first);
                Vector4 skinWeights = new(
                    sorted[0].Value / kept,
                    used > 1 ? sorted[1].Value / kept : 0f,
                    used > 2 ? sorted[2].Value / kept : 0f,
                    used > 3 ? sorted[3].Value / kept : 0f);

                tangent = tangent.sqrMagnitude > 1e-12f ? tangent.normalized : frames[0].Tangent;
                return _mesh.AddVertex(
                    position, normal, new Vector4(tangent.x, tangent.y, tangent.z, 1f),
                    new Vector2(0f, cuts[dominant]), (uint)branches[dominant],
                    blended.RootDistance, blended.TipDistance, blended.LocalDistance,
                    blended.LocalPosition, main.Depth, blended.Radius, blended.TipWeight,
                    blended.Flexibility, blended.Stiffness, indices, skinWeights, parent);

                void Accumulate(uint sample, float weight)
                {
                    if (weight <= 0f) return;
                    influences[sample] = influences.TryGetValue(sample, out float existing)
                        ? existing + weight
                        : weight;
                }
            }

            private struct VertexValues
            {
                public float RootDistance, TipDistance, LocalDistance, LocalPosition;
                public float Radius, TipWeight, Flexibility, Stiffness;
                public uint Depth;
            }

            private VertexValues Values(int b, RingFrame frame)
            {
                BranchSample a = _plan.Samples[frame.Indices.A];
                BranchSample c = _plan.Samples[frame.Indices.B];
                float w = frame.Blend;
                return new VertexValues
                {
                    RootDistance = Mathf.Lerp(a.DistanceFromRoot, c.DistanceFromRoot, w),
                    TipDistance = Mathf.Lerp(a.DistanceToTip, c.DistanceToTip, w),
                    LocalDistance = Mathf.Lerp(a.LocalDistance, c.LocalDistance, w),
                    LocalPosition = Mathf.Lerp(a.LocalPosition, c.LocalPosition, w),
                    Radius = Mathf.Lerp(a.Radius, c.Radius, w),
                    TipWeight = Mathf.Lerp(a.TipWeight, c.TipWeight, w),
                    Flexibility = Mathf.Lerp(a.Flexibility, c.Flexibility, w),
                    Stiffness = Mathf.Lerp(a.Stiffness, c.Stiffness, w),
                    Depth = a.GenerationDepth
                };
            }

            private static GeometryGenerationException JunctionFailure(int parent, string reason) =>
                new($"The junction at the end of branch {parent} could not be meshed: {reason}.");

            // ---- Sampling ----------------------------------------------------------

            private float Length(int b)
            {
                BranchRecord branch = _plan.Branches[b];
                return _plan.Samples[branch.SampleOffset + branch.SampleCount - 1].LocalDistance;
            }

            private static float Chord(float radius, int n) => 2f * radius * Mathf.Sin(Mathf.PI / n);

            private float RadiusAt(int b, float s)
            {
                BranchRecord branch = _plan.Branches[b];
                int offset = (int)branch.SampleOffset;
                int last = (int)branch.SampleCount - 1;
                int segment = 0;
                while (segment < last - 1 && _plan.Samples[offset + segment + 1].LocalDistance < s)
                    segment++;
                BranchSample a = _plan.Samples[offset + segment];
                BranchSample c = _plan.Samples[offset + segment + 1];
                float blend = c.LocalDistance > a.LocalDistance
                    ? Mathf.Clamp01((s - a.LocalDistance) / (c.LocalDistance - a.LocalDistance))
                    : 0f;
                return Mathf.Lerp(a.Radius, c.Radius, blend);
            }

            private float SampleRadius(int b, int local) =>
                _plan.Samples[_plan.Branches[b].SampleOffset + (uint)local].Radius;

            // Ring frame at arc length s along branch b: the blended rest frame the skin
            // binding uses, so identity skinning reproduces the ring exactly.
            private RingFrame Frame(int b, float s)
            {
                BranchRecord branch = _plan.Branches[b];
                int offset = (int)branch.SampleOffset;
                int last = (int)branch.SampleCount - 1;
                s = Mathf.Clamp(s, 0f, Length(b));
                int segment = 0;
                while (segment < last - 1 && _plan.Samples[offset + segment + 1].LocalDistance < s)
                    segment++;
                float d0 = _plan.Samples[offset + segment].LocalDistance;
                float d1 = _plan.Samples[offset + segment + 1].LocalDistance;
                float blend = d1 > d0 ? Mathf.Clamp01((s - d0) / (d1 - d0)) : 0f;
                uint g0 = (uint)(offset + segment);
                uint g1 = g0 + 1;
                SkinInfluences indices = new(g0, g1, g0, g0);
                Vector4 weights = new(1f - blend, blend, 0f, 0f);
                SkinBindingData.BlendRestFrame(_paths, indices, weights,
                    out Vector3 centre, out Vector3 tangent, out Vector3 normal, out Vector3 binormal);
                float radius = Mathf.Lerp(_plan.Samples[g0].Radius, _plan.Samples[g1].Radius, blend);
                return new RingFrame(indices, weights, segment, blend, centre, tangent, normal, binormal, radius);
            }

            private int AddVertex(int b, RingFrame frame, Vector3 position, Vector3 normal, float s, float u)
            {
                BranchSample a = _plan.Samples[frame.Indices.A];
                BranchSample c = _plan.Samples[frame.Indices.B];
                float w = frame.Blend;
                return _mesh.AddVertex(
                    position,
                    normal,
                    new Vector4(frame.Tangent.x, frame.Tangent.y, frame.Tangent.z, 1f),
                    new Vector2(u, s),
                    (uint)b,
                    Mathf.Lerp(a.DistanceFromRoot, c.DistanceFromRoot, w),
                    Mathf.Lerp(a.DistanceToTip, c.DistanceToTip, w),
                    Mathf.Lerp(a.LocalDistance, c.LocalDistance, w),
                    Mathf.Lerp(a.LocalPosition, c.LocalPosition, w),
                    a.GenerationDepth,
                    Mathf.Lerp(a.Radius, c.Radius, w),
                    Mathf.Lerp(a.TipWeight, c.TipWeight, w),
                    Mathf.Lerp(a.Flexibility, c.Flexibility, w),
                    Mathf.Lerp(a.Stiffness, c.Stiffness, w),
                    frame.Indices,
                    frame.Weights);
            }
        }

        private sealed class MeshLists
        {
            public readonly List<Vector3> Positions = new();
            private readonly List<Vector3> _normals = new();
            private readonly List<Vector4> _tangents = new();
            private readonly List<Vector2> _coordinates = new();
            private readonly List<uint> _branchIds = new();
            private readonly List<float> _rootDistances = new();
            private readonly List<float> _tipDistances = new();
            private readonly List<float> _localDistances = new();
            private readonly List<float> _localPositions = new();
            private readonly List<uint> _depths = new();
            private readonly List<float> _radii = new();
            private readonly List<float> _tipWeights = new();
            private readonly List<float> _flexibilities = new();
            private readonly List<float> _stiffnesses = new();
            private readonly List<SkinInfluences> _skinIndices = new();
            private readonly List<Vector4> _skinWeights = new();
            private readonly List<int> _junctions = new();
            private readonly List<Vector3Int> _triangles = new();
            private readonly List<uint> _regions = new();
            private readonly List<BranchTriangleKind> _kinds = new();

            public int Count => Positions.Count;
            public IReadOnlyList<Vector3Int> Triangles => _triangles;

            public int AddVertex(
                Vector3 position, Vector3 normal, Vector4 tangent, Vector2 coordinate,
                uint branchId, float rootDistance, float tipDistance, float localDistance,
                float localPosition, uint depth, float radius, float tipWeight,
                float flexibility, float stiffness, SkinInfluences skinIndices, Vector4 skinWeights,
                int junction = -1)
            {
                int index = Positions.Count;
                Positions.Add(position);
                _normals.Add(normal);
                _tangents.Add(tangent);
                _coordinates.Add(coordinate);
                _branchIds.Add(branchId);
                _rootDistances.Add(rootDistance);
                _tipDistances.Add(tipDistance);
                _localDistances.Add(localDistance);
                _localPositions.Add(localPosition);
                _depths.Add(depth);
                _radii.Add(radius);
                _tipWeights.Add(tipWeight);
                _flexibilities.Add(flexibility);
                _stiffnesses.Add(stiffness);
                _skinIndices.Add(skinIndices);
                _skinWeights.Add(skinWeights);
                _junctions.Add(junction);
                return index;
            }

            public void AddTriangle(int a, int b, int c, uint region, BranchTriangleKind kind = BranchTriangleKind.Tube)
            {
                _triangles.Add(new Vector3Int(a, b, c));
                _regions.Add(region);
                _kinds.Add(kind);
            }

            public BranchMeshData ToData(int regionCount)
            {
                if (_triangles.Count * 3 % 2 != 0)
                    throw new GeometryGenerationException("The branch mesh is not closed.");
                return new BranchMeshData(
                    Positions.ToArray(), _normals.ToArray(), _tangents.ToArray(), _coordinates.ToArray(),
                    _triangles.ToArray(), _regions.ToArray(), _branchIds.ToArray(),
                    _rootDistances.ToArray(), _tipDistances.ToArray(), _localDistances.ToArray(),
                    _localPositions.ToArray(), _depths.ToArray(), _radii.ToArray(),
                    _tipWeights.ToArray(), _flexibilities.ToArray(), _stiffnesses.ToArray(),
                    _skinIndices.ToArray(), _skinWeights.ToArray(), _junctions.ToArray(), _kinds.ToArray(),
                    _triangles.Count * 3 / 2);
            }
        }
    }

    /// <summary>CPU branch mesh: streams, branch attributes and the two-sample skin binding.</summary>
    internal sealed class BranchMeshData
    {
        public BranchMeshData(
            Vector3[] positions, Vector3[] normals, Vector4[] tangents, Vector2[] coordinates,
            Vector3Int[] triangles, uint[] regions, uint[] branchIds,
            float[] rootDistances, float[] tipDistances, float[] localDistances,
            float[] localPositions, uint[] depths, float[] radii, float[] tipWeights,
            float[] flexibilities, float[] stiffnesses,
            SkinInfluences[] skinIndices, Vector4[] skinWeights, int[] junctions, BranchTriangleKind[] triangleKinds,
            int edgeCount)
        {
            Junctions = junctions;
            TriangleKinds = triangleKinds;
            Positions = positions;
            Normals = normals;
            Tangents = tangents;
            Coordinates = coordinates;
            Triangles = triangles;
            Regions = regions;
            BranchIds = branchIds;
            RootDistances = rootDistances;
            TipDistances = tipDistances;
            LocalDistances = localDistances;
            LocalPositions = localPositions;
            Depths = depths;
            Radii = radii;
            TipWeights = tipWeights;
            Flexibilities = flexibilities;
            Stiffnesses = stiffnesses;
            SkinIndices = skinIndices;
            SkinWeights = skinWeights;
            EdgeCount = edgeCount;
        }

        public Vector3[] Positions { get; }
        public Vector3[] Normals { get; }
        public Vector4[] Tangents { get; }
        public Vector2[] Coordinates { get; }
        public Vector3Int[] Triangles { get; }
        public uint[] Regions { get; }
        public uint[] BranchIds { get; }
        public float[] RootDistances { get; }
        public float[] TipDistances { get; }
        public float[] LocalDistances { get; }
        public float[] LocalPositions { get; }
        public uint[] Depths { get; }
        public float[] Radii { get; }
        public float[] TipWeights { get; }
        public float[] Flexibilities { get; }
        public float[] Stiffnesses { get; }
        public SkinInfluences[] SkinIndices { get; }
        public Vector4[] SkinWeights { get; }
        /// <summary>Per vertex: the parent branch of the junction a junction vertex belongs to, or -1.</summary>
        public int[] Junctions { get; }
        /// <summary>Per triangle: the step of the mesher that made it.</summary>
        public BranchTriangleKind[] TriangleKinds { get; }
        public int EdgeCount { get; }
        /// <summary>Patches whose remeshing stopped at its vertex budget.</summary>
        public int PatchesAtVertexBudget { get; set; }
        /// <summary>The largest distance of a patch vertex from its surface, in target edge lengths.</summary>
        public float WorstPatchSurfaceOffset { get; set; }
    }
}
