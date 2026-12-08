using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    [Flags]
    public enum PathFlags : uint
    {
        None = 0,
        Closed = 1 << 0,
        // Open paths only: live segments keep their rest length.
        Inextensible = 1 << 1
    }

    /// <summary>
    /// GPU layout of one path in a path set (32 bytes, matches PathHeader in PathSet.hlsl).
    /// </summary>
    public readonly struct PathRecord
    {
        public const uint NoParent = uint.MaxValue;

        public readonly uint SampleOffset;
        public readonly uint SampleCount;
        public readonly uint Parent;
        public readonly uint ParentSample;
        public readonly uint Depth;
        public readonly uint Flags;
        public readonly float RestLength;
        public readonly float Reserved;

        public PathRecord(
            uint sampleOffset,
            uint sampleCount,
            uint parent,
            uint parentSample,
            uint depth,
            PathFlags flags,
            float restLength)
        {
            SampleOffset = sampleOffset;
            SampleCount = sampleCount;
            Parent = parent;
            ParentSample = parentSample;
            Depth = depth;
            Flags = (uint)flags;
            RestLength = restLength;
            Reserved = 0f;
        }

        public bool HasParent => Parent != NoParent;
        public bool Closed => (Flags & (uint)PathFlags.Closed) != 0;
        public bool Inextensible => (Flags & (uint)PathFlags.Inextensible) != 0;

        public PathRecord WithFlags(PathFlags flags) => new(
            SampleOffset, SampleCount, Parent, ParentSample, Depth, flags, RestLength);
    }

    public readonly struct PathRange
    {
        public PathRange(int start, int count)
        {
            Start = start;
            Count = count;
        }

        public int Start { get; }
        public int Count { get; }
    }

    /// <summary>
    /// Immutable CPU description of one or more ordered paths. A single tube is a set
    /// with one root path; a branch graph is a set whose paths attach to a parent sample.
    /// Paths are ordered parent first and by non-decreasing depth.
    /// </summary>
    public sealed class PathSetData
    {
        public PathSetData(
            PathRecord[] paths,
            Vector3[] positions,
            Vector3[] tangents,
            Vector3[] normals,
            Vector3[] binormals,
            float[] distances,
            float[] responses = null)
        {
            Paths = paths ?? throw new ArgumentNullException(nameof(paths));
            Positions = positions ?? throw new ArgumentNullException(nameof(positions));
            Tangents = tangents ?? throw new ArgumentNullException(nameof(tangents));
            Normals = normals ?? throw new ArgumentNullException(nameof(normals));
            Binormals = binormals ?? throw new ArgumentNullException(nameof(binormals));
            Distances = distances ?? throw new ArgumentNullException(nameof(distances));
            int sampleCount = positions.Length;
            if (paths.Length == 0)
                throw new ArgumentException("A path set requires at least one path.", nameof(paths));
            if (tangents.Length != sampleCount || normals.Length != sampleCount ||
                binormals.Length != sampleCount || distances.Length != sampleCount)
            {
                throw new ArgumentException("All path sample arrays must have the same length.");
            }
            if (responses == null)
            {
                responses = new float[sampleCount];
                for (int i = 0; i < sampleCount; i++)
                    responses[i] = 1f;
            }
            else if (responses.Length != sampleCount)
            {
                throw new ArgumentException("Responses must match the sample count.", nameof(responses));
            }
            Responses = responses;
            PathIds = new uint[sampleCount];
            DepthRanges = Validate(paths, sampleCount, positions, PathIds);
        }

        public PathRecord[] Paths { get; }
        public Vector3[] Positions { get; }
        public Vector3[] Tangents { get; }
        public Vector3[] Normals { get; }
        public Vector3[] Binormals { get; }
        /// <summary>Arc length from the start of each sample's own path.</summary>
        public float[] Distances { get; }
        /// <summary>Per-sample deformation response in [0, 1]; scales every path contribution.</summary>
        public float[] Responses { get; }
        public uint[] PathIds { get; }
        /// <summary>Contiguous path ranges, one per depth, root depth first.</summary>
        public PathRange[] DepthRanges { get; }
        public int PathCount => Paths.Length;
        public int SampleCount => Positions.Length;
        public int MaximumDepth => DepthRanges.Length - 1;

        public static PathSetData FromSinglePath(PathGeometryData data, PathFlags extraFlags = PathFlags.None)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            int count = data.Positions.Length;
            float restLength = data.Closed
                ? data.Distances[count - 1] +
                  Vector3.Distance(data.Positions[0], data.Positions[count - 1])
                : data.Distances[count - 1];
            PathFlags flags = extraFlags | (data.Closed ? PathFlags.Closed : PathFlags.None);
            PathRecord record = new(
                0, (uint)count, PathRecord.NoParent, PathRecord.NoParent, 0, flags, restLength);
            return new PathSetData(
                new[] { record },
                data.Positions,
                data.Tangents,
                data.Normals,
                data.Binormals,
                data.Distances);
        }

        public static PathSetData FromBranchPlan(BranchGraphPlan plan, PathFlags extraFlags = PathFlags.None)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            int sampleCount = plan.SampleCount;
            Vector3[] positions = new Vector3[sampleCount];
            Vector3[] tangents = new Vector3[sampleCount];
            Vector3[] normals = new Vector3[sampleCount];
            Vector3[] binormals = new Vector3[sampleCount];
            float[] distances = new float[sampleCount];
            float[] responses = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                BranchSample sample = plan.Samples[i];
                positions[i] = sample.Position;
                tangents[i] = sample.Tangent;
                normals[i] = sample.Normal;
                binormals[i] = sample.Binormal;
                distances[i] = sample.LocalDistance;
                responses[i] = sample.Flexibility;
            }
            PathRecord[] records = new PathRecord[plan.BranchCount];
            for (int i = 0; i < plan.BranchCount; i++)
            {
                BranchRecord branch = plan.Branches[i];
                records[i] = new PathRecord(
                    branch.SampleOffset,
                    branch.SampleCount,
                    branch.ParentId,
                    branch.ParentSample,
                    branch.GenerationDepth,
                    extraFlags & ~PathFlags.Closed,
                    branch.RestLength);
            }
            return new PathSetData(records, positions, tangents, normals, binormals, distances, responses);
        }

        public PathSetData WithFlags(PathFlags set, PathFlags clear = PathFlags.None)
        {
            PathRecord[] paths = new PathRecord[Paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                PathFlags flags = ((PathFlags)Paths[i].Flags | set) & ~clear;
                paths[i] = Paths[i].WithFlags(flags);
            }
            return new PathSetData(paths, Positions, Tangents, Normals, Binormals, Distances, Responses);
        }

        private static PathRange[] Validate(
            PathRecord[] paths,
            int sampleCount,
            Vector3[] positions,
            uint[] pathIds)
        {
            uint expectedOffset = 0;
            int maximumDepth = 0;
            for (int i = 0; i < paths.Length; i++)
            {
                PathRecord path = paths[i];
                if (path.SampleOffset != expectedOffset)
                    throw new ArgumentException($"Path {i} is not packed contiguously.");
                if (path.SampleCount < 2)
                    throw new ArgumentException($"Path {i} requires at least two samples.");
                if (path.Closed && path.Inextensible)
                    throw new ArgumentException($"Closed path {i} cannot be inextensible.");
                if (path.HasParent)
                {
                    if (path.Parent >= i)
                        throw new ArgumentException($"Path {i} must follow its parent {path.Parent}.");
                    PathRecord parent = paths[path.Parent];
                    if (path.Depth != parent.Depth + 1)
                        throw new ArgumentException($"Path {i} depth must be its parent's depth plus one.");
                    if (path.ParentSample < parent.SampleOffset ||
                        path.ParentSample >= parent.SampleOffset + parent.SampleCount)
                    {
                        throw new ArgumentException($"Path {i} attaches outside its parent.");
                    }
                    if (path.Closed)
                        throw new ArgumentException($"Attached path {i} cannot be closed.");
                }
                else if (path.Depth != 0)
                {
                    throw new ArgumentException($"Root path {i} must have depth zero.");
                }
                if (i > 0 && path.Depth < paths[i - 1].Depth)
                    throw new ArgumentException("Paths must be ordered by non-decreasing depth.");
                for (uint s = 0; s < path.SampleCount; s++)
                {
                    uint sample = path.SampleOffset + s;
                    if (sample >= sampleCount)
                        throw new ArgumentException($"Path {i} exceeds the sample arrays.");
                    pathIds[sample] = (uint)i;
                    Vector3 p = positions[sample];
                    if (!float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.z))
                        throw new ArgumentException($"Path sample {sample} is not finite.");
                }
                expectedOffset += path.SampleCount;
                maximumDepth = Math.Max(maximumDepth, (int)path.Depth);
            }
            if (expectedOffset != sampleCount)
                throw new ArgumentException("Paths do not cover every sample.");

            PathRange[] ranges = new PathRange[maximumDepth + 1];
            int cursor = 0;
            for (int depth = 0; depth <= maximumDepth; depth++)
            {
                int start = cursor;
                while (cursor < paths.Length && paths[cursor].Depth == depth)
                    cursor++;
                ranges[depth] = new PathRange(start, cursor - start);
            }
            return ranges;
        }
    }

    /// <summary>Four sample indices of one skinned vertex (16 bytes, uint4 on the GPU).</summary>
    public readonly struct SkinInfluences
    {
        public readonly uint A;
        public readonly uint B;
        public readonly uint C;
        public readonly uint D;

        public SkinInfluences(uint a, uint b, uint c, uint d)
        {
            A = a;
            B = b;
            C = c;
            D = d;
        }

        public uint this[int slot] => slot switch
        {
            0 => A,
            1 => B,
            2 => C,
            3 => D,
            _ => throw new ArgumentOutOfRangeException(nameof(slot))
        };
    }

    /// <summary>
    /// Binds each vertex to up to four path samples. The vertex is reconstructed from the
    /// weighted centre and the weighted, re-orthonormalised frame of its samples, plus one
    /// immutable offset in that frame (tangent, normal, binormal). A tube vertex uses two
    /// samples and an offset with no tangent component, which keeps its ring radius exact.
    /// </summary>
    public sealed class SkinBindingData
    {
        public SkinBindingData(
            SkinInfluences[] indices,
            Vector4[] weights,
            Vector3[] offsets,
            Vector3[] normals)
        {
            Indices = indices ?? throw new ArgumentNullException(nameof(indices));
            Weights = weights ?? throw new ArgumentNullException(nameof(weights));
            Offsets = offsets ?? throw new ArgumentNullException(nameof(offsets));
            Normals = normals ?? throw new ArgumentNullException(nameof(normals));
            if (weights.Length != indices.Length || offsets.Length != indices.Length ||
                normals.Length != indices.Length)
            {
                throw new ArgumentException("All skin binding arrays must match the vertex count.");
            }
        }

        public SkinInfluences[] Indices { get; }
        public Vector4[] Weights { get; }
        /// <summary>Rest offset from the blended centre, in the blended rest frame.</summary>
        public Vector3[] Offsets { get; }
        /// <summary>Rest normal in the blended rest frame.</summary>
        public Vector3[] Normals { get; }
        public int VertexCount => Indices.Length;

        public void ValidateAgainst(PathSetData paths)
        {
            for (int v = 0; v < Indices.Length; v++)
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    if (Indices[v][slot] >= paths.SampleCount)
                        throw new ArgumentException($"Vertex {v} binds a sample outside the path set.");
                }
                Vector4 w = Weights[v];
                float sum = w.x + w.y + w.z + w.w;
                if (Mathf.Abs(sum - 1f) > 1e-3f || w.x < 0f || w.y < 0f || w.z < 0f || w.w < 0f)
                    throw new ArgumentException($"Vertex {v} skin weights must be non-negative and sum to one.");
            }
        }

        /// <summary>Phase 5 tube binding: sample span, blend and cross-section offset.</summary>
        public static SkinBindingData FromTube(PathGeometryData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            int vertexCount = data.VertexPathIndices.Length;
            int sampleCount = data.Positions.Length;
            SkinInfluences[] indices = new SkinInfluences[vertexCount];
            Vector4[] weights = new Vector4[vertexCount];
            Vector3[] offsets = new Vector3[vertexCount];
            Vector3[] normals = new Vector3[vertexCount];
            for (int v = 0; v < vertexCount; v++)
            {
                uint first = data.VertexPathIndices[v];
                uint next = first + 1;
                if (next >= sampleCount)
                    next = data.Closed ? 0u : (uint)(sampleCount - 1);
                float blend = Mathf.Clamp01(data.VertexPathBlends[v]);
                indices[v] = new SkinInfluences(first, next, first, first);
                weights[v] = new Vector4(1f - blend, blend, 0f, 0f);
                Vector2 section = data.CrossSectionPositions[v];
                offsets[v] = new Vector3(0f, section.x, section.y);
                normals[v] = section.sqrMagnitude > 1e-12f
                    ? new Vector3(0f, section.x, section.y).normalized
                    : new Vector3(0f, 1f, 0f);
            }
            return new SkinBindingData(indices, weights, offsets, normals);
        }

        /// <summary>
        /// Builds offsets and normals from rest vertices, so identity skinning reproduces
        /// the rest pose exactly.
        /// </summary>
        public static SkinBindingData FromRestPose(
            PathSetData paths,
            Vector3[] restPositions,
            Vector3[] restNormals,
            SkinInfluences[] indices,
            Vector4[] weights)
        {
            if (paths == null) throw new ArgumentNullException(nameof(paths));
            if (restPositions == null) throw new ArgumentNullException(nameof(restPositions));
            if (restNormals == null) throw new ArgumentNullException(nameof(restNormals));
            int vertexCount = restPositions.Length;
            Vector3[] offsets = new Vector3[vertexCount];
            Vector3[] normals = new Vector3[vertexCount];
            for (int v = 0; v < vertexCount; v++)
            {
                BlendRestFrame(paths, indices[v], weights[v],
                    out Vector3 centre, out Vector3 t, out Vector3 n, out Vector3 b);
                Vector3 offset = restPositions[v] - centre;
                offsets[v] = new Vector3(
                    Vector3.Dot(offset, t), Vector3.Dot(offset, n), Vector3.Dot(offset, b));
                Vector3 normal = restNormals[v];
                normals[v] = new Vector3(
                    Vector3.Dot(normal, t), Vector3.Dot(normal, n), Vector3.Dot(normal, b));
            }
            SkinBindingData result = new(indices, weights, offsets, normals);
            result.ValidateAgainst(paths);
            return result;
        }

        /// <summary>CPU mirror of the blended frame computed by SkinGeometry in PathPipeline.compute.</summary>
        public static void BlendRestFrame(
            PathSetData paths,
            SkinInfluences indices,
            Vector4 weights,
            out Vector3 centre,
            out Vector3 tangent,
            out Vector3 normal,
            out Vector3 binormal)
        {
            centre = Vector3.zero;
            Vector3 t = Vector3.zero;
            Vector3 n = Vector3.zero;
            for (int slot = 0; slot < 4; slot++)
            {
                float w = weights[slot];
                uint sample = indices[slot];
                centre += paths.Positions[sample] * w;
                t += paths.Tangents[sample] * w;
                n += paths.Normals[sample] * w;
            }
            tangent = t.sqrMagnitude > 1e-12f ? t.normalized : Vector3.forward;
            normal = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
            normal = (normal - tangent * Vector3.Dot(normal, tangent));
            normal = normal.sqrMagnitude > 1e-12f
                ? normal.normalized
                : Vector3.Cross(tangent, Mathf.Abs(tangent.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            binormal = Vector3.Cross(tangent, normal).normalized;
        }
    }

    /// <summary>A path set plus the skin that binds a mesh to it.</summary>
    public sealed class PathSkinningData
    {
        public PathSkinningData(PathSetData paths, SkinBindingData skin)
        {
            Paths = paths ?? throw new ArgumentNullException(nameof(paths));
            Skin = skin ?? throw new ArgumentNullException(nameof(skin));
        }

        public PathSetData Paths { get; }
        public SkinBindingData Skin { get; }

        public static PathSkinningData FromTube(PathGeometryData data) =>
            new(PathSetData.FromSinglePath(data), SkinBindingData.FromTube(data));
    }
}
