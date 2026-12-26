// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4 plan §5.3, M5), out of PatchRenderer.cs, on the pattern of SemiModularPlayer.cs.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>A wavetable synth with a patch on it, offline and as its generator would start it, the limiter on.</summary>
    public sealed unsafe class WavetablePlayer : IDisposable
    {
        public readonly WavetableSynth* synth;
        readonly List<WavetableAsset> _tables = new List<WavetableAsset>();
        readonly WavetableDescriptor* _slots;

        public WavetablePlayer(SynthPatch patch, WavetableSet set, uint seed = PatchRenderer.Seed)
        {
            float[] values = patch.ResolveWavetable(set, out _, out _);
            int count = set != null ? Math.Min(set.Count, WavetableParameters.TableSlots) : 0;
            _slots = (WavetableDescriptor*)UnsafeUtility.Malloc(sizeof(WavetableDescriptor) * WavetableParameters.TableSlots, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(_slots, sizeof(WavetableDescriptor) * WavetableParameters.TableSlots);
            for (int i = 0; i < count; i++)
                if (set.tables[i] != null && WavetableStore.Acquire(set.tables[i], out WavetableDescriptor d))
                {
                    _slots[i] = d;
                    _tables.Add(set.tables[i]);
                }
            synth = WavetableSynth.Create(PatchRenderer.SampleRate, seed);
            synth->limiterOn = true;
            synth->SetBank(_slots);
            for (int p = 0; p < WavetableParameters.Count; p++) synth->Initialise((WavetableParam)p, values[p]);
        }

        /// <summary>Plays on from where it is. The events' times are frames of the synth.</summary>
        public void Render(IEnumerable<SynthEvent> events, float[] left, float[] right)
        {
            fixed (float* l = left, r = right) OfflineRenderer.RenderStereo(synth, events, l, r, left.Length, PatchRenderer.HostBlock);
        }

        public void Dispose()
        {
            WavetableSynth.Destroy(synth);
            UnsafeUtility.Free(_slots, Allocator.Persistent);
            foreach (WavetableAsset a in _tables) WavetableStore.Release(a);
        }
    }
}
