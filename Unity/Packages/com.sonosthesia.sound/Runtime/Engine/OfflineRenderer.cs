// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Renders an event list offline, as a host would: before each host block, the events whose
    /// time falls before the block's end are queued, then the block is rendered by the
    /// Burst-compiled engine. The mono forms return the mid signal, (left + right) / 2, which with
    /// centred notes and no effects is each channel exactly. <c>limiter</c> turns on the output
    /// limiter, as the generator always does (phase 3, M10). After each host block the engine's
    /// voice events are taken, as the host does, into <c>voiceEvents</c> when one is given
    /// (phase 4, M6).
    /// </summary>
    public static unsafe class OfflineRenderer
    {
        public static float[] Render(IEnumerable<SynthEvent> events, int frames, int hostBlock = 256,
            float sampleRate = 48000f, uint seed = 1, bool limiter = false, List<VoiceEvent> voiceEvents = null)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(sampleRate, seed);
            synth->limiterOn = limiter;
            try
            {
                var output = new float[frames];
                fixed (float* p = output) Render(synth, events, p, frames, hostBlock, voiceEvents);
                return output;
            }
            finally
            {
                SubtractiveSynth.Destroy(synth);
            }
        }

        /// <summary>Renders both channels.</summary>
        public static (float[] left, float[] right) RenderStereo(IEnumerable<SynthEvent> events, int frames, int hostBlock = 256,
            float sampleRate = 48000f, uint seed = 1, bool limiter = false, List<VoiceEvent> voiceEvents = null)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(sampleRate, seed);
            synth->limiterOn = limiter;
            try
            {
                var left = new float[frames];
                var right = new float[frames];
                fixed (float* l = left)
                fixed (float* r = right)
                    RenderStereo(synth, events, l, r, frames, hostBlock, voiceEvents);
                return (left, right);
            }
            finally
            {
                SubtractiveSynth.Destroy(synth);
            }
        }

        /// <summary>Renders both channels with a synthesizer the caller owns, from its current frame.</summary>
        public static void RenderStereo(SubtractiveSynth* synth, IEnumerable<SynthEvent> events, float* left, float* right, int frames, int hostBlock,
            List<VoiceEvent> voiceEvents = null)
        {
            Render(synth, (l, r, n) => SubtractiveSynthBurst.RenderStereo(synth, l, r, n), events, left, right, frames, hostBlock, voiceEvents);
        }

        /// <summary>Takes the engine's complete voice events, as the host does after each block, into <paramref name="list"/> (or nowhere).</summary>
        public static void TakeVoiceEvents<T>(T* engine, List<VoiceEvent> list) where T : unmanaged, IRenderedEngine
        {
            VoiceEventSink* sink = engine->VoiceEvents;
            int ready = sink->SortReady(engine->Frame);
            if (list != null)
                for (int i = 0; i < ready; i++) list.Add((*sink)[i]);
            sink->Consume(ready);
        }

        /// <summary>Renders <paramref name="frames"/> with an engine's Burst-compiled block; <c>right</c> is null for a mono one.</summary>
        delegate void RenderBlock(float* left, float* right, int frames);

        /// <summary>The host's loop, the same for every engine: queue what falls in the block, render it, take its voice events.</summary>
        static void Render<T>(T* engine, RenderBlock render, IEnumerable<SynthEvent> events, float* left, float* right, int frames,
            int hostBlock, List<VoiceEvent> voiceEvents) where T : unmanaged, IRenderedEngine
        {
            if (hostBlock <= 0) throw new ArgumentOutOfRangeException(nameof(hostBlock));
            SynthEvent[] sorted = events.OrderBy(e => e.time).ToArray();
            int next = 0;
            for (int offset = 0; offset < frames; offset += hostBlock)
            {
                int n = Math.Min(hostBlock, frames - offset);
                long end = engine->Frame + n;
                while (next < sorted.Length && sorted[next].time < end) engine->Enqueue(sorted[next++]);
                render(left + offset, right == null ? null : right + offset, n);
                TakeVoiceEvents(engine, voiceEvents);
            }
        }

        /// <summary>Renders the scraped resonator (phase 4, M12), both channels, as a host would.</summary>
        public static (float[] left, float[] right) RenderResonator(IEnumerable<SynthEvent> events, int frames, int hostBlock = 256,
            float sampleRate = 48000f, uint seed = 1, bool limiter = false, List<VoiceEvent> voiceEvents = null)
        {
            ScrapedResonator* resonator = ScrapedResonator.Create(sampleRate, seed);
            resonator->limiterOn = limiter;
            try
            {
                var left = new float[frames];
                var right = new float[frames];
                fixed (float* l = left)
                fixed (float* r = right)
                    RenderStereo(resonator, events, l, r, frames, hostBlock, voiceEvents);
                return (left, right);
            }
            finally
            {
                ScrapedResonator.Destroy(resonator);
            }
        }

        /// <summary>Renders both channels with a resonator the caller owns, from its current frame.</summary>
        public static void RenderStereo(ScrapedResonator* resonator, IEnumerable<SynthEvent> events, float* left, float* right, int frames, int hostBlock,
            List<VoiceEvent> voiceEvents = null)
        {
            Render(resonator, (l, r, n) => ScrapedResonatorBurst.RenderStereo(resonator, l, r, n), events, left, right, frames, hostBlock, voiceEvents);
        }

        /// <summary>
        /// Renders the wavetable synthesizer (phase 5, M6), both channels, as a host would.
        /// <paramref name="bank"/> holds up to <see cref="WavetableParameters.TableSlots"/>
        /// descriptors whose samples the caller owns; <paramref name="setup"/> runs on the new
        /// instance before rendering (initial parameter values).
        /// </summary>
        public static (float[] left, float[] right) RenderWavetable(IEnumerable<SynthEvent> events, int frames, WavetableDescriptor[] bank,
            int hostBlock = 256, float sampleRate = 48000f, uint seed = 1, bool limiter = false, List<VoiceEvent> voiceEvents = null,
            Action<IntPtr> setup = null)
        {
            WavetableSynth* synth = WavetableSynth.Create(sampleRate, seed);
            synth->limiterOn = limiter;
            var slots = (WavetableDescriptor*)Unity.Collections.LowLevel.Unsafe.UnsafeUtility.Malloc(
                sizeof(WavetableDescriptor) * WavetableParameters.TableSlots, 16, Unity.Collections.Allocator.Persistent);
            try
            {
                for (int i = 0; i < WavetableParameters.TableSlots; i++)
                    slots[i] = bank != null && i < bank.Length ? bank[i] : default;
                synth->SetBank(slots);
                setup?.Invoke((IntPtr)synth);
                var left = new float[frames];
                var right = new float[frames];
                fixed (float* l = left)
                fixed (float* r = right)
                    RenderStereo(synth, events, l, r, frames, hostBlock, voiceEvents);
                return (left, right);
            }
            finally
            {
                WavetableSynth.Destroy(synth);
                Unity.Collections.LowLevel.Unsafe.UnsafeUtility.Free(slots, Unity.Collections.Allocator.Persistent);
            }
        }

        /// <summary>Renders both channels with a wavetable synthesizer the caller owns, from its current frame.</summary>
        public static void RenderStereo(WavetableSynth* synth, IEnumerable<SynthEvent> events, float* left, float* right, int frames, int hostBlock,
            List<VoiceEvent> voiceEvents = null)
        {
            Render(synth, (l, r, n) => WavetableSynthBurst.RenderStereo(synth, l, r, n), events, left, right, frames, hostBlock, voiceEvents);
        }

        /// <summary>Renders both channels with a semi-modular instrument the caller owns, from its current frame (phase 8, M15).</summary>
        public static void RenderStereo(SemiModularSynth* synth, IEnumerable<SynthEvent> events, float* left, float* right, int frames, int hostBlock,
            List<VoiceEvent> voiceEvents = null)
        {
            Render(synth, (l, r, n) => SemiModularSynthBurst.RenderStereo(synth, l, r, n), events, left, right, frames, hostBlock, voiceEvents);
        }

        /// <summary>Renders the mid signal into <paramref name="output"/> with a synthesizer the caller owns, from its current frame.</summary>
        public static void Render(SubtractiveSynth* synth, IEnumerable<SynthEvent> events, float* output, int frames, int hostBlock,
            List<VoiceEvent> voiceEvents = null)
        {
            Render(synth, (l, r, n) => SubtractiveSynthBurst.Render(synth, l, n), events, output, null, frames, hostBlock, voiceEvents);
        }
    }
}
