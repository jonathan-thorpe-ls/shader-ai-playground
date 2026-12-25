// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.3, M2).

using System;
using System.Collections.Generic;
using System.Linq;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>Runs an <see cref="EffectChain"/> over arrays, for tests and bounces: the code the host runs, on the calling thread.</summary>
    public static unsafe class EffectRenderer
    {
        /// <param name="setup">Parameters in force from the first sample, in order: a slot's type before its cells.</param>
        /// <param name="events">Parameter events at frames of the render.</param>
        public static (float[] left, float[] right) Render(float[] left, float[] right, IEnumerable<(int parameter, float value)> setup,
            IEnumerable<SynthEvent> events = null, int hostBlock = 256, float sampleRate = 48000f)
        {
            if (left == null || right == null || left.Length != right.Length) throw new ArgumentException("two channels of one length");
            if (hostBlock <= 0) throw new ArgumentOutOfRangeException(nameof(hostBlock));
            var outLeft = (float[])left.Clone();
            var outRight = (float[])right.Clone();
            SynthEvent[] sorted = events == null ? Array.Empty<SynthEvent>() : events.OrderBy(e => e.time).ToArray();
            EffectChain* chain = EffectChain.Create(sampleRate);
            try
            {
                if (setup != null) foreach (var (parameter, value) in setup) chain->Set(parameter, value);
                int next = 0;
                fixed (float* l = outLeft)
                fixed (float* r = outRight)
                    for (int offset = 0; offset < outLeft.Length; offset += hostBlock)
                    {
                        int n = Math.Min(hostBlock, outLeft.Length - offset);
                        while (next < sorted.Length && sorted[next].time < offset + n) chain->Enqueue(sorted[next++]);
                        EffectChainBurst.Process(chain, l + offset, r + offset, n);
                    }
            }
            finally
            {
                EffectChain.Destroy(chain);
            }
            return (outLeft, outRight);
        }
    }
}
