using System;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Editor
{
    /// <summary>
    /// Turns the curve paths of a profile 2 file into the framework's paths and binds
    /// the model's points to them (model importer phase 2, track 2).
    ///
    /// The samples are the curve's, as Blender resampled them. The binding looks at no
    /// geometry: a point carries the path it was swept from and a parameter, 0 to 1 by
    /// sample index, so on a path of <c>n</c> samples it sits at <c>t × (n - 1)</c>
    /// between two samples, or at <c>t × n</c> wrapping round a closed path, and is
    /// bound to those two with a linear blend. Every point of a ring then has the same
    /// weights, so rings stay rigid and no weight is lost. As for bones, the rest
    /// offsets are computed later from the rest pose, so the rest shape is exact
    /// whatever the curve's tilt was.
    /// </summary>
    public static class CurvePathBaker
    {
        public readonly struct Result
        {
            public Result(ImportedPathSet paths, int depth, int closedPaths)
            {
                Paths = paths;
                Depth = depth;
                ClosedPaths = closedPaths;
            }

            public ImportedPathSet Paths { get; }
            public int Depth { get; }
            public int ClosedPaths { get; }
        }

        /// <param name="curves">The file's curve paths, samples in glTF space.</param>
        /// <param name="pathIds">For each point, the path it is bound to, in file order.</param>
        /// <param name="parameters">For each point, where along that path, 0 to 1.</param>
        public static Result Bake(ModelCurves curves, float[] pathIds, float[] parameters)
        {
            if (curves == null) throw new ArgumentNullException(nameof(curves));
            if (pathIds == null) throw new ArgumentNullException(nameof(pathIds));
            if (parameters == null) throw new ArgumentNullException(nameof(parameters));
            if (pathIds.Length != parameters.Length)
                throw new ArgumentException("Path ids and parameters must have one value per point.");
            int pathCount = curves.Paths.Count;

            // --- Order: by depth, keeping the file's order within a depth ----------
            int[] depths = new int[pathCount];
            for (int path = 0; path < pathCount; path++)
            {
                int parent = curves.Paths[path].Parent;
                depths[path] = parent < 0 ? 0 : depths[parent] + 1;
            }
            int[] packedOrder = new int[pathCount];
            for (int path = 0; path < pathCount; path++)
                packedOrder[path] = path;
            Array.Sort(packedOrder, (a, b) => depths[a] != depths[b] ? depths[a].CompareTo(depths[b]) : a.CompareTo(b));
            int[] packedOf = new int[pathCount];
            for (int packed = 0; packed < pathCount; packed++)
                packedOf[packedOrder[packed]] = packed;

            // --- Samples ----------------------------------------------------------
            int sampleCount = curves.PathIds.Length;
            ImportedPathSet result = new()
            {
                pathNames = new string[pathCount],
                pathSampleOffsets = new int[pathCount],
                pathSampleCounts = new int[pathCount],
                pathParents = new int[pathCount],
                pathParentSamples = new int[pathCount],
                pathDepths = new int[pathCount],
                pathRestLengths = new float[pathCount],
                pathClosed = new bool[pathCount],
                samplePositions = new Vector3[sampleCount],
                sampleTangents = new Vector3[sampleCount],
                sampleNormals = new Vector3[sampleCount],
                sampleBinormals = new Vector3[sampleCount],
                sampleDistances = new float[sampleCount],
                sampleResponses = new float[sampleCount]
            };
            int offset = 0;
            int depth = 0;
            int closedPaths = 0;
            for (int packed = 0; packed < pathCount; packed++)
            {
                int file = packedOrder[packed];
                ModelCurvePath description = curves.Paths[file];
                int count = curves.Counts[file];
                int first = curves.Offsets[file];
                for (int index = 0; index < count; index++)
                {
                    int source = first + index;
                    result.samplePositions[offset + index] = ModelBaker.GltfToUnity(
                        curves.Positions[source * 3], curves.Positions[source * 3 + 1], curves.Positions[source * 3 + 2]);
                    result.sampleResponses[offset + index] = curves.Responses[source];
                }
                result.pathNames[packed] = description.Name;
                result.pathSampleOffsets[packed] = offset;
                result.pathSampleCounts[packed] = count;
                result.pathDepths[packed] = depths[file];
                result.pathClosed[packed] = description.Closed;
                result.pathParents[packed] = description.Parent < 0 ? -1 : packedOf[description.Parent];
                if (description.Closed)
                    closedPaths++;
                depth = Math.Max(depth, depths[file]);
                offset += count;
            }
            for (int packed = 0; packed < pathCount; packed++)
            {
                int parent = result.pathParents[packed];
                result.pathParentSamples[packed] = parent < 0
                    ? -1
                    : result.pathSampleOffsets[parent] + curves.Paths[packedOrder[packed]].ParentSample;
            }

            // --- Rest frames and distances, parents first -----------------------
            for (int packed = 0; packed < pathCount; packed++)
            {
                int start = result.pathSampleOffsets[packed];
                int count = result.pathSampleCounts[packed];
                bool closed = result.pathClosed[packed];
                // The curve's own normals are not carried (its tilt is in the rest
                // shape). A root starts from world up; an attached path from its
                // parent's normal where it starts, so a junction does not twist.
                int parentSample = result.pathParentSamples[packed];
                Vector3 seed = parentSample >= 0 ? result.sampleNormals[parentSample] : Vector3.up;
                PathFrames.Build(
                    result.samplePositions, start, count, closed, seed,
                    result.sampleTangents, result.sampleNormals, result.sampleBinormals);
                float distance = 0f;
                for (int sample = start + 1; sample < start + count; sample++)
                {
                    distance += Vector3.Distance(result.samplePositions[sample - 1], result.samplePositions[sample]);
                    result.sampleDistances[sample] = distance;
                }
                if (closed)
                    distance += Vector3.Distance(result.samplePositions[start + count - 1], result.samplePositions[start]);
                result.pathRestLengths[packed] = distance;
            }

            // --- Binding ------------------------------------------------------------
            int pointCount = pathIds.Length;
            result.skinIndices = new int[pointCount * 4];
            result.skinWeights = new Vector4[pointCount];
            for (int point = 0; point < pointCount; point++)
            {
                float id = pathIds[point];
                if (!(id >= 0f) || id >= pathCount || id != Mathf.Floor(id))
                    throw new ModelFormatException(
                        $"Point {point} is bound to path {id}; the file has paths 0 to {pathCount - 1}.");
                float t = parameters[point];
                if (float.IsNaN(t) || float.IsInfinity(t))
                    throw new ModelFormatException($"Point {point} has a path parameter that is not finite.");
                int packed = packedOf[(int)id];
                int start = result.pathSampleOffsets[packed];
                int count = result.pathSampleCounts[packed];
                int low, high;
                float blend;
                if (result.pathClosed[packed])
                {
                    float scaled = Mathf.Repeat(t, 1f) * count;
                    low = Mathf.Min((int)scaled, count - 1);
                    blend = scaled - low;
                    high = (low + 1) % count;
                }
                else
                {
                    float scaled = Mathf.Clamp01(t) * (count - 1);
                    low = Mathf.Min((int)scaled, count - 2);
                    blend = scaled - low;
                    high = low + 1;
                }
                // Strongest first; unused slots repeat it with no weight.
                int strong = blend > 0.5f ? high : low;
                int weak = blend > 0.5f ? low : high;
                float strongWeight = blend > 0.5f ? blend : 1f - blend;
                result.skinIndices[point * 4] = start + strong;
                result.skinIndices[point * 4 + 1] = start + weak;
                result.skinIndices[point * 4 + 2] = start + strong;
                result.skinIndices[point * 4 + 3] = start + strong;
                result.skinWeights[point] = new Vector4(strongWeight, 1f - strongWeight, 0f, 0f);
            }
            return new Result(result, depth, closedPaths);
        }

        /// <summary>Points bound to each path, in file order; for the import report.</summary>
        public static int[] PointsPerPath(int pathCount, float[] pathIds)
        {
            int[] counts = new int[pathCount];
            foreach (float id in pathIds)
            {
                if (id >= 0f && id < pathCount)
                    counts[(int)id]++;
            }
            return counts;
        }
    }
}
