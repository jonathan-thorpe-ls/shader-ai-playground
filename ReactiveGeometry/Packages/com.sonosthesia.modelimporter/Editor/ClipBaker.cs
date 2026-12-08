using System;
using System.Collections.Generic;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Editor
{
    /// <summary>
    /// Bakes a model's armature animations to its paths: for every frame of a clip,
    /// where each path sample is and how far its frame is turned about the path.
    ///
    /// A sample lies on a bone, so its position follows that bone. Its frame cannot
    /// be stored as it is, because the pipeline rebuilds frames from positions each
    /// frame; what is stored is the twist that pipeline needs to add, at that sample,
    /// to arrive at the frame the bone gives. The twists are solved with the same
    /// code the runtime mirrors (<see cref="PathFrames.BuildPose"/>).
    /// </summary>
    public static class ClipBaker
    {
        public const float MinimumFrameRate = 1f;
        public const float MaximumFrameRate = 120f;
        public const float DefaultFrameRate = 30f;

        /// <summary>Most values (frames times samples) one model's clips may hold: 64 MB.</summary>
        public const int MaximumValues = 4 * 1024 * 1024;

        /// <summary>How far the composed rest pose may sit from the baked rest samples, relative to the model's size.</summary>
        private const float RestTolerance = 1e-4f;
        /// <summary>How close a clip's last frame must be to its first to count as a loop, relative to the model's size.</summary>
        private const float LoopTolerance = 2e-3f;
        private const float LoopTwistTolerance = 0.02f;
        /// <summary>How far a bone may sit from where Blender had it, relative to the model's size.</summary>
        private const float ProbeTolerance = 1e-3f;
        /// <summary>Cosine of the angle a bone's roll may be off by: about one degree.</summary>
        private const float ProbeRollAgreement = 0.9998f;

        /// <param name="skin">The file's skin and clips, in glTF space.</param>
        /// <param name="baked">The paths baked from that skin.</param>
        /// <param name="frameRate">Wanted frames per second. Each clip's own rate is the nearest that divides its length evenly.</param>
        /// <param name="probes">Poses Blender recorded, which the bake must reproduce. May be empty.</param>
        public static ImportedClip[] Bake(
            ModelSkin skin, PathBaker.Result baked, float frameRate, ModelClipProbe[] probes, List<string> warnings)
        {
            if (skin == null) throw new ArgumentNullException(nameof(skin));
            if (warnings == null) throw new ArgumentNullException(nameof(warnings));
            if (skin.Clips.Count == 0)
                return Array.Empty<ImportedClip>();
            if (!(frameRate >= MinimumFrameRate) || frameRate > MaximumFrameRate)
                throw new ArgumentOutOfRangeException(nameof(frameRate));

            ImportedPathSet imported = baked.Paths;
            PathSetData paths = imported.CreatePathSet();
            int sampleCount = paths.SampleCount;
            int jointCount = skin.Joints.Count;
            int[] order = ParentFirst(skin);

            Pose rest = new(jointCount);
            Compose(skin, order, null, 0f, rest);

            Vector3[] positions = new Vector3[sampleCount];
            Vector3[] targets = new Vector3[sampleCount];
            Vector3[] tangents = new Vector3[sampleCount];
            Vector3[] normals = new Vector3[sampleCount];
            Vector3[] binormals = new Vector3[sampleCount];
            float[] twists = new float[sampleCount];

            // The path baker and this class each compose the skeleton. If they ever
            // disagree, a clip at rest would not be the model at rest.
            Bounds bounds = new(imported.samplePositions[0], Vector3.zero);
            foreach (Vector3 position in imported.samplePositions)
                bounds.Encapsulate(position);
            float size = Mathf.Max(bounds.size.magnitude, 1e-3f);
            Place(skin, baked, rest, rest, imported.sampleNormals, positions, targets);
            for (int sample = 0; sample < sampleCount; sample++)
            {
                if (Vector3.Distance(positions[sample], imported.samplePositions[sample]) > RestTolerance * size)
                    throw new ModelFormatException(
                        $"Path sample {sample} is not where the rest pose of bone " +
                        $"'{skin.Joints[baked.SampleJoints[sample]].Name}' puts it. The clips cannot be baked.");
            }
            Check(skin, order, probes ?? Array.Empty<ModelClipProbe>(), size);

            long total = 0;
            ImportedClip[] clips = new ImportedClip[skin.Clips.Count];
            Pose pose = new(jointCount);
            for (int index = 0; index < clips.Length; index++)
            {
                ModelClip source = skin.Clips[index];
                float duration = source.End - source.Start;
                int frameCount = Mathf.Max(2, Mathf.RoundToInt(duration * frameRate) + 1);
                total += (long)frameCount * sampleCount;
                if (total > MaximumValues)
                    throw new ModelFormatException(
                        $"The model's clips need more than {MaximumValues} values at {frameRate} frames per second " +
                        $"({sampleCount} path samples). Lower the clip frame rate or shorten the clips.");
                if (source.ScalesJoints)
                    warnings.Add($"Clip '{source.Name}' animates bone scale, which is ignored: paths have no scale.");

                Vector4[] frames = new Vector4[frameCount * sampleCount];
                for (int frame = 0; frame < frameCount; frame++)
                {
                    float time = source.Start + duration * frame / (frameCount - 1);
                    Compose(skin, order, source, time, pose);
                    Place(skin, baked, rest, pose, imported.sampleNormals, positions, targets);
                    PathFrames.BuildPose(paths, positions, twists, tangents, normals, binormals, targets);
                    int offset = frame * sampleCount;
                    for (int sample = 0; sample < sampleCount; sample++)
                    {
                        float twist = twists[sample];
                        if (frame > 0)
                        {
                            // A twist is an angle, so it is only known to a whole turn.
                            // Frames are blended as numbers: keep each near the last.
                            float previous = frames[offset - sampleCount + sample].w;
                            twist += 2f * Mathf.PI * Mathf.Round((previous - twist) / (2f * Mathf.PI));
                        }
                        Vector3 position = positions[sample];
                        frames[offset + sample] = new Vector4(position.x, position.y, position.z, twist);
                    }
                }

                clips[index] = new ImportedClip
                {
                    name = source.Name,
                    frameRate = (frameCount - 1) / duration,
                    frameCount = frameCount,
                    loops = Loops(frames, frameCount, sampleCount, size),
                    frames = frames
                };
            }
            return clips;
        }

        /// <summary>
        /// Compares the skeleton, posed by this class, with what Blender recorded at
        /// export. Axes, handedness and the order rotations are applied in are all
        /// easy to get plausibly wrong; this is the only check against the source.
        /// </summary>
        private static void Check(ModelSkin skin, int[] order, ModelClipProbe[] probes, float size)
        {
            Pose pose = new(skin.Joints.Count);
            foreach (ModelClipProbe probe in probes)
            {
                ModelClip clip = skin.Clips.Find(candidate => candidate.Name == probe.Clip)
                    ?? throw new ModelFormatException(
                        $"The manifest records a pose of clip '{probe.Clip}', which the file does not hold.");
                Compose(skin, order, clip, clip.Start + probe.Time, pose);
                for (int bone = 0; bone < probe.Bones.Length; bone++)
                {
                    string name = probe.Bones[bone];
                    int joint = skin.Joints.FindIndex(candidate => candidate.Name == name);
                    if (joint < 0)
                        throw new ModelFormatException(
                            $"The manifest records a pose of bone '{name}', which the skin does not hold.");
                    Vector3 tail = pose.Positions[joint] +
                                   pose.Rotations[joint] * new Vector3(0f, skin.Joints[joint].Length, 0f);
                    Vector3 roll = pose.Rotations[joint] * Vector3.forward;
                    float distance = Vector3.Distance(
                        ModelBaker.GltfToUnity(tail.x, tail.y, tail.z),
                        ModelBaker.BlenderToUnity(
                            probe.Tails[bone * 3], probe.Tails[bone * 3 + 1], probe.Tails[bone * 3 + 2]));
                    float agreement = Vector3.Dot(
                        ModelBaker.GltfToUnity(roll.x, roll.y, roll.z),
                        ModelBaker.BlenderToUnity(
                            probe.Rolls[bone * 3], probe.Rolls[bone * 3 + 1], probe.Rolls[bone * 3 + 2]).normalized);
                    if (distance > ProbeTolerance * size || agreement < ProbeRollAgreement)
                        throw new ModelFormatException(
                            $"Clip '{probe.Clip}' does not put bone '{name}' where Blender had it {probe.Time:0.###} s in: " +
                            (distance > ProbeTolerance * size
                                ? $"its tail is {distance:0.####} away."
                                : $"it is rolled {Mathf.Acos(Mathf.Clamp(agreement, -1f, 1f)) * Mathf.Rad2Deg:0.#} degrees about its length.") +
                            " The exporter and the importer disagree about the animation.");
                }
            }
        }

        /// <summary>The joints' transforms in the model's space, glTF axes.</summary>
        private sealed class Pose
        {
            public readonly Vector3[] Positions;
            public readonly Quaternion[] Rotations;

            public Pose(int jointCount)
            {
                Positions = new Vector3[jointCount];
                Rotations = new Quaternion[jointCount];
            }
        }

        /// <summary>Joint indices with every parent before its children.</summary>
        private static int[] ParentFirst(ModelSkin skin)
        {
            int jointCount = skin.Joints.Count;
            int[] order = new int[jointCount];
            int[] state = new int[jointCount];
            int filled = 0;
            for (int joint = 0; joint < jointCount; joint++)
            {
                // Walk up to the nearest placed ancestor, then place the way back down.
                int depth = 0;
                for (int at = joint; at >= 0 && state[at] == 0; at = skin.Joints[at].Parent)
                {
                    if (++depth > jointCount)
                        throw new ModelFormatException("The joint hierarchy has a cycle.");
                }
                int end = filled + depth;
                int slot = end;
                for (int at = joint; at >= 0 && state[at] == 0; at = skin.Joints[at].Parent)
                {
                    order[--slot] = at;
                    state[at] = 1;
                }
                filled = end;
            }
            return order;
        }

        /// <summary>
        /// Composes joint transforms in glTF space, where the file's quaternions mean
        /// what they say. With no clip, the rest pose.
        /// </summary>
        private static void Compose(ModelSkin skin, int[] order, ModelClip clip, float time, Pose pose)
        {
            float[] translationKey = new float[3];
            float[] rotationKey = new float[4];
            foreach (int joint in order)
            {
                ModelJoint description = skin.Joints[joint];
                ModelTrack translationTrack = clip?.Translations[joint];
                ModelTrack rotationTrack = clip?.Rotations[joint];
                float[] translationValue = description.Translation;
                float[] rotationValue = description.Rotation;
                if (translationTrack != null)
                {
                    translationTrack.Evaluate(time, translationKey);
                    translationValue = translationKey;
                }
                if (rotationTrack != null)
                {
                    rotationTrack.Evaluate(time, rotationKey);
                    rotationValue = rotationKey;
                }
                Vector3 translation = new(translationValue[0], translationValue[1], translationValue[2]);
                Quaternion rotation = new(rotationValue[0], rotationValue[1], rotationValue[2], rotationValue[3]);
                float norm = Mathf.Sqrt(Quaternion.Dot(rotation, rotation));
                if (!(norm > 1e-6f))
                    throw new ModelFormatException($"Joint '{description.Name}' has a zero rotation.");
                rotation = new Quaternion(rotation.x / norm, rotation.y / norm, rotation.z / norm, rotation.w / norm);
                if (description.Parent < 0)
                {
                    pose.Positions[joint] = translation;
                    pose.Rotations[joint] = rotation;
                }
                else
                {
                    pose.Positions[joint] = pose.Positions[description.Parent] +
                                            pose.Rotations[description.Parent] * translation;
                    pose.Rotations[joint] = pose.Rotations[description.Parent] * rotation;
                }
            }
        }

        /// <summary>
        /// Where a pose puts each path sample, and the normal it gives each: the rest
        /// normal turned as the sample's bone has turned since rest. Both in Unity space.
        /// </summary>
        private static void Place(
            ModelSkin skin, PathBaker.Result baked, Pose rest, Pose pose, Vector3[] restNormals,
            Vector3[] positions, Vector3[] targets)
        {
            for (int sample = 0; sample < positions.Length; sample++)
            {
                int joint = baked.SampleJoints[sample];
                Vector3 along = new(0f, skin.Joints[joint].Length * baked.SampleFractions[sample], 0f);
                Vector3 position = pose.Positions[joint] + pose.Rotations[joint] * along;
                positions[sample] = ModelBaker.GltfToUnity(position.x, position.y, position.z);

                // The conversion between the two spaces is a mirror, which undoes itself.
                int frameJoint = baked.SampleFrameJoints[sample];
                Quaternion turned = pose.Rotations[frameJoint] * Quaternion.Inverse(rest.Rotations[frameJoint]);
                Vector3 normal = restNormals[sample];
                Vector3 target = turned * ModelBaker.GltfToUnity(normal.x, normal.y, normal.z);
                targets[sample] = ModelBaker.GltfToUnity(target.x, target.y, target.z);
            }
        }

        private static bool Loops(Vector4[] frames, int frameCount, int sampleCount, float size)
        {
            int last = (frameCount - 1) * sampleCount;
            for (int sample = 0; sample < sampleCount; sample++)
            {
                Vector4 first = frames[sample];
                Vector4 final = frames[last + sample];
                if (Vector3.Distance(first, final) > LoopTolerance * size)
                    return false;
                // The last frame may be whole turns away from the first.
                float twist = Mathf.Abs(Mathf.DeltaAngle(first.w * Mathf.Rad2Deg, final.w * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                if (twist > LoopTwistTolerance)
                    return false;
            }
            return true;
        }
    }
}
