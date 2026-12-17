using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Shapes of a geometry (model importer phase 2, M13): for each, one delta per vertex,
    /// what the shape adds to the rest position at weight 1, in the geometry's own space.
    /// Stored dense, shape after shape. An imported model's shape keys are the first use.
    /// </summary>
    public sealed class ShapeSetData
    {
        /// <summary>A delta shorter than this does not count as moving the vertex.</summary>
        public const float MovingThreshold = 1e-7f;

        private readonly Vector3[] _deltas;

        public ShapeSetData(string[] names, Vector3[] deltas, int vertexCount)
        {
            if (names == null) throw new ArgumentNullException(nameof(names));
            if (deltas == null) throw new ArgumentNullException(nameof(deltas));
            if (vertexCount < 0) throw new ArgumentOutOfRangeException(nameof(vertexCount));
            if (deltas.Length != names.Length * vertexCount)
                throw new ArgumentException(
                    $"{names.Length} shape(s) of {vertexCount} vertices need {names.Length * vertexCount} deltas; " +
                    $"there are {deltas.Length}.", nameof(deltas));
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (string name in names)
            {
                if (string.IsNullOrEmpty(name))
                    throw new ArgumentException("A shape has no name.", nameof(names));
                if (!seen.Add(name))
                    throw new ArgumentException($"Two shapes are called '{name}'.", nameof(names));
            }
            Names = (string[])names.Clone();
            _deltas = deltas;
            VertexCount = vertexCount;
            Largest = new float[names.Length];
            Moving = new int[names.Length];
            for (int shape = 0; shape < names.Length; shape++)
            {
                float largest = 0f;
                int moving = 0;
                for (int vertex = 0; vertex < vertexCount; vertex++)
                {
                    Vector3 delta = deltas[shape * vertexCount + vertex];
                    if (!IsFinite(delta))
                        throw new ArgumentException(
                            $"Shape '{names[shape]}' has a delta that is not finite at vertex {vertex}.",
                            nameof(deltas));
                    float length = delta.magnitude;
                    largest = Mathf.Max(largest, length);
                    if (length > MovingThreshold)
                        moving++;
                }
                Largest[shape] = largest;
                Moving[shape] = moving;
            }
        }

        public string[] Names { get; }
        public int Count => Names.Length;
        public int VertexCount { get; }
        /// <summary>The longest delta of each shape.</summary>
        public float[] Largest { get; }
        /// <summary>How many vertices each shape moves.</summary>
        public int[] Moving { get; }
        /// <summary>Every delta, shape after shape.</summary>
        public ReadOnlySpan<Vector3> AllDeltas => _deltas;

        /// <summary>The index of the shape called <paramref name="name"/>, or -1.</summary>
        public int Find(string name)
        {
            if (string.IsNullOrEmpty(name))
                return -1;
            for (int shape = 0; shape < Names.Length; shape++)
            {
                if (string.Equals(Names[shape], name, StringComparison.Ordinal))
                    return shape;
            }
            return -1;
        }

        /// <summary>The deltas of one shape, one per vertex.</summary>
        public ReadOnlySpan<Vector3> Deltas(int shape)
        {
            if ((uint)shape >= (uint)Names.Length)
                throw new ArgumentOutOfRangeException(nameof(shape));
            return new ReadOnlySpan<Vector3>(_deltas, shape * VertexCount, VertexCount);
        }

        /// <summary>The names, for messages: "A, B and C".</summary>
        public string DescribeNames() => Names.Length switch
        {
            0 => "none",
            1 => Names[0],
            _ => string.Join(", ", Names, 0, Names.Length - 1) + " and " + Names[^1]
        };

        /// <summary>
        /// The deltas carried into each vertex's blended rest frame (tangent, normal, binormal),
        /// the frame its rest offset is stored in, so that a shape turns with the skin as
        /// Blender's shape keys do under an armature.
        /// </summary>
        public Vector3[] DeltasInRestFrames(PathSetData paths, SkinBindingData skin)
        {
            if (paths == null) throw new ArgumentNullException(nameof(paths));
            if (skin == null) throw new ArgumentNullException(nameof(skin));
            if (skin.VertexCount != VertexCount)
                throw new ArgumentException(
                    $"The skin binds {skin.VertexCount} vertices; the shapes have {VertexCount}.", nameof(skin));
            Vector3[] result = new Vector3[_deltas.Length];
            for (int vertex = 0; vertex < VertexCount; vertex++)
            {
                SkinBindingData.BlendRestFrame(paths, skin.Indices[vertex], skin.Weights[vertex],
                    out _, out Vector3 t, out Vector3 n, out Vector3 b);
                for (int shape = 0; shape < Names.Length; shape++)
                {
                    int index = shape * VertexCount + vertex;
                    Vector3 delta = _deltas[index];
                    result[index] = new Vector3(Vector3.Dot(delta, t), Vector3.Dot(delta, n), Vector3.Dot(delta, b));
                }
            }
            return result;
        }

        private static bool IsFinite(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
            !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
            !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }
}
