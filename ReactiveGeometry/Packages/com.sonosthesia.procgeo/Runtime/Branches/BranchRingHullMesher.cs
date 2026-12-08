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
        /// <summary>Largest ring spacing along a branch, as a multiple of the ring edge length.</summary>
        public float maximumRingSpacing;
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
            maximumRingSpacing = 1.5f,
            supportMargin = 0.03f,
            maximumStartCutBack = 0.75f,
            minimumTube = 0.1f
        };
    }

    /// <summary>
    /// Builds a closed, manifold branch mesh from a branch plan (Rework.md section 8):
    /// <list type="number">
    /// <item>each branch is swept as rings with a vertex count set by its radius;</item>
    /// <item>at a junction the parent's last ring and each child's first ring are cut back
    /// until every ring plane is a supporting plane of the other rings, with a margin;</item>
    /// <item>the junction patch is the convex hull of those rings plus one apex just outside
    /// each ring, with the apex faces removed, so the hole left is exactly each ring;</item>
    /// <item>the root and the tips are closed with rings shrinking to a pole.</item>
    /// </list>
    /// Every vertex is a ring vertex of one branch and binds to the two samples either side
    /// of its ring, so no binding crosses branches.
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
                _paths = PathSetData.FromBranchPlan(plan);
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
                for (int b = 0; b < _plan.BranchCount; b++)
                {
                    if (_children[b].Count > 0)
                        BuildJunction(b);
                }
                return _mesh.ToData(_plan.BranchCount);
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
                    distance[i] = 0.75f * NodeRadius(parent, children, i);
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

                float minimumRadius = float.MaxValue;
                for (int i = 0; i < branch.SampleCount; i++)
                    minimumRadius = Mathf.Min(minimumRadius, SampleRadius(b, i));
                float spacing = _settings.maximumRingSpacing * 2f * Mathf.PI * Mathf.Max(minimumRadius, 1e-4f) / n;
                int steps = Mathf.Max(1, Mathf.CeilToInt((end - start) / spacing));

                List<int> rings = new();
                int startPole = -1;
                int endPole = -1;
                if (root)
                    startPole = AddCap(b, rings, atStart: true);
                for (int step = 0; step <= steps; step++)
                {
                    float s = Mathf.Lerp(start, end, step / (float)steps);
                    int first = AddRing(b, Frame(b, s), n, s);
                    rings.Add(first);
                    if (step == 0) _startRing[b] = first;
                    if (step == steps) _endRing[b] = first;
                }
                if (tip)
                    endPole = AddCap(b, rings, atStart: false);

                for (int r = 0; r + 1 < rings.Count; r++)
                    Stitch(rings[r], rings[r + 1], n, b);
                if (startPole >= 0)
                    Fan(startPole, rings[0], n, b, poleFirst: true);
                if (endPole >= 0)
                    Fan(endPole, rings[^1], n, b, poleFirst: false);
            }

            // Adds cap rings (ordered by arc length) and returns the pole vertex.
            private int AddCap(int b, List<int> rings, bool atStart)
            {
                int n = _ringVertices[b];
                float length = Length(b);
                RingFrame end = Frame(b, atStart ? 0f : length);
                Vector3 axis = atStart ? -end.Tangent : end.Tangent;
                int capRings = Mathf.Max(1, n / 4);
                float sEnd = atStart ? 0f : length;
                if (atStart)
                {
                    int pole = AddVertex(b, end, end.Centre + axis * end.Radius, axis, sEnd - end.Radius, 0f);
                    for (int i = capRings; i >= 1; i--)
                        rings.Add(AddCapRing(b, end, axis, n, i, capRings, sEnd, -1f));
                    return pole;
                }
                for (int i = 1; i <= capRings; i++)
                    rings.Add(AddCapRing(b, end, axis, n, i, capRings, sEnd, 1f));
                return AddVertex(b, end, end.Centre + axis * end.Radius, axis, sEnd + end.Radius, 0f);
            }

            private int AddCapRing(int b, RingFrame end, Vector3 axis, int n, int i, int capRings, float sEnd, float sign)
            {
                float phi = i / (float)(capRings + 1) * 0.5f * Mathf.PI;
                float lift = end.Radius * Mathf.Sin(phi);
                float radius = end.Radius * Mathf.Cos(phi);
                int first = _mesh.Count;
                for (int k = 0; k < n; k++)
                {
                    float angle = 2f * Mathf.PI * k / n;
                    Vector3 radial = end.Normal * Mathf.Cos(angle) + end.Binormal * Mathf.Sin(angle);
                    Vector3 position = end.Centre + axis * lift + radial * radius;
                    Vector3 normal = (position - end.Centre).normalized;
                    AddVertex(b, end, position, normal, sEnd + sign * lift, k / (float)n);
                }
                return first;
            }

            private int AddRing(int b, RingFrame frame, int n, float s)
            {
                int first = _mesh.Count;
                Vector3[] positions = RingPositions(frame, n);
                for (int k = 0; k < n; k++)
                {
                    Vector3 radial = (positions[k] - frame.Centre) / Mathf.Max(frame.Radius, 1e-8f);
                    AddVertex(b, frame, positions[k], radial, s, k / (float)n);
                }
                return first;
            }

            private static Vector3[] RingPositions(RingFrame frame, int n)
            {
                Vector3[] positions = new Vector3[n];
                for (int k = 0; k < n; k++)
                {
                    float angle = 2f * Mathf.PI * k / n;
                    positions[k] = frame.Centre +
                        (frame.Normal * Mathf.Cos(angle) + frame.Binormal * Mathf.Sin(angle)) * frame.Radius;
                }
                return positions;
            }

            // Quads between ring a (smaller arc length) and ring b, outward-wound.
            private void Stitch(int a, int b, int n, int branch)
            {
                for (int k = 0; k < n; k++)
                {
                    int k1 = (k + 1) % n;
                    _mesh.AddTriangle(a + k, a + k1, b + k1, (uint)branch);
                    _mesh.AddTriangle(a + k, b + k1, b + k, (uint)branch);
                }
            }

            private void Fan(int pole, int ring, int n, int branch, bool poleFirst)
            {
                for (int k = 0; k < n; k++)
                {
                    int k1 = (k + 1) % n;
                    if (poleFirst)
                        _mesh.AddTriangle(pole, ring + k1, ring + k, (uint)branch);
                    else
                        _mesh.AddTriangle(ring + k, ring + k1, pole, (uint)branch);
                }
            }

            // ---- Junction patch -----------------------------------------------------

            private void BuildJunction(int parent)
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
                foreach (Vector3Int face in patch)
                    _mesh.AddTriangle(globals[face.x], globals[face.y], globals[face.z], (uint)parent);

                bool InRing(int point, int ring) =>
                    point >= ringStart[ring] && point < ringStart[ring] + ringSize[ring];
            }

            private static GeometryGenerationException JunctionFailure(int parent, string reason) =>
                new($"The junction at the end of branch {parent} could not be meshed: {reason}.");

            // ---- Sampling ----------------------------------------------------------

            private float Length(int b)
            {
                BranchRecord branch = _plan.Branches[b];
                return _plan.Samples[branch.SampleOffset + branch.SampleCount - 1].LocalDistance;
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
            private readonly List<Vector3Int> _triangles = new();
            private readonly List<uint> _regions = new();

            public int Count => Positions.Count;

            public int AddVertex(
                Vector3 position, Vector3 normal, Vector4 tangent, Vector2 coordinate,
                uint branchId, float rootDistance, float tipDistance, float localDistance,
                float localPosition, uint depth, float radius, float tipWeight,
                float flexibility, float stiffness, SkinInfluences skinIndices, Vector4 skinWeights)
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
                return index;
            }

            public void AddTriangle(int a, int b, int c, uint region)
            {
                _triangles.Add(new Vector3Int(a, b, c));
                _regions.Add(region);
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
                    _skinIndices.ToArray(), _skinWeights.ToArray(),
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
            SkinInfluences[] skinIndices, Vector4[] skinWeights, int edgeCount)
        {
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
        public int EdgeCount { get; }
    }
}
