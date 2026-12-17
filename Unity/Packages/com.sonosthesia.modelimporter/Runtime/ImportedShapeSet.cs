using System;
using UnityEngine;

namespace Sonosthesia.ModelImporter
{
    /// <summary>
    /// The shape keys a model was exported with (model importer phase 2, M12): for each,
    /// one delta per point in the model's own space (Unity axes), stored dense, shape after
    /// shape. A delta is what the shape adds at weight 1, on top of the rest position. Empty
    /// for a model without shape keys.
    /// </summary>
    /// <remarks>
    /// Deltas are kept in model space, not in the rest frames of a path binding, because
    /// those frames are built when a host is created (as the rest offsets are), and a model
    /// may be hosted on the surface stage, which has no frames.
    /// </remarks>
    [Serializable]
    public sealed class ImportedShapeSet
    {
        /// <summary>The shape keys' names, as in Blender.</summary>
        public string[] names = Array.Empty<string>();
        /// <summary>The longest delta of each shape, in metres.</summary>
        public float[] largest = Array.Empty<float>();
        /// <summary>How many points each shape moves.</summary>
        public int[] moving = Array.Empty<int>();
        /// <summary>Point count deltas per shape, shape after shape.</summary>
        public Vector3[] deltas = Array.Empty<Vector3>();
        public int pointCount;

        public int Count => names.Length;
        public bool HasShapes => names.Length > 0;

        /// <summary>The index of the shape called <paramref name="name"/>, or -1.</summary>
        public int IndexOf(string name)
        {
            if (string.IsNullOrEmpty(name))
                return -1;
            for (int shape = 0; shape < names.Length; shape++)
            {
                if (names[shape] == name)
                    return shape;
            }
            return -1;
        }

        /// <summary>The deltas of one shape, one per point.</summary>
        public ReadOnlySpan<Vector3> Deltas(int shape)
        {
            if (shape < 0 || shape >= names.Length)
                throw new ArgumentOutOfRangeException(nameof(shape));
            return new ReadOnlySpan<Vector3>(deltas, shape * pointCount, pointCount);
        }

        /// <summary>The longest delta of any shape: what a host pads its bounds by per unit of weight.</summary>
        public float Largest
        {
            get
            {
                float result = 0f;
                foreach (float value in largest)
                    result = Mathf.Max(result, value);
                return result;
            }
        }
    }
}
