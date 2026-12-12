// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Renders an event list offline, as a host would: before each host block, the events whose
    /// time falls before the block's end are queued, then the block is rendered by the
    /// Burst-compiled engine.
    /// </summary>
    public static unsafe class OfflineRenderer
    {
        public static float[] Render(IEnumerable<SynthEvent> events, int frames, int hostBlock = 256,
            float sampleRate = 48000f, uint seed = 1)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(sampleRate, seed);
            try
            {
                var output = new float[frames];
                fixed (float* p = output) Render(synth, events, p, frames, hostBlock);
                return output;
            }
            finally
            {
                SubtractiveSynth.Destroy(synth);
            }
        }

        /// <summary>Renders into <paramref name="output"/> with a synthesizer the caller owns, from its current frame.</summary>
        public static void Render(SubtractiveSynth* synth, IEnumerable<SynthEvent> events, float* output, int frames, int hostBlock)
        {
            if (hostBlock <= 0) throw new ArgumentOutOfRangeException(nameof(hostBlock));
            SynthEvent[] sorted = events.OrderBy(e => e.time).ToArray();
            int next = 0;
            for (int offset = 0; offset < frames; offset += hostBlock)
            {
                int n = Math.Min(hostBlock, frames - offset);
                long end = synth->Frame + n;
                while (next < sorted.Length && sorted[next].time < end) synth->Enqueue(sorted[next++]);
                SubtractiveSynthBurst.Render(synth, output + offset, n);
            }
        }
    }
}
