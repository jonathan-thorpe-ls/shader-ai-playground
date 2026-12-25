// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M9).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Samples in native memory, as an instrument holds them, for the tests. Dispose it.</summary>
    public sealed unsafe class SampleTestBank : IDisposable
    {
        public const int Rate = 48000;
        /// <summary>A cycle of 184 frames, near middle C, so that a loop of whole cycles has no seam.</summary>
        public const int Cycle = 184;
        public const float RootHz = Rate / (float)Cycle;
        /// <summary>The slots of <see cref="Usual"/>.</summary>
        public const int Sine = 0, Rich = 1, Bright = 2;

        readonly List<NativeFloats> _memory = new List<NativeFloats>();
        public SampleDescriptor* Slots { get; private set; }
        public int Count { get; }

        public SampleTestBank(params SampleData[] samples)
        {
            Count = samples.Length;
            Slots = (SampleDescriptor*)UnsafeUtility.Malloc(sizeof(SampleDescriptor) * Math.Max(1, Count), 16, Allocator.Persistent);
            for (int i = 0; i < Count; i++)
            {
                SampleData s = samples[i];
                var memory = new NativeFloats(s.samples.Length);
                for (int k = 0; k < s.samples.Length; k++) memory.Pointer[k] = s.samples[k];
                _memory.Add(memory);
                Slots[i] = new SampleDescriptor { samples = memory.Pointer, frames = s.frames, loopStart = s.loopStart, sampleRate = s.sampleRate, rootHz = s.rootHz };
            }
        }

        /// <summary>Harmonics of the root with amplitudes, over whole cycles.</summary>
        public static float[] Tone(int cycles, Func<int, double> amplitude)
        {
            var cycle = new double[Cycle];
            for (int h = 1; h < Cycle / 2; h++)
            {
                double a = amplitude(h);
                if (a == 0) continue;
                for (int i = 0; i < Cycle; i++) cycle[i] += a * Math.Sin(2 * Math.PI * h * i / Cycle);
            }
            var x = new float[cycles * Cycle];
            for (int i = 0; i < x.Length; i++) x[i] = (float)cycle[i % Cycle];
            return x;
        }

        public static SampleData Looped(float[] x) => SampleBuilder.Build(x, Rate, RootHz, 20 * Cycle, x.Length);

        /// <summary>A sine, a tone of some harmonics, and one bright to 20 kHz, each looped, two seconds long.</summary>
        public static SampleTestBank Usual() => new SampleTestBank(
            Looped(Tone(520, h => h == 1 ? 1 : 0)),
            Looped(Tone(520, h => h <= 8 ? 0.8 / h : 0)),
            Looped(Tone(520, h => h * RootHz < 20000 ? 0.6 / h : 0)));

        public void Dispose()
        {
            foreach (NativeFloats m in _memory) m.Dispose();
            _memory.Clear();
            if (Slots != null) UnsafeUtility.Free(Slots, Allocator.Persistent);
            Slots = null;
        }
    }
}
