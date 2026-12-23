using System;
using System.Collections.Generic;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Editor
{
    /// <summary>
    /// Turns a model's armature into the framework's paths and binds the model's
    /// points to them.
    ///
    /// A run of bones is one path: the head of its first bone, then the tail of
    /// every bone, are its samples. A bone's child continues the path when it is in
    /// the same chain (or, where no chains are named, when it is the only child);
    /// any other child starts a path attached at the parent bone's tail. A path
    /// that is attached starts with a sample at the attachment point, which the
    /// resolve stage pins there.
    ///
    /// Bone weights become sample weights by projecting each point on the bone's
    /// axis and sharing the weight between the samples either side of it. Where a
    /// branch starts on its parent, the head of its first bone counts as the
    /// parent's sample, so the junction moves with the parent.
    /// </summary>
    public static class PathBaker
    {
        public const int MinimumSamplesPerBone = 1;
        public const int MaximumSamplesPerBone = 16;

        /// <summary>Samples closer than this are one sample.</summary>
        private const float JoinTolerance = 1e-4f;
        private const float WeightSumTolerance = 1e-3f;

        public readonly struct Result
        {
            public Result(
                ImportedPathSet paths, int depth, int trimmedPoints, float largestTrimmedWeight,
                int[] sampleJoints, float[] sampleFractions, int[] sampleFrameJoints)
            {
                Paths = paths;
                Depth = depth;
                TrimmedPoints = trimmedPoints;
                LargestTrimmedWeight = largestTrimmedWeight;
                SampleJoints = sampleJoints;
                SampleFractions = sampleFractions;
                SampleFrameJoints = sampleFrameJoints;
            }

            public ImportedPathSet Paths { get; }
            public int Depth { get; }
            /// <summary>Points that were bound to more than four samples.</summary>
            public int TrimmedPoints { get; }
            /// <summary>The most weight any one point lost that way, as a fraction of its total.</summary>
            public float LargestTrimmedWeight { get; }
            /// <summary>
            /// Where each sample sits on the skeleton, for anything that poses the paths:
            /// the joint whose bone it lies on, how far along that bone (0 head, 1 tail),
            /// and the joint whose rotation turns its frame. Filled by <see cref="Bake"/>.
            /// </summary>
            public int[] SampleJoints { get; }
            public float[] SampleFractions { get; }
            public int[] SampleFrameJoints { get; }
        }

        /// <param name="skin">The file's skin, in glTF space.</param>
        /// <param name="positions">Point positions, in Unity space.</param>
        /// <param name="firstRender">For each point, the render vertex its influences are read from.</param>
        /// <param name="samplesPerBone">Each bone is divided into this many path segments.</param>
        public static Result Bake(ModelSkin skin, Vector3[] positions, int[] firstRender, int samplesPerBone)
        {
            if (skin == null) throw new ArgumentNullException(nameof(skin));
            if (samplesPerBone < MinimumSamplesPerBone || samplesPerBone > MaximumSamplesPerBone)
                throw new ArgumentOutOfRangeException(nameof(samplesPerBone));

            Bones bones = new(skin);
            List<int>[] children = Children(skin);
            int[] continuation = Continuations(skin, children);
            List<PathPlan> plans = PlanPaths(skin, children, continuation);

            int pathCount = plans.Count;
            ImportedPathSet result = new()
            {
                pathNames = new string[pathCount],
                pathSampleOffsets = new int[pathCount],
                pathSampleCounts = new int[pathCount],
                pathParents = new int[pathCount],
                pathParentSamples = new int[pathCount],
                pathDepths = new int[pathCount],
                pathRestLengths = new float[pathCount]
            };
            SampleLayout layout = LayOutSamples(skin, bones, continuation, plans, samplesPerBone, result);
            result.samplePositions = layout.Positions.ToArray();
            result.sampleResponses = layout.Responses.ToArray();
            BuildRestFrames(result, bones, plans);
            Bind(result, skin, bones, layout, positions, firstRender, samplesPerBone, out int trimmed, out float largestTrimmedWeight);
            return new Result(
                result, layout.Depth, trimmed, largestTrimmedWeight,
                layout.Joints.ToArray(), layout.Fractions.ToArray(), layout.FrameJoints.ToArray());
        }

        /// <summary>The bones at rest, in Unity space: head, tail and the direction their roll points to.</summary>
        private sealed class Bones
        {
            public readonly Vector3[] Heads;
            public readonly Vector3[] Tails;
            public readonly Vector3[] Rolls;

            public Bones(ModelSkin skin)
            {
                int jointCount = skin.Joints.Count;
                Heads = new Vector3[jointCount];
                Tails = new Vector3[jointCount];
                Rolls = new Vector3[jointCount];
                // Rest transforms are composed in glTF space, where the file's
                // quaternions mean what they say, and the results are mirrored.
                SkeletonPose rest = SkeletonPose.Rest(skin);
                for (int joint = 0; joint < jointCount; joint++)
                {
                    Vector3 head = rest.Positions[joint];
                    Vector3 tail = head + rest.Rotations[joint] * new Vector3(0f, skin.Joints[joint].Length, 0f);
                    Vector3 roll = rest.Rotations[joint] * Vector3.forward;
                    Heads[joint] = ModelBaker.GltfToUnity(head.x, head.y, head.z);
                    Tails[joint] = ModelBaker.GltfToUnity(tail.x, tail.y, tail.z);
                    Rolls[joint] = ModelBaker.GltfToUnity(roll.x, roll.y, roll.z);
                }
            }
        }

        /// <summary>The samples of every path, one after another, and where each sits on the skeleton.</summary>
        private sealed class SampleLayout
        {
            public readonly List<Vector3> Positions = new();
            public readonly List<float> Responses = new();
            /// <summary>The bone a sample is on, the fraction along it, and the bone that turns its frame.</summary>
            public readonly List<int> Joints = new();
            public readonly List<float> Fractions = new();
            public readonly List<int> FrameJoints = new();
            public readonly int[] HeadSamples;
            /// <summary>
            /// The sample a bone's head end is bound to. It is the head sample, except
            /// where a path starts on its parent: there it is the parent's sample.
            /// </summary>
            public readonly int[] BoundHeads;
            public int Depth;

            public SampleLayout(int jointCount)
            {
                HeadSamples = new int[jointCount];
                BoundHeads = new int[jointCount];
            }
        }

        private static List<int>[] Children(ModelSkin skin)
        {
            int jointCount = skin.Joints.Count;
            List<int>[] children = new List<int>[jointCount];
            for (int joint = 0; joint < jointCount; joint++)
                children[joint] = new List<int>();
            for (int joint = 0; joint < jointCount; joint++)
            {
                int parent = skin.Joints[joint].Parent;
                if (parent >= 0)
                    children[parent].Add(joint);
            }
            return children;
        }

        /// <summary>Which child continues each bone's path, or -1.</summary>
        private static int[] Continuations(ModelSkin skin, List<int>[] children)
        {
            int jointCount = skin.Joints.Count;
            int[] continuation = new int[jointCount];
            for (int joint = 0; joint < jointCount; joint++)
            {
                continuation[joint] = -1;
                string chain = skin.Joints[joint].Chain;
                foreach (int child in children[joint])
                {
                    string childChain = skin.Joints[child].Chain;
                    bool continues = chain.Length > 0
                        ? childChain == chain
                        : childChain.Length == 0 && children[joint].Count == 1;
                    if (!continues)
                        continue;
                    if (continuation[joint] >= 0)
                        throw new ModelFormatException(
                            $"Chain '{chain}' forks after bone '{skin.Joints[joint].Name}'. " +
                            "A chain is one line; give each branch its own chain name.");
                    continuation[joint] = child;
                }
            }
            return continuation;
        }

        /// <summary>The paths, breadth first: parents first, depth never decreasing.</summary>
        private static List<PathPlan> PlanPaths(ModelSkin skin, List<int>[] children, int[] continuation)
        {
            int jointCount = skin.Joints.Count;
            List<PathPlan> plans = new();
            Queue<PathPlan> pending = new();
            for (int joint = 0; joint < jointCount; joint++)
            {
                if (skin.Joints[joint].Parent < 0)
                    pending.Enqueue(new PathPlan { FirstJoint = joint, ParentPath = -1, ParentJoint = -1 });
            }
            if (pending.Count == 0)
                throw new ModelFormatException("The skin has no root joint.");
            while (pending.Count > 0)
            {
                PathPlan plan = pending.Dequeue();
                int index = plans.Count;
                plans.Add(plan);
                for (int joint = plan.FirstJoint; joint >= 0; joint = continuation[joint])
                {
                    foreach (int child in children[joint])
                    {
                        if (child != continuation[joint])
                            pending.Enqueue(new PathPlan
                            {
                                FirstJoint = child,
                                ParentPath = index,
                                ParentJoint = joint,
                                Depth = plan.Depth + 1
                            });
                    }
                }
            }
            return plans;
        }

        /// <summary>Divides each path's bones into samples, and writes the paths' own rows of <paramref name="result"/>.</summary>
        private static SampleLayout LayOutSamples(
            ModelSkin skin, Bones bones, int[] continuation, List<PathPlan> plans, int samplesPerBone, ImportedPathSet result)
        {
            SampleLayout layout = new(skin.Joints.Count);
            for (int path = 0; path < plans.Count; path++)
            {
                PathPlan plan = plans[path];
                ModelJoint first = skin.Joints[plan.FirstJoint];
                int offset = layout.Positions.Count;
                float startResponse = first.HasHeadResponse ? first.HeadResponse : 1f;
                if (plan.ParentJoint >= 0)
                {
                    // The attachment point. Its response does not matter: the
                    // resolve stage pins an attached path's first sample.
                    layout.Positions.Add(bones.Tails[plan.ParentJoint]);
                    layout.Responses.Add(skin.Joints[plan.ParentJoint].Response);
                    layout.Joints.Add(plan.ParentJoint);
                    layout.Fractions.Add(1f);
                    layout.FrameJoints.Add(plan.FirstJoint);
                }
                float previousResponse = startResponse;
                for (int joint = plan.FirstJoint; joint >= 0; joint = continuation[joint])
                {
                    bool starts = joint == plan.FirstJoint;
                    bool joined = layout.Positions.Count > offset &&
                                  Vector3.Distance(layout.Positions[layout.Positions.Count - 1], bones.Heads[joint]) <= JoinTolerance;
                    if (!joined)
                    {
                        // The root's head, or a bone that does not start where the
                        // previous one ends: the head is a sample of its own.
                        layout.Positions.Add(bones.Heads[joint]);
                        layout.Responses.Add(starts ? startResponse : previousResponse);
                        layout.Joints.Add(joint);
                        layout.Fractions.Add(0f);
                        layout.FrameJoints.Add(joint);
                    }
                    else if (starts && first.HasHeadResponse)
                        layout.Responses[layout.Positions.Count - 1] = startResponse;
                    layout.HeadSamples[joint] = layout.Positions.Count - 1;
                    // An attached path's first sample sits on the parent's sample and
                    // is pinned there, but has the branch's frame, which turns as the
                    // branch bends. Surface around the junction that is weighted to the
                    // branch's first bone must stay with the parent, or the parent
                    // would be sheared by every movement of the branch.
                    layout.BoundHeads[joint] = starts && joined && plan.ParentJoint >= 0
                        ? layout.HeadSamples[plan.ParentJoint] + samplesPerBone
                        : layout.HeadSamples[joint];
                    float headResponse = layout.Responses[layout.HeadSamples[joint]];
                    float tailResponse = skin.Joints[joint].Response;
                    for (int step = 1; step <= samplesPerBone; step++)
                    {
                        float t = (float)step / samplesPerBone;
                        layout.Positions.Add(Vector3.LerpUnclamped(bones.Heads[joint], bones.Tails[joint], t));
                        layout.Responses.Add(Mathf.LerpUnclamped(headResponse, tailResponse, t));
                        layout.Joints.Add(joint);
                        layout.Fractions.Add(t);
                        layout.FrameJoints.Add(joint);
                    }
                    previousResponse = tailResponse;
                }

                result.pathNames[path] = first.Chain.Length > 0 ? first.Chain : first.Name;
                result.pathSampleOffsets[path] = offset;
                result.pathSampleCounts[path] = layout.Positions.Count - offset;
                result.pathParents[path] = plan.ParentPath;
                result.pathParentSamples[path] = plan.ParentJoint >= 0
                    ? layout.HeadSamples[plan.ParentJoint] + samplesPerBone
                    : -1;
                result.pathDepths[path] = plan.Depth;
                layout.Depth = Math.Max(layout.Depth, plan.Depth);
            }
            return layout;
        }

        private static void BuildRestFrames(ImportedPathSet result, Bones bones, List<PathPlan> plans)
        {
            int sampleCount = result.samplePositions.Length;
            result.sampleTangents = new Vector3[sampleCount];
            result.sampleNormals = new Vector3[sampleCount];
            result.sampleBinormals = new Vector3[sampleCount];
            result.sampleDistances = new float[sampleCount];
            for (int path = 0; path < plans.Count; path++)
            {
                int offset = result.pathSampleOffsets[path];
                int count = result.pathSampleCounts[path];
                // Only the first bone's roll is used. Along the path the normal is
                // carried the way the resolve stage carries it, or the surface
                // would jump on the first deformation.
                PathFrames.Build(
                    result.samplePositions, offset, count, closed: false, bones.Rolls[plans[path].FirstJoint],
                    result.sampleTangents, result.sampleNormals, result.sampleBinormals);
                float distance = 0f;
                for (int sample = offset + 1; sample < offset + count; sample++)
                {
                    distance += Vector3.Distance(result.samplePositions[sample - 1], result.samplePositions[sample]);
                    result.sampleDistances[sample] = distance;
                }
                result.pathRestLengths[path] = distance;
            }
        }

        /// <summary>Binds each point to at most four samples, from its four bone weights.</summary>
        private static void Bind(
            ImportedPathSet result, ModelSkin skin, Bones bones, SampleLayout layout, Vector3[] positions, int[] firstRender,
            int samplesPerBone, out int trimmed, out float largestTrimmedWeight)
        {
            int pointCount = positions.Length;
            result.skinIndices = new int[pointCount * 4];
            result.skinWeights = new Vector4[pointCount];
            trimmed = 0;
            largestTrimmedWeight = 0f;
            // A point has four bones, each touching two samples.
            int[] candidates = new int[8];
            float[] candidateWeights = new float[8];
            for (int point = 0; point < pointCount; point++)
            {
                int render = firstRender[point];
                int used = 0;
                float total = 0f;
                for (int slot = 0; slot < 4; slot++)
                {
                    float weight = skin.JointWeights[render * 4 + slot];
                    if (!(weight > 0f))
                        continue;
                    int joint = skin.JointIndices[render * 4 + slot];
                    total += weight;
                    Vector3 axis = bones.Tails[joint] - bones.Heads[joint];
                    float along = Mathf.Clamp01(
                        Vector3.Dot(positions[point] - bones.Heads[joint], axis) / Vector3.Dot(axis, axis));
                    float scaled = along * samplesPerBone;
                    int segment = Mathf.Min((int)scaled, samplesPerBone - 1);
                    float blend = scaled - segment;
                    int sample = layout.HeadSamples[joint] + segment;
                    used = Accumulate(candidates, candidateWeights, used,
                        segment == 0 ? layout.BoundHeads[joint] : sample, weight * (1f - blend));
                    used = Accumulate(candidates, candidateWeights, used, sample + 1, weight * blend);
                }
                if (used == 0 || Mathf.Abs(total - 1f) > WeightSumTolerance)
                    throw new ModelFormatException(
                        used == 0
                            ? $"Point {point} is not weighted to any bone."
                            : $"The bone weights of point {point} sum to {total}, not one.");

                // Largest first; keep four.
                Array.Sort(candidateWeights, candidates, 0, used);
                Array.Reverse(candidateWeights, 0, used);
                Array.Reverse(candidates, 0, used);
                int kept = Math.Min(used, 4);
                float sum = 0f;
                for (int slot = 0; slot < kept; slot++)
                    sum += candidateWeights[slot];
                if (used > 4)
                {
                    trimmed++;
                    largestTrimmedWeight = Mathf.Max(largestTrimmedWeight, (total - sum) / total);
                }
                Vector4 weights = Vector4.zero;
                for (int slot = 0; slot < 4; slot++)
                {
                    // Unused slots repeat the strongest sample with no weight.
                    result.skinIndices[point * 4 + slot] = candidates[slot < kept ? slot : 0];
                    weights[slot] = slot < kept ? candidateWeights[slot] / sum : 0f;
                }
                result.skinWeights[point] = weights;
            }
        }

        private static int Accumulate(int[] samples, float[] weights, int used, int sample, float weight)
        {
            if (!(weight > 0f))
                return used;
            for (int index = 0; index < used; index++)
            {
                if (samples[index] != sample)
                    continue;
                weights[index] += weight;
                return used;
            }
            samples[used] = sample;
            weights[used] = weight;
            return used + 1;
        }

        private sealed class PathPlan
        {
            public int FirstJoint;
            public int ParentPath;
            public int ParentJoint;
            public int Depth;
        }
    }
}
