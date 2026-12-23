using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A compute kernel in a Resources shader, loaded on first use and cached.
    /// </summary>
    public sealed class ComputeKernelReference
    {
        private readonly string _resourcePath;
        private readonly string _kernelName;
        private ComputeShader _shader;
        private int _kernel = -1;

        public ComputeKernelReference(string resourcePath, string kernelName)
        {
            _resourcePath = resourcePath;
            _kernelName = kernelName;
        }

        public ComputeShader Shader
        {
            get
            {
                if (_shader == null)
                {
                    _shader = GeometryCompute.Load(null, _resourcePath);
                    _kernel = _shader.FindKernel(_kernelName);
                }
                return _shader;
            }
        }

        public int Kernel
        {
            get
            {
                if (_shader == null)
                    _ = Shader;
                return _kernel;
            }
        }
    }
}
