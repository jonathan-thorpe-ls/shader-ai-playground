// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.10, M11).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>A patch rendered on a phrase: both channels, the frames the limiter turned down, and the descriptors.</summary>
    public sealed class PatchRender
    {
        public string phrase;
        public float[] left, right;
        public long limitedFrames;
        public SoundDescription description;
    }

    /// <summary>
    /// Renders a patch of any of the four instruments offline on a phrase (phase 5, M11), as its
    /// generator would start it: the patch's values as initial values, the limiter on, seed 1,
    /// blocks of 256 frames at 48 kHz. Used by the bounce and the factory patch tests.
    /// </summary>
    public static unsafe class PatchRenderer
    {
        public const int SampleRate = StandardPhrases.Sr;
        public const int HostBlock = 256;
        public const uint Seed = 1;

        /// <summary>The wavetable synth on <paramref name="phrase"/>; for a macro sweep, the macro's parameter moves.</summary>
        public static PatchRender Wavetable(SynthPatch patch, WavetableSet set, Phrase phrase)
        {
            int macroParameter = phrase.macro >= 0 ? (int)WavetableParam.Macro1 + phrase.macro : -1;
            return Wavetable(patch, set, phrase.name, phrase.Events(macroParameter), phrase.frames, phrase.notes);
        }

        /// <summary>The wavetable synth on any events.</summary>
        public static PatchRender Wavetable(SynthPatch patch, WavetableSet set, string phraseName, List<SynthEvent> events, int frames, IReadOnlyList<PhraseNote> notes)
        {
            float[] values = patch.ResolveWavetable(set, out _, out _);
            int count = set != null ? Math.Min(set.Count, WavetableParameters.TableSlots) : 0;
            var acquired = new List<WavetableAsset>();
            var slots = (WavetableDescriptor*)UnsafeUtility.Malloc(sizeof(WavetableDescriptor) * WavetableParameters.TableSlots, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(slots, sizeof(WavetableDescriptor) * WavetableParameters.TableSlots);
            WavetableSynth* synth = WavetableSynth.Create(SampleRate, Seed);
            try
            {
                for (int i = 0; i < count; i++)
                    if (set.tables[i] != null && WavetableStore.Acquire(set.tables[i], out WavetableDescriptor d))
                    {
                        slots[i] = d;
                        acquired.Add(set.tables[i]);
                    }
                synth->limiterOn = true;
                synth->SetBank(slots);
                for (int p = 0; p < WavetableParameters.Count; p++) synth->Initialise((WavetableParam)p, values[p]);
                var left = new float[frames];
                var right = new float[frames];
                fixed (float* l = left)
                fixed (float* r = right)
                    OfflineRenderer.RenderStereo(synth, events, l, r, frames, HostBlock);
                return Finish(phraseName, left, right, synth->LimitedFrames, notes);
            }
            finally
            {
                WavetableSynth.Destroy(synth);
                UnsafeUtility.Free(slots, Allocator.Persistent);
                foreach (WavetableAsset a in acquired) WavetableStore.Release(a);
            }
        }

        /// <summary>The semi-modular instrument on <paramref name="phrase"/> (phase 8, M15); for a macro sweep, the macro moves.</summary>
        public static PatchRender SemiModular(SynthPatch patch, WavetableSet tables, SampleSet samples, Phrase phrase) =>
            SemiModular(patch, tables, samples, phrase.name, phrase.Events(phrase.macro >= 0 ? SemiModularParameters.Macro1 + phrase.macro : -1), phrase.frames, phrase.notes);

        /// <summary>The semi-modular instrument on any events.</summary>
        public static PatchRender SemiModular(SynthPatch patch, WavetableSet tables, SampleSet samples, string phraseName, List<SynthEvent> events, int frames, IReadOnlyList<PhraseNote> notes)
        {
            using var player = new SemiModularPlayer(patch, tables, samples);
            var left = new float[frames];
            var right = new float[frames];
            player.Render(events, left, right);
            return Finish(phraseName, left, right, player.synth->LimitedFrames, notes);
        }

        /// <summary>The subtractive synth on <paramref name="phrase"/>.</summary>
        public static PatchRender Subtractive(SynthPatch patch, Phrase phrase)
        {
            float[] values = patch.Resolve();
            SubtractiveSynth* synth = SubtractiveSynth.Create(SampleRate, Seed);
            try
            {
                synth->limiterOn = true;
                for (int p = 0; p < SubtractiveParameters.Count; p++) synth->Initialise((SubtractiveParam)p, values[p]);
                var left = new float[phrase.frames];
                var right = new float[phrase.frames];
                fixed (float* l = left)
                fixed (float* r = right)
                    OfflineRenderer.RenderStereo(synth, phrase.Events(), l, r, phrase.frames, HostBlock);
                return Finish(phrase.name, left, right, synth->LimitedFrames, phrase.notes);
            }
            finally
            {
                SubtractiveSynth.Destroy(synth);
            }
        }

        /// <summary>The scraped resonator on one of its phrases.</summary>
        public static PatchRender Resonator(SynthPatch patch, ResonatorPhrase phrase)
        {
            float[] values = patch.ResolveResonator();
            ScrapedResonator* resonator = ScrapedResonator.Create(SampleRate, Seed);
            try
            {
                resonator->limiterOn = true;
                for (int p = 0; p < ResonatorParameters.Count; p++) resonator->Initialise((ResonatorParam)p, values[p]);
                var left = new float[phrase.frames];
                var right = new float[phrase.frames];
                fixed (float* l = left)
                fixed (float* r = right)
                    OfflineRenderer.RenderStereo(resonator, phrase.events, l, r, phrase.frames, HostBlock);
                return Finish(phrase.name, left, right, resonator->LimitedFrames, new[] { phrase.held });
            }
            finally
            {
                ScrapedResonator.Destroy(resonator);
            }
        }

        static PatchRender Finish(string phrase, float[] left, float[] right, long limited, IReadOnlyList<PhraseNote> notes) => new PatchRender
        {
            phrase = phrase,
            left = left,
            right = right,
            limitedFrames = limited,
            description = SoundDescriptors.Describe(left, right, notes, SampleRate, limited),
        };
    }
}
