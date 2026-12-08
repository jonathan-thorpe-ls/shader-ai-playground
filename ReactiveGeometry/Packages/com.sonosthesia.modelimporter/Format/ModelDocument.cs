using System;
using System.Collections.Generic;

namespace Sonosthesia.ModelImporter.Format
{
    /// <summary>
    /// A model file as plain arrays, in the file's own conventions: standard streams
    /// in glTF space (right-handed, Y up), custom attributes exactly as Blender wrote
    /// them (Z up for vectors), one entry per render vertex. Converting to Unity
    /// space and welding render vertices into points is the baker's job.
    /// </summary>
    public sealed class ModelDocument
    {
        public string Name;
        public int Profile;
        /// <summary>Versions recorded by the Blender package, for the import report.</summary>
        public string Blender;
        public string Exporter;
        public string Generator;

        public int RenderVertexCount;
        /// <summary>Three floats per render vertex.</summary>
        public float[] Positions;
        /// <summary>Three floats per render vertex.</summary>
        public float[] Normals;
        /// <summary>Four floats per render vertex, or <c>null</c> when the file has no tangents.</summary>
        public float[] Tangents;
        /// <summary>Two floats per render vertex, or <c>null</c> when the file has no UV map.</summary>
        public float[] Coordinates;
        /// <summary>Three render-vertex indices per triangle, in the file's winding.</summary>
        public int[] Indices;

        public readonly List<ModelAttribute> Attributes = new();
        public ModelManifest Manifest;
        /// <summary>The armature the mesh is skinned to, or <c>null</c> for an unskinned model.</summary>
        public ModelSkin Skin;

        public ModelAttribute FindRole(string role)
        {
            foreach (ModelAttribute attribute in Attributes)
            {
                if (attribute.Role == role)
                    return attribute;
            }
            return null;
        }
    }

    /// <summary>A custom attribute and its description from the file's schema.</summary>
    public sealed class ModelAttribute
    {
        /// <summary>The attribute's name in the file, for example <c>_STIFFNESS</c>.</summary>
        public string FileName;
        /// <summary>The attribute id it maps to, for example <c>Stiffness</c>.</summary>
        public string Id;
        /// <summary><c>Vertex</c> or <c>Primitive</c>.</summary>
        public string Domain;
        /// <summary><c>Float</c>, <c>Float2</c>, <c>Float3</c>, <c>Float4</c> or <c>UInt</c>.</summary>
        public string Format;
        /// <summary><c>Smooth</c> or <c>Flat</c>.</summary>
        public string Interpolation;
        /// <summary>For vectors: <c>direction</c>, <c>position</c> or <c>data</c>. Empty for scalars.</summary>
        public string Kind;
        /// <summary>What the importer does with it itself (<see cref="ModelRoles"/>), or empty.</summary>
        public string Role;
        public string Unit;
        public bool HasRange;
        public float Minimum;
        public float Maximum;
        /// <summary>Components per element.</summary>
        public int Width;
        /// <summary><see cref="Width"/> floats per render vertex.</summary>
        public float[] Values;
    }

    public static class ModelRoles
    {
        public const string PointId = "point_id";
        public const string RegionId = "region_id";
        public const string Mass = "mass";
        public const string DeformationWeight = "deformation_weight";
    }

    /// <summary>What the Blender package counted before export; the import must reproduce it.</summary>
    public sealed class ModelManifest
    {
        public int Points;
        public int Triangles;
        public int Edges;
        public int Regions;
        public bool Closed;
        /// <summary>Deforming bones of the armature; zero for an unskinned model.</summary>
        public int Joints;
        /// <summary>Names of the armature's clips; empty for a model without any.</summary>
        public string[] Clips = Array.Empty<string>();
        /// <summary>Where Blender had the bones at one moment of each clip, for the importer to check its bake against.</summary>
        public ModelClipProbe[] ClipProbes = Array.Empty<ModelClipProbe>();
    }

    /// <summary>
    /// The pose Blender gave the armature at one moment of a clip. Positions and
    /// directions are in the armature's space with Blender's axes (Z up).
    /// </summary>
    public sealed class ModelClipProbe
    {
        public string Clip;
        /// <summary>Seconds from the clip's first key.</summary>
        public float Time;
        public string[] Bones;
        /// <summary>Three numbers per bone: where its tail is.</summary>
        public float[] Tails;
        /// <summary>Three numbers per bone: the direction of its Z axis.</summary>
        public float[] Rolls;
    }

