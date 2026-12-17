using System;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter
{
    /// <summary>
    /// The paths baked from a model's bone chains or curves and the binding of its
    /// points to them, in the layout <see cref="PathSetData"/> and
    /// <see cref="SkinBindingData"/> expect: paths packed parent first, by
    /// non-decreasing depth. Empty for a model without paths.
    /// </summary>
    [Serializable]
    public sealed class ImportedPathSet
    {
        /// <summary>The chain each path came from, or its first bone's name.</summary>
        public string[] pathNames = Array.Empty<string>();
        public int[] pathSampleOffsets = Array.Empty<int>();
        public int[] pathSampleCounts = Array.Empty<int>();
        /// <summary>Index of the path each path is attached to, or -1 for a root.</summary>
        public int[] pathParents = Array.Empty<int>();
        /// <summary>Index, among all samples, of the parent sample a path is attached at; -1 for a root.</summary>
        public int[] pathParentSamples = Array.Empty<int>();
        public int[] pathDepths = Array.Empty<int>();
        public float[] pathRestLengths = Array.Empty<float>();
        /// <summary>
        /// Which paths close on themselves (curve paths only). Empty in assets imported before
        /// curves, and for bones, which cannot close a path.
        /// </summary>
        public bool[] pathClosed = Array.Empty<bool>();

        public Vector3[] samplePositions = Array.Empty<Vector3>();
        public Vector3[] sampleTangents = Array.Empty<Vector3>();
        public Vector3[] sampleNormals = Array.Empty<Vector3>();
        public Vector3[] sampleBinormals = Array.Empty<Vector3>();
        /// <summary>Distance along its own path, from the path's first sample.</summary>
        public float[] sampleDistances = Array.Empty<float>();
        public float[] sampleResponses = Array.Empty<float>();

        /// <summary>Four sample indices per point.</summary>
        public int[] skinIndices = Array.Empty<int>();
        /// <summary>Four sample weights per point, summing to one.</summary>
        public Vector4[] skinWeights = Array.Empty<Vector4>();

        public bool HasPaths => pathSampleCounts.Length > 0;
        public int PathCount => pathSampleCounts.Length;
        public int SampleCount => samplePositions.Length;

        public bool IsClosed(int path) => path < pathClosed.Length && pathClosed[path];

        /// <summary>
        /// The path set. <paramref name="flags"/> apply to every path, except that a closed
        /// path is always <see cref="PathFlags.Closed"/> and never inextensible, and an open
        /// one is never closed.
        /// </summary>
        public PathSetData CreatePathSet(PathFlags flags = PathFlags.None)
        {
            if (!HasPaths)
                throw new InvalidOperationException("The model has no paths.");
            PathRecord[] records = new PathRecord[PathCount];
            for (int path = 0; path < records.Length; path++)
            {
                bool attached = pathParents[path] >= 0;
                records[path] = new PathRecord(
                    (uint)pathSampleOffsets[path],
                    (uint)pathSampleCounts[path],
                    attached ? (uint)pathParents[path] : PathRecord.NoParent,
                    attached ? (uint)pathParentSamples[path] : PathRecord.NoParent,
                    (uint)pathDepths[path],
                    IsClosed(path)
                        ? (flags & ~PathFlags.Inextensible) | PathFlags.Closed
                        : flags & ~PathFlags.Closed,
                    pathRestLengths[path]);
            }
            return new PathSetData(
                records, samplePositions, sampleTangents, sampleNormals, sampleBinormals,
                sampleDistances, sampleResponses);
        }

        /// <summary>
        /// The binding of the model's points to its paths. Offsets are taken from the
        /// rest positions, so an undeformed path set reproduces the model exactly.
        /// </summary>
        public PathSkinningData CreateSkinning(
            Vector3[] restPositions, Vector3[] restNormals, PathFlags flags = PathFlags.None)
        {
            if (restPositions == null) throw new ArgumentNullException(nameof(restPositions));
            if (skinWeights.Length != restPositions.Length || skinIndices.Length != restPositions.Length * 4)
                throw new InvalidOperationException("The model's skin does not match its points.");
            PathSetData paths = CreatePathSet(flags);
            SkinInfluences[] indices = new SkinInfluences[skinWeights.Length];
            for (int point = 0; point < indices.Length; point++)
            {
                indices[point] = new SkinInfluences(
                    (uint)skinIndices[point * 4], (uint)skinIndices[point * 4 + 1],
                    (uint)skinIndices[point * 4 + 2], (uint)skinIndices[point * 4 + 3]);
            }
            SkinBindingData skin = SkinBindingData.FromRestPose(
                paths, restPositions, restNormals, indices, skinWeights);
            return new PathSkinningData(paths, skin);
        }
    }
}
