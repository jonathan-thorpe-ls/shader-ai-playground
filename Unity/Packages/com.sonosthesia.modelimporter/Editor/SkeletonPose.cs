using UnityEngine;
using Sonosthesia.ModelImporter.Format;

namespace Sonosthesia.ModelImporter.Editor
{
    /// <summary>
    /// The joints' transforms in the model's space, glTF axes: at rest (<see cref="Rest"/>), or as a
    /// clip poses them. The path baker and the clip baker both take the skeleton from here, so a clip
    /// at rest is the model at rest.
    /// </summary>
    internal sealed class SkeletonPose
    {
        public readonly Vector3[] Positions;
        public readonly Quaternion[] Rotations;

        public SkeletonPose(int jointCount)
        {
            Positions = new Vector3[jointCount];
            Rotations = new Quaternion[jointCount];
        }

        public static SkeletonPose Rest(ModelSkin skin)
        {
            SkeletonPose pose = new(skin.Joints.Count);
            pose.Compose(skin, ParentFirst(skin), null, 0f);
            return pose;
        }

        /// <summary>Joint indices with every parent before its children.</summary>
        public static int[] ParentFirst(ModelSkin skin)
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
        public void Compose(ModelSkin skin, int[] order, ModelClip clip, float time)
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
                    Positions[joint] = translation;
                    Rotations[joint] = rotation;
                }
                else
                {
                    Positions[joint] = Positions[description.Parent] +
                                       Rotations[description.Parent] * translation;
                    Rotations[joint] = Rotations[description.Parent] * rotation;
                }
            }
        }
    }
}