    /// <summary>
    /// The armature a model is skinned to: its deforming bones as joints, and four
    /// joint influences per render vertex.
    /// </summary>
    public sealed class ModelSkin
    {
        public readonly List<ModelJoint> Joints = new();
        /// <summary>Four indices into <see cref="Joints"/> per render vertex.</summary>
        public int[] JointIndices;
        /// <summary>Four weights per render vertex.</summary>
        public float[] JointWeights;
        /// <summary>The armature's animations, in file order.</summary>
        public readonly List<ModelClip> Clips = new();
    }

    /// <summary>
    /// One deforming bone. The transform is the bone's rest pose relative to its
    /// parent joint, in glTF space; the bone runs along its local Y axis.
    /// </summary>
    public sealed class ModelJoint
    {
        public string Name;
        /// <summary>Index of the parent in <see cref="ModelSkin.Joints"/>, or -1 for a root.</summary>
        public int Parent = -1;
        public float[] Translation = { 0f, 0f, 0f };
        /// <summary>Quaternion as x, y, z, w.</summary>
        public float[] Rotation = { 0f, 0f, 0f, 1f };
        /// <summary>glTF stores only bone heads, so the Blender package writes the length.</summary>
        public float Length;
        /// <summary>Name of the chain the bone belongs to, or empty.</summary>
        public string Chain = string.Empty;
        /// <summary>Deformation response at the bone's tail.</summary>
        public float Response = 1f;
        public bool HasHeadResponse;
        /// <summary>Response at the bone's head; read only where a path starts.</summary>
        public float HeadResponse = 1f;
    }

    /// <summary>
    /// One animation of the armature: keys per joint, relative to the joint's parent,
    /// in glTF space, as the joints' rest transforms are. A joint without a track keeps
    /// its rest value.
    /// </summary>
    public sealed class ModelClip
    {
        public string Name;
        /// <summary>One entry per joint: quaternion keys (x, y, z, w), or null.</summary>
        public ModelTrack[] Rotations;
        /// <summary>One entry per joint: translation keys, or null.</summary>
        public ModelTrack[] Translations;
        /// <summary>Time of the earliest key, in seconds.</summary>
        public float Start;
        /// <summary>Time of the latest key, in seconds.</summary>
        public float End;
        /// <summary>The clip changes a joint's scale. The importer does not apply scale.</summary>
        public bool ScalesJoints;
    }

    /// <summary>Keys of one joint property over time.</summary>
    public sealed class ModelTrack
    {
        /// <summary>Key times in seconds, increasing.</summary>
        public float[] Times;
        /// <summary><see cref="Width"/> floats per key.</summary>
        public float[] Values;
        public int Width;
        /// <summary>Hold each key until the next; otherwise keys are joined by straight lines.</summary>
        public bool Step;

        /// <summary>
        /// Writes the value at <paramref name="time"/> into <paramref name="target"/>.
        /// Before the first key and after the last, the nearest key holds. A track four
        /// wide is a rotation: its keys are blended the short way round and the result
        /// has unit length.
        /// </summary>
        public void Evaluate(float time, float[] target)
        {
            int count = Times.Length;
            // First key later than the time.
            int low = 0, high = count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (Times[middle] > time)
                    high = middle;
                else
                    low = middle + 1;
            }
            int before = Math.Max(low - 1, 0);
            int after = Math.Min(low, count - 1);
            float blend = 0f;
            if (after > before && !Step)
                blend = (time - Times[before]) / (Times[after] - Times[before]);
            float sign = 1f;
            if (Width == 4)
            {
                float dot = 0f;
                for (int part = 0; part < 4; part++)
                    dot += Values[before * 4 + part] * Values[after * 4 + part];
                if (dot < 0f)
                    sign = -1f;
            }
            float squared = 0f;
            for (int part = 0; part < Width; part++)
            {
                float from = Values[before * Width + part];
                float to = Values[after * Width + part] * sign;
                target[part] = from + (to - from) * blend;
                squared += target[part] * target[part];
            }
            if (Width == 4 && squared > 0f)
            {
                float scale = 1f / (float)Math.Sqrt(squared);
                for (int part = 0; part < 4; part++)
                    target[part] *= scale;
            }
        }
    }
}
