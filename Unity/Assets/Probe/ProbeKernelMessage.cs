// SPDX-License-Identifier: MIT

using System;
using Sonosthesia.Sound.Probe.Kernels;

namespace Sonosthesia.Sound.Probe
{
    /// <summary>
    /// Runs a comparison kernel inside <c>Process</c>, into the scratch buffer, after the sine (M6 live
    /// run). <see cref="native"/> non-zero calls the C++ kernel at that address; otherwise the C# kernel
    /// <see cref="kernel"/> runs. A null <see cref="state"/> stops it. The sender owns the state and must
    /// stop the kernel, and let a block pass, before freeing it.
    /// </summary>
    public unsafe struct ProbeKernelMessage
    {
        public KernelId kernel;
        public IntPtr native;
        public void* state;
        public float* input;
    }
}
