// SPDX-License-Identifier: MIT

using System;
using System.Runtime.InteropServices;
using Unity.Burst;

namespace Sonosthesia.Sound.Probe.Kernels
{
    /// <summary>Renders <c>blocks</c> blocks with a C# kernel inlined, Burst FloatMode.Strict, safety checks off.</summary>
    [BurstCompile(FloatMode = FloatMode.Strict, DisableSafetyChecks = true, CompileSynchronously = true)]
    public static unsafe class StrictKernels
    {
        [BurstCompile(FloatMode = FloatMode.Strict, DisableSafetyChecks = true, CompileSynchronously = true)]
        public static void Render(KernelId kernel, void* state, float* input, float* output, int frames, int blocks)
        {
            for (int b = 0; b < blocks; b++) KernelCode.Run(kernel, state, input, output, frames);
        }
    }

    /// <summary>Renders <c>blocks</c> blocks with a C# kernel inlined, Burst FloatMode.Fast, safety checks off.</summary>
    [BurstCompile(FloatMode = FloatMode.Fast, DisableSafetyChecks = true, CompileSynchronously = true)]
    public static unsafe class FastKernels
    {
        [BurstCompile(FloatMode = FloatMode.Fast, DisableSafetyChecks = true, CompileSynchronously = true)]
        public static void Render(KernelId kernel, void* state, float* input, float* output, int frames, int blocks)
        {
            for (int b = 0; b < blocks; b++) KernelCode.Run(kernel, state, input, output, frames);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public unsafe delegate void NativeKernel(void* state, float* input, float* output, int frames);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate long NativeClock();

    /// <summary>Renders <c>blocks</c> blocks by calling a C++ kernel through a function pointer, from Burst.</summary>
    [BurstCompile(DisableSafetyChecks = true, CompileSynchronously = true)]
    public static unsafe class NativeKernels
    {
        [BurstCompile(DisableSafetyChecks = true, CompileSynchronously = true)]
        public static void Render(IntPtr function, void* state, float* input, float* output, int frames, int blocks)
        {
            var kernel = new FunctionPointer<NativeKernel>(function);
            for (int b = 0; b < blocks; b++) kernel.Invoke(state, input, output, frames);
        }

        /// <summary>One call to a native kernel; used by the live probe.</summary>
        public static void Run(IntPtr function, void* state, float* input, float* output, int frames)
        {
            new FunctionPointer<NativeKernel>(function).Invoke(state, input, output, frames);
        }

        [BurstCompile(CompileSynchronously = true)]
        public static long ReadClock(IntPtr function) => new FunctionPointer<NativeClock>(function).Invoke();
    }

    /// <summary>
    /// One of the C++ comparison DLLs, loaded by full path with LoadLibrary so that it can be freed
    /// again (an Editor that loads a plugin through DllImport keeps it locked).
    /// </summary>
    public sealed class NativeKernelLibrary : IDisposable
    {
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryW(string path);

        [DllImport("kernel32", SetLastError = true)]
        static extern bool FreeLibrary(IntPtr module);

        [DllImport("kernel32", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);

        IntPtr _module;

        public string Name { get; }

        public NativeKernelLibrary(string path)
        {
            Name = System.IO.Path.GetFileNameWithoutExtension(path);
            _module = LoadLibraryW(path);
            if (_module == IntPtr.Zero)
                throw new InvalidOperationException($"LoadLibrary failed for {path}: error {Marshal.GetLastWin32Error()}");
        }

        public IntPtr Get(string export)
        {
            IntPtr p = GetProcAddress(_module, export);
            if (p == IntPtr.Zero) throw new InvalidOperationException($"{Name} has no export {export}");
            return p;
        }

        public IntPtr Kernel(KernelId kernel) => Get(kernel switch
        {
            KernelId.K0 => "spn_k0",
            KernelId.K1Scalar => "spn_k1_scalar",
            KernelId.K1Vector => "spn_k1_sse",
            KernelId.K2Scalar => "spn_k2_scalar",
            KernelId.K2Vector => "spn_k2_sse",
            KernelId.K3Scalar => "spn_k3_scalar",
            _ => "spn_k3_sse",
        });

        public string Compiler
        {
            get
            {
                var getter = Marshal.GetDelegateForFunctionPointer<CompilerName>(Get("spn_compiler"));
                return Marshal.PtrToStringAnsi(getter());
            }
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate IntPtr CompilerName();

        public void Dispose()
        {
            if (_module != IntPtr.Zero) FreeLibrary(_module);
            _module = IntPtr.Zero;
        }
    }
}
