// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Sonosthesia.Sound.Probe.Kernels;
using Unity.Burst;
using Unity.PerformanceTesting;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Probe.Tests
{
    /// <summary>
    /// POC 0 milestone M6: Burst C# against C++ on the comparison kernels. Each test logs lines
    /// starting "M6". Native tests are ignored when the DLLs have not been built (Native/build.bat).
    /// </summary>
    public unsafe class KernelTests
    {
        const int Frames = 256;
        const int BlocksPerTenSeconds = 48000 * 10 / Frames; // 1875
        const int BlocksPerSecond = 48000 / Frames + 1;      // 188

        public static string[] Libraries => new[]
            { "SoundProbeNative", "SoundProbeNativeFast", "SoundProbeNativeClang", "SoundProbeNativeClangFast" };

        static KernelId[] AllKernels => new[]
            { KernelId.K0, KernelId.K1Scalar, KernelId.K1Vector, KernelId.K2Scalar, KernelId.K2Vector, KernelId.K3Scalar, KernelId.K3Vector };

        public static string LibraryPath(string name) =>
            Path.Combine(Application.dataPath, "Plugins", "x86_64", name + ".dll");

        public static List<NativeKernelLibrary> LoadLibraries()
        {
            var missing = Libraries.Where(n => !File.Exists(LibraryPath(n))).ToArray();
            if (missing.Length > 0)
                Assert.Ignore($"native comparison DLLs not built ({string.Join(", ", missing)}); run Native/build.bat");
            return Libraries.Select(n => new NativeKernelLibrary(LibraryPath(n))).ToList();
        }

        static int Voices(KernelId kernel) => kernel switch
        {
            KernelId.K1Scalar or KernelId.K1Vector => K1State.Voices,
            KernelId.K2Scalar or KernelId.K2Vector => K2State.Voices,
            _ => 1,
        };

        /// <summary>A fresh state for a kernel: primitives for the C# scalar kernels, the shared SoA layout otherwise.</summary>
        sealed class KernelState : IDisposable
        {
            readonly KernelId _kernel;
            readonly bool _primitives;
            public readonly void* state;

            public KernelState(KernelId kernel, bool csharp)
            {
                _kernel = kernel;
                _primitives = csharp && (kernel == KernelId.K1Scalar || kernel == KernelId.K2Scalar);
                state = kernel switch
                {
                    KernelId.K1Scalar or KernelId.K1Vector => _primitives ? KernelSetup.CreateK1Voices() : (void*)KernelSetup.CreateK1State(),
                    KernelId.K2Scalar or KernelId.K2Vector => _primitives ? KernelSetup.CreateK2Voices() : (void*)KernelSetup.CreateK2State(),
                    KernelId.K3Scalar or KernelId.K3Vector => KernelSetup.CreateK3State(),
                    _ => null,
                };
            }

            public void Dispose()
            {
                switch (_kernel)
                {
                    case KernelId.K1Scalar when _primitives: KernelSetup.FreeK1Voices((K1Voices*)state); break;
                    case KernelId.K2Scalar when _primitives: KernelSetup.FreeK2Voices((K2Voices*)state); break;
                    case KernelId.K3Scalar or KernelId.K3Vector: KernelSetup.FreeK3State((K3State*)state); break;
                    default: KernelSetup.Free(state); break;
                }
            }
        }

        /// <summary>A way to run a kernel: Burst Strict, Burst Fast, or one of the native libraries.</summary>
        readonly struct Variant
        {
            public readonly string name;
            public readonly int burst; // 1 strict, 2 fast, 0 native
            public readonly NativeKernelLibrary library;

            public Variant(string name, int burst, NativeKernelLibrary library)
            {
                this.name = name;
                this.burst = burst;
                this.library = library;
            }

            public void Render(KernelId kernel, void* state, float* input, float* output, int blocks)
            {
                if (burst == 1) StrictKernels.Render(kernel, state, input, output, Frames, blocks);
                else if (burst == 2) FastKernels.Render(kernel, state, input, output, Frames, blocks);
                else NativeKernels.Render(library.Kernel(kernel), state, input, output, Frames, blocks);
            }
        }

        static List<Variant> Variants(List<NativeKernelLibrary> libraries)
        {
            var list = new List<Variant> { new Variant("Burst Strict", 1, null), new Variant("Burst Fast", 2, null) };
            list.AddRange(libraries.Select(l => new Variant(l.Name, 0, l)));
            return list;
        }

        static float[] RenderSeconds(Variant variant, KernelId kernel, int blocks)
        {
            var result = new float[blocks * Frames];
            float* input = KernelSetup.CreateInput(Frames);
            float* output = (float*)Unity.Collections.LowLevel.Unsafe.UnsafeUtility.Malloc(Frames * 4, 64, Unity.Collections.Allocator.Persistent);
            using (var state = new KernelState(kernel, variant.burst != 0))
            {
                for (int b = 0; b < blocks; b++)
                {
                    variant.Render(kernel, state.state, input, output, 1);
                    for (int i = 0; i < Frames; i++) result[b * Frames + i] = output[i];
                }
            }
            KernelSetup.Free(input);
            KernelSetup.Free(output);
            return result;
        }

        static float MaxDifference(float[] a, float[] b)
        {
            float max = 0;
            for (int i = 0; i < a.Length; i++)
            {
                float d = Mathf.Abs(a[i] - b[i]);
                if (!(d <= max)) max = float.IsNaN(d) ? float.PositiveInfinity : d;
            }
            return max;
        }

        [Test]
        public void NativeAndBurstOutputsAgree()
        {
            List<NativeKernelLibrary> libraries = LoadLibraries();
            try
            {
                var lines = new List<string> { "compilers: " + string.Join("; ", libraries.Select(l => l.Compiler)) };
                var failures = new List<string>();
                foreach (KernelId kernel in AllKernels.Skip(1))
                {
                    float tolerance = kernel is KernelId.K2Scalar or KernelId.K2Vector ? 1e-3f : 1e-5f;
                    float[] reference = RenderSeconds(new Variant("Burst Strict", 1, null), kernel, BlocksPerSecond);
                    float peak = reference.Max(Mathf.Abs);
                    var parts = new List<string>();
                    foreach (Variant variant in Variants(libraries).Skip(1))
                    {
                        float diff = MaxDifference(reference, RenderSeconds(variant, kernel, BlocksPerSecond));
                        parts.Add($"{variant.name} {diff:E2}");
                        bool precise = variant.name == "SoundProbeNative" || variant.name == "SoundProbeNativeClang";
                        if (precise && !(diff <= tolerance)) failures.Add($"{kernel} {variant.name} {diff:E2} > {tolerance:E0}");
                    }
                    lines.Add($"{kernel} (peak {peak:F3}) max |difference| from Burst Strict: {string.Join(", ", parts)}");
                }
                Debug.Log("M6 correctness, 1 s of output: " + string.Join(" | ", lines));
                Assert.That(failures, Is.Empty);
            }
            finally
            {
                foreach (var l in libraries) l.Dispose();
            }
        }

        [Test, Performance, Explicit, Category("SoundPerformance")] // M6
        public void Throughput()
        {
            List<NativeKernelLibrary> libraries = LoadLibraries();
            float* input = KernelSetup.CreateInput(Frames);
            float* output = (float*)Unity.Collections.LowLevel.Unsafe.UnsafeUtility.Malloc(Frames * 4, 64, Unity.Collections.Allocator.Persistent);
            var lines = new List<string>();
            try
            {
                foreach (KernelId kernel in AllKernels)
                {
                    foreach (Variant variant in Variants(libraries))
                    {
                        using var state = new KernelState(kernel, variant.burst != 0);
                        string name = $"{kernel} {variant.name}";
                        var group = new SampleGroup(name, SampleUnit.Millisecond);
                        Variant v = variant;
                        KernelId k = kernel;
                        void* s = state.state;
                        Measure.Method(() => v.Render(k, s, input, output, BlocksPerTenSeconds))
                            .SampleGroup(group).WarmupCount(3).MeasurementCount(20).Run();
                        double[] ms = PerformanceTest.Active.SampleGroups.First(g => g.Name == name).Samples.OrderBy(x => x).ToArray();
                        double Median() => ms[ms.Length / 2];
                        double P99() => Stats.Percentile(ms, 99);
                        double scale = kernel == KernelId.K0
                            ? 1e6 / BlocksPerTenSeconds                 // ns per call
                            : 1e6 / (48000.0 * 10 * Voices(kernel));    // ns per voice per sample
                        lines.Add($"{name}: median {Median() * scale:F3} p99 {P99() * scale:F3} " +
                                  $"{(kernel == KernelId.K0 ? "ns/call" : "ns/voice/sample")} (10 s render median {Median():F2} ms)");
                    }
                }
            }
            finally
            {
                KernelSetup.Free(input);
                KernelSetup.Free(output);
                foreach (var l in libraries) l.Dispose();
            }
            Debug.Log($"M6 throughput [Editor, Burst {(BurstCompiler.IsEnabled ? "on" : "off")}, safety checks off, {Frames}-frame blocks, " +
                      $"20 measurements after 3 warm-ups]: " + string.Join(" | ", lines));
        }

        [Test]
        public void QueryPerformanceCounterMatchesProfilerTimestamp()
        {
            List<NativeKernelLibrary> libraries = LoadLibraries();
            try
            {
                IntPtr qpc = libraries[0].Get("spn_qpc");
                var frequency = Marshal.GetDelegateForFunctionPointer<NativeClock>(libraries[0].Get("spn_qpc_frequency"))();
                long before = ProfilerUnsafeUtility.Timestamp;
                long counter = NativeKernels.ReadClock(qpc);
                long after = ProfilerUnsafeUtility.Timestamp;
                var ratio = ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
                Debug.Log($"M6 clock: profiler timestamp {before}..{after}, QueryPerformanceCounter {counter}, " +
                          $"QPC frequency {frequency} Hz, profiler ns per tick {ratio.Numerator}/{ratio.Denominator}");
                Assert.That(counter, Is.InRange(before, after), "the profiler timestamp is not QueryPerformanceCounter");
            }
            finally
            {
                foreach (var l in libraries) l.Dispose();
            }
        }

        /// <summary>The states and messages of the live run, built outside the iterator (which cannot hold pointers).</summary>
        sealed class LiveK1Setup : IDisposable
        {
            readonly List<NativeKernelLibrary> _libraries;
            readonly List<KernelState> _states = new List<KernelState>();
            readonly float* _input;
            public readonly List<(string name, ProbeKernelMessage message)> modes = new List<(string, ProbeKernelMessage)>();

            public LiveK1Setup()
            {
                _libraries = LoadLibraries();
                NativeKernelLibrary msvc = _libraries[0];
                _input = KernelSetup.CreateInput(Frames);
                modes.Add(("no kernel", default));
                Add("C# K1 scalar (probe Burst settings)", KernelId.K1Scalar, true, IntPtr.Zero);
                Add("C# K1 float4 (probe Burst settings)", KernelId.K1Vector, true, IntPtr.Zero);
                Add("C++ K1 scalar (MSVC /fp:precise)", KernelId.K1Scalar, false, msvc.Kernel(KernelId.K1Scalar));
                Add("C++ K1 SSE (MSVC /fp:precise)", KernelId.K1Vector, false, msvc.Kernel(KernelId.K1Vector));
            }

            void Add(string name, KernelId kernel, bool csharp, IntPtr native)
            {
                var state = new KernelState(kernel, csharp);
                _states.Add(state);
                modes.Add((name, new ProbeKernelMessage { kernel = kernel, native = native, state = state.state, input = _input }));
            }

            public void Dispose()
            {
                foreach (var s in _states) s.Dispose();
                KernelSetup.Free(_input);
                foreach (var l in _libraries) l.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator LiveK1InProbe()
        {
            var setup = new LiveK1Setup();
            var modes = setup.modes;

            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, probe) = ProbeLiveTests.CreateProbe(440f, -12f, 0, 4000, p => p.scratchFrames = 4096);
            yield return ProbeLiveTests.WaitRealtime(0.5f);
            var ranges = new List<(int from, int to)>();
            foreach (var mode in modes)
            {
                var message = mode.message;
                probe.Send(ref message);
                yield return ProbeLiveTests.WaitRealtime(0.2f);
                probe.TryQuery(out ProbeQuery q0);
                int from = ProbeLiveTests.BlocksWritten(q0);
                yield return ProbeLiveTests.WaitRealtime(2f);
                probe.TryQuery(out ProbeQuery q1);
                ranges.Add((from, ProbeLiveTests.BlocksWritten(q1)));
            }
            var off = new ProbeKernelMessage();
            probe.Send(ref off);
            yield return ProbeLiveTests.WaitRealtime(0.2f);
            probe.TryQuery(out ProbeQuery query);
            var (_, blocks) = ProbeLiveTests.ReadCapture(query);
            Object.Destroy(probe.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();
            yield return ProbeLiveTests.WaitRealtime(0.5f);

            setup.Dispose();

            var parts = new List<string>();
            for (int m = 0; m < modes.Count; m++)
            {
                var (from, to) = ranges[m];
                double[] us = blocks.Skip(from).Take(to - from).Select(b => Stats.TicksToMicroseconds(b.endTicks - b.startTicks)).ToArray();
                parts.Add($"{modes[m].name}: {Stats.Summary(us)}");
            }
            Debug.Log($"M6 live K1 (64 voices) in the probe's Process [{ProbeMeasurementTests.Foundation()}, buffer 256], block duration us: {string.Join("; ", parts)}");
        }
    }
}
