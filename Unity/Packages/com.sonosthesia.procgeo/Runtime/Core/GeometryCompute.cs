using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// What every stage that dispatches compute shaders needs. A stage that uses one or two kernels
    /// takes <see cref="ComputeKernelReference"/>; one that uses many loads the shader here and keeps
    /// the kernel indices.
    /// </summary>
    public static class GeometryCompute
    {
        /// <summary>The threads of a group in every procgeo kernel.</summary>
        public const int GroupSize = 64;

        /// <summary>The groups that cover <paramref name="count"/> elements.</summary>
        public static int Groups(int count) => (count + GroupSize - 1) / GroupSize;

        /// <summary>The shader given, or the one in Resources at <paramref name="path"/>; throws if there is none.</summary>
        public static ComputeShader Load(ComputeShader shader, string path)
        {
            if (shader == null) shader = Resources.Load<ComputeShader>(path);
            return shader != null ? shader : throw new InvalidOperationException($"{path}.compute was not found.");
        }
    }
}
