using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Builds a path's rest frames by the rule the resolve stage applies to live paths
    /// (ResolvePaths in PathPipeline.compute, steps 3 to 5, with no twist). The pipeline
    /// copies rest frames while nothing contributes and recomputes them as soon as
    /// something does, so rest frames built any other way make the surface jump on the
    /// first non-zero contribution.
    /// </summary>
    public static class PathFrames
    {
        /// <summary>Matches <c>_Epsilon</c> as the path pipeline sets it.</summary>
        private const float Epsilon = 1e-6f;

        /// <summary>
        /// Fills the frames of the samples <paramref name="start"/> to
        /// <paramref name="start"/> + <paramref name="count"/> - 1.
        /// </summary>
        /// <param name="seedNormal">
        /// The wanted normal at the first sample. It is projected perpendicular to the
        /// tangent there; when it has no perpendicular part a fixed helper replaces it.
        /// </param>
        public static void Build(
            Vector3[] positions,
            int start,
            int count,
            bool closed,
            Vector3 seedNormal,
            Vector3[] tangents,
            Vector3[] normals,
            Vector3[] binormals)
        {
            if (positions == null) throw new ArgumentNullException(nameof(positions));
            if (tangents == null) throw new ArgumentNullException(nameof(tangents));
            if (normals == null) throw new ArgumentNullException(nameof(normals));
            if (binormals == null) throw new ArgumentNullException(nameof(binormals));
            if (count < 2)
                throw new ArgumentException("A path requires at least two samples.", nameof(count));
            int end = start + count;
            if (start < 0 || end > positions.Length || end > tangents.Length ||
                end > normals.Length || end > binormals.Length)
                throw new ArgumentException("The sample range lies outside the arrays.");

            // Tangents: central differences, wrapped when closed, clamped when open.
            Vector3 fallback = Vector3.forward;
            for (int index = start; index < end; index++)
            {
                int previous = index == start ? (closed ? end - 1 : start) : index - 1;
                int next = index + 1 >= end ? (closed ? start : end - 1) : index + 1;
                Vector3 tangent = positions[next] - positions[previous];
                tangents[index] = Vector3.Dot(tangent, tangent) > Epsilon
                    ? Normalize(tangent)
                    : fallback;
                fallback = tangents[index];
            }

            // Normals carried from sample to sample by projection.
            for (int index = start; index < end; index++)
            {
                Vector3 tangent = tangents[index];
                Vector3 reference = index == start ? seedNormal : normals[index - 1];
                Vector3 normal = reference - tangent * Vector3.Dot(reference, tangent);
                if (Vector3.Dot(normal, normal) <= Epsilon)
                {
                    Vector3 helper = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.95f
                        ? Vector3.right
                        : Vector3.up;
                    normal = Vector3.Cross(tangent, helper);
                }
                normal = Normalize(normal);
                normals[index] = normal;
                binormals[index] = Normalize(Vector3.Cross(tangent, normal));
            }

            // Closed seam: spread the transport mismatch along the loop.
            if (!closed || count <= 2)
                return;
            Vector3 first = tangents[start];
            Vector3 transported = normals[end - 1] - first * Vector3.Dot(normals[end - 1], first);
            if (Vector3.Dot(transported, transported) <= Epsilon)
                return;
            transported = Normalize(transported);
            float seamAngle = Mathf.Atan2(
                Vector3.Dot(first, Vector3.Cross(transported, normals[start])),
                Vector3.Dot(transported, normals[start]));
            for (int index = start + 1; index < end; index++)
            {
                float t = (float)(index - start) / (count - 1);
                Vector3 corrected = Normalize(RotateAroundAxis(normals[index], tangents[index], seamAngle * t));
                normals[index] = corrected;
                binormals[index] = Normalize(Vector3.Cross(tangents[index], corrected));
            }
        }

        /// <summary>
        /// The frames of a whole path set in a pose, by the rule the pose stage applies
        /// (BuildPoseFrames in PathPose.compute): tangents from the posed positions, a
        /// path's first normal carried over from rest by its parent's posed frame, and
        /// each normal after it carried from the one before and turned by its twist.
        /// </summary>
        /// <param name="positions">Posed sample positions.</param>
        /// <param name="twists">
        /// Radians about the tangent, per sample. Read, unless
        /// <paramref name="targetNormals"/> is given: then written.
        /// </param>
        /// <param name="targetNormals">
        /// When given, the normal wanted at each sample. Each twist is solved so that
        /// the carried normal turns onto the target, as near as a turn about the
        /// tangent can bring it. This is how a clip is baked.
        /// </param>
        public static void BuildPose(
            PathSetData paths,
            Vector3[] positions,
            float[] twists,
            Vector3[] tangents,
            Vector3[] normals,
            Vector3[] binormals,
            Vector3[] targetNormals = null)
        {
            if (paths == null) throw new ArgumentNullException(nameof(paths));
            int samples = paths.SampleCount;
            if (positions == null || twists == null || tangents == null || normals == null || binormals == null)
                throw new ArgumentNullException(nameof(positions), "Every array is required.");
            if (positions.Length != samples || twists.Length != samples || tangents.Length != samples ||
                normals.Length != samples || binormals.Length != samples ||
                (targetNormals != null && targetNormals.Length != samples))
                throw new ArgumentException("Every array needs one element per path sample.");

            // Parents come before their children in a path set.
            foreach (PathRecord path in paths.Paths)
            {
                int start = (int)path.SampleOffset;
                int count = (int)path.SampleCount;
                int end = start + count;
                bool closed = path.Closed;
                if (closed && targetNormals != null)
                    throw new NotSupportedException("Twists are not solved for closed paths.");

                int parentSample = path.HasParent ? (int)path.ParentSample : start;
                Vector3 restTangent = paths.Tangents[parentSample];
                Vector3 restNormal = paths.Normals[parentSample];
                Vector3 restBinormal = paths.Binormals[parentSample];
                Vector3 poseTangent = path.HasParent ? tangents[parentSample] : restTangent;
                Vector3 poseNormal = path.HasParent ? normals[parentSample] : restNormal;
                Vector3 poseBinormal = path.HasParent ? binormals[parentSample] : restBinormal;
                Vector3 Carried(Vector3 value) =>
                    poseTangent * Vector3.Dot(value, restTangent) +
                    poseNormal * Vector3.Dot(value, restNormal) +
                    poseBinormal * Vector3.Dot(value, restBinormal);

                for (int index = start; index < end; index++)
                {
                    int previous = index == start ? (closed ? end - 1 : start) : index - 1;
                    int next = index + 1 >= end ? (closed ? start : end - 1) : index + 1;
                    Vector3 tangent = positions[next] - positions[previous];
                    tangents[index] = Vector3.Dot(tangent, tangent) > Epsilon
                        ? Normalize(tangent)
                        : Carried(paths.Tangents[index]);
                }

                for (int index = start; index < end; index++)
                {
                    Vector3 tangent = tangents[index];
                    Vector3 reference = index == start ? Carried(paths.Normals[start]) : normals[index - 1];
                    Vector3 normal = reference - tangent * Vector3.Dot(reference, tangent);
                    if (Vector3.Dot(normal, normal) <= Epsilon)
                    {
                        Vector3 helper = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.95f
                            ? Vector3.right
                            : Vector3.up;
                        normal = Vector3.Cross(tangent, helper);
                    }
                    normal = Normalize(normal);
                    if (targetNormals != null)
                    {
                        Vector3 target = targetNormals[index] - tangent * Vector3.Dot(targetNormals[index], tangent);
                        twists[index] = Vector3.Dot(target, target) > Epsilon
                            ? Mathf.Atan2(
                                Vector3.Dot(tangent, Vector3.Cross(normal, target)),
                                Vector3.Dot(normal, target))
                            : 0f;
                    }
                    normal = Normalize(RotateAroundAxis(normal, tangent, twists[index]));
                    normals[index] = normal;
                    binormals[index] = Normalize(Vector3.Cross(tangent, normal));
                }

                if (!closed || count <= 2)
                    continue;
                Vector3 first = tangents[start];
                Vector3 transported = normals[end - 1] - first * Vector3.Dot(normals[end - 1], first);
                if (Vector3.Dot(transported, transported) <= Epsilon)
                    continue;
                transported = Normalize(transported);
                float seamAngle = Mathf.Atan2(
                    Vector3.Dot(first, Vector3.Cross(transported, normals[start])),
                    Vector3.Dot(transported, normals[start]));
                for (int index = start + 1; index < end; index++)
                {
                    float t = (float)(index - start) / (count - 1);
                    Vector3 corrected = Normalize(RotateAroundAxis(normals[index], tangents[index], seamAngle * t));
                    normals[index] = corrected;
                    binormals[index] = Normalize(Vector3.Cross(tangents[index], corrected));
                }
            }
        }

        /// <summary>Rodrigues' rotation, as <c>PG_RotateAroundAxis</c> computes it.</summary>
        private static Vector3 RotateAroundAxis(Vector3 value, Vector3 axis, float angle)
        {
            float sine = Mathf.Sin(angle);
            float cosine = Mathf.Cos(angle);
            return value * cosine + Vector3.Cross(axis, value) * sine +
                   axis * (Vector3.Dot(axis, value) * (1f - cosine));
        }

        // Vector3.normalized returns zero below 1e-5, which is coarser than the kernel.
        private static Vector3 Normalize(Vector3 value) => value / Mathf.Sqrt(Vector3.Dot(value, value));
    }
}
