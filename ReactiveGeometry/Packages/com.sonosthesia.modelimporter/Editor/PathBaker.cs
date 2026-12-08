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
            int jointCount = skin.Joints.Count;

            // --- Bones in Unity space ------------------------------------------
            Vector3[] heads = new Vector3[jointCount];
            Vector3[] tails = new Vector3[jointCount];
            Vector3[] rolls = new Vector3[jointCount];
            {
                // Rest transforms are composed in glTF space, where the file's
                // quaternions mean what they say, and the results are mirrored.
                Vector3[] worldPositions = new Vector3[jointCount];
                Quaternion[] worldRotations = new Quaternion[jointCount];
                int[] state = new int[jointCount];
                for (int joint = 0; joint < jointCount; joint++)
                    Resolve(skin, joint, worldPositions, worldRotations, state);
                for (int joint = 0; joint < jointCount; joint++)
                {
                    Vector3 head = worldPositions[joint];
                    Vector3 tail = head + worldRotations[joint] * new Vector3(0f, skin.Joints[joint].Length, 0f);
                    Vector3 roll = worldRotations[joint] * Vector3.forward;
                    heads[joint] = ModelBaker.GltfToUnity(head.x, head.y, head.z);
                    tails[joint] = ModelBaker.GltfToUnity(tail.x, tail.y, tail.z);
                    rolls[joint] = ModelBaker.GltfToUnity(roll.x, roll.y, roll.z);
                }
            }

            // --- Which child continues a bone's path ---------------------------
            List<int>[] children = new List<int>[jointCount];
            for (int joint = 0; joint < jointCount; joint++)
                children[joint] = new List<int>();
            for (int joint = 0; joint < jointCount; joint++)
            {
                int parent = skin.Joints[joint].Parent;
                if (parent >= 0)
                    children[parent].Add(joint);
            }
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

            // --- Paths, breadth first: parents first, depth never decreasing ---
            List<PathPlan> plans = new();
            Queue<PathPlan> pending = new();
            for (int joint = 0; joint < jointCount; joint++)
            {
                if (skin.Joints[joint].Parent < 0)
                    pending.Enqueue(new PathPlan { FirstJoint = joint, ParentPath = -1, ParentJoint = -1 });
            }
            if (pending.Count == 0)
                throw new ModelFormatException("The skin has no root joint.");
            int[] pathOfJoint = new int[jointCount];
            while (pending.Count > 0)
            {
                PathPlan plan = pending.Dequeue();
                int index = plans.Count;
                plans.Add(plan);
                for (int joint = plan.FirstJoint; joint >= 0; joint = continuation[joint])
                {
                    pathOfJoint[joint] = index;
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

            // --- Samples ---------------------------------------------------------
            List<Vector3> samples = new();
            List<float> responses = new();
            // Where each sample sits on the skeleton: bone, fraction along it, and the
            // bone that turns its frame.
            List<int> sampleJoints = new();
            List<float> sampleFractions = new();
            List<int> sampleFrameJoints = new();
            int[] headSample = new int[jointCount];
            // The sample a bone's head end is bound to. It is the head sample, except
            // where a path starts on its parent: there it is the parent's sample.
            int[] boundHead = new int[jointCount];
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
            int depth = 0;
            for (int path = 0; path < pathCount; path++)
            {
                PathPlan plan = plans[path];
                ModelJoint first = skin.Joints[plan.FirstJoint];
                int offset = samples.Count;
                float startResponse = first.HasHeadResponse ? first.HeadResponse : 1f;
                if (plan.ParentJoint >= 0)
                {
                    // The attachment point. Its response does not matter: the
                    // resolve stage pins an attached path's first sample.
                    samples.Add(tails[plan.ParentJoint]);
                    responses.Add(skin.Joints[plan.ParentJoint].Response);
                    sampleJoints.Add(plan.ParentJoint);
                    sampleFractions.Add(1f);
                    sampleFrameJoints.Add(plan.FirstJoint);
                }
                float previousResponse = startResponse;
                for (int joint = plan.FirstJoint; joint >= 0; joint = continuation[joint])
                {
                    bool starts = joint == plan.FirstJoint;
                    bool joined = samples.Count > offset &&
                                  Vector3.Distance(samples[samples.Count - 1], heads[joint]) <= JoinTolerance;
                    if (!joined)
                    {
                        // The root's head, or a bone that does not start where the
                        // previous one ends: the head is a sample of its own.
                        samples.Add(heads[joint]);
                        responses.Add(starts ? startResponse : previousResponse);
                        sampleJoints.Add(joint);
                        sampleFractions.Add(0f);
                        sampleFrameJoints.Add(joint);
                    }
                    else if (starts && first.HasHeadResponse)
                        responses[samples.Count - 1] = startResponse;
                    headSample[joint] = samples.Count - 1;
                    // An attached path's first sample sits on the parent's sample and
                    // is pinned there, but has the branch's frame, which turns as the
                    // branch bends. Surface around the junction that is weighted to the
                    // branch's first bone must stay with the parent, or the parent
                    // would be sheared by every movement of the branch.
                    boundHead[joint] = starts && joined && plan.ParentJoint >= 0
                        ? headSample[plan.ParentJoint] + samplesPerBone
                        : headSample[joint];
                    float headResponse = responses[headSample[joint]];
                    float tailResponse = skin.Joints[joint].Response;
                    for (int step = 1; step <= samplesPerBone; step++)
                    {
                        float t = (float)step / samplesPerBone;
                        samples.Add(Vector3.LerpUnclamped(heads[joint], tails[joint], t));
                        responses.Add(Mathf.LerpUnclamped(headResponse, tailResponse, t));
                        sampleJoints.Add(joint);
                        sampleFractions.Add(t);
                        sampleFrameJoints.Add(joint);
                    }
                    previousResponse = tailResponse;
                }

                result.pathNames[path] = first.Chain.Length > 0 ? first.Chain : first.Name;
                result.pathSampleOffsets[path] = offset;
                result.pathSampleCounts[path] = samples.Count - offset;
                result.pathParents[path] = plan.ParentPath;
                result.pathParentSamples[path] = plan.ParentJoint >= 0
                    ? headSample[plan.ParentJoint] + samplesPerBone
                    : -1;
                result.pathDepths[path] = plan.Depth;
                depth = Math.Max(depth, plan.Depth);
            }

            // --- Rest frames and distances -------------------------------------
            int sampleCount = samples.Count;
            result.samplePositions = samples.ToArray();
            result.sampleResponses = responses.ToArray();
            result.sampleTangents = new Vector3[sampleCount];
            result.sampleNormals = new Vector3[sampleCount];
            result.sampleBinormals = new Vector3[sampleCount];
            result.sampleDistances = new float[sampleCount];
            for (int path = 0; path < pathCount; path++)
            {
                int offset = result.pathSampleOffsets[path];
                int count = result.pathSampleCounts[path];
                // Only the first bone's roll is used. Along the path the normal is
                // carried the way the resolve stage carries it, or the surface
                // would jump on the first deformation.
                PathFrames.Build(
                    result.samplePositions, offset, count, closed: false, rolls[plans[path].FirstJoint],
                    result.sampleTangents, result.sampleNormals, result.sampleBinormals);
                float distance = 0f;
                for (int sample = offset + 1; sample < offset + count; sample++)
                {
                    distance += Vector3.Distance(result.samplePositions[sample - 1], result.samplePositions[sample]);
                    result.sampleDistances[sample] = distance;
                }
                result.pathRestLengths[path] = distance;
            }

            // --- Binding ---------------------------------------------------------
            int pointCount = positions.Length;
            result.skinIndices = new int[pointCount * 4];
            result.skinWeights = new Vector4[pointCount];
            int trimmed = 0;
            float largestTrimmedWeight = 0f;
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
                    Vector3 axis = tails[joint] - heads[joint];
                    float along = Mathf.Clamp01(
                        Vector3.Dot(positions[point] - heads[joint], axis) / Vector3.Dot(axis, axis));
                    float scaled = along * samplesPerBone;
                    int segment = Mathf.Min((int)scaled, samplesPerBone - 1);
                    float blend = scaled - segment;
                    int sample = headSample[joint] + segment;
                    used = Accumulate(candidates, candidateWeights, used,
                        segment == 0 ? boundHead[joint] : sample, weight * (1f - blend));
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

            return new Result(
                result, depth, trimmed, largestTrimmedWeight,
                sampleJoints.ToArray(), sampleFractions.ToArray(), sampleFrameJoints.ToArray());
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

        private static void Resolve(
            ModelSkin skin, int joint, Vector3[] positions, Quaternion[] rotations, int[] state)
        {
            if (state[joint] == 2)
                return;
            if (state[joint] == 1)
                throw new ModelFormatException("The joint hierarchy has a cycle.");
            state[joint] = 1;
            ModelJoint description = skin.Joints[joint];
            Vector3 translation = new(
                description.Translation[0], description.Translation[1], description.Translation[2]);
            Quaternion rotation = new(
                description.Rotation[0], description.Rotation[1], description.Rotation[2], description.Rotation[3]);
            float norm = Mathf.Sqrt(Quaternion.Dot(rotation, rotation));
            if (!(norm > 1e-6f))
                throw new ModelFormatException($"Joint '{description.Name}' has a zero rotation.");
            rotation = new Quaternion(rotation.x / norm, rotation.y / norm, rotation.z / norm, rotation.w / norm);
            if (description.Parent < 0)
            {
                positions[joint] = translation;
                rotations[joint] = rotation;
            }
            else
            {
                Resolve(skin, description.Parent, positions, rotations, state);
                positions[joint] = positions[description.Parent] + rotations[description.Parent] * translation;
                rotations[joint] = rotations[description.Parent] * rotation;
            }
            state[joint] = 2;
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
