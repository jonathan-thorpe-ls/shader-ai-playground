// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.7, M15), on the pattern of PatchRenderer.cs.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>
    /// A semi-modular instrument with a patch on it, offline and as its generator would start it: the
    /// patch's values and envelopes, the tables and samples of the sets, the limiter on. For the
    /// bounce, the checks of the factory patches and what they cost.
    /// </summary>
    public sealed unsafe class SemiModularPlayer : IDisposable
    {
        public readonly SemiModularSynth* synth;
        public readonly float[] values;
        public readonly EnvelopeShape[] envelopes;
        /// <summary>Entries of the patch that nothing has, and the first table or sample that is in no set.</summary>
        public readonly int unknown;
        public readonly string missing;

        readonly List<WavetableAsset> _tables = new List<WavetableAsset>();
        readonly List<SampleAsset> _samples = new List<SampleAsset>();
        readonly WavetableDescriptor* _tableSlots;
        readonly SampleDescriptor* _sampleSlots;

        public SemiModularPlayer(SynthPatch patch, WavetableSet tables, SampleSet samples, uint seed = PatchRenderer.Seed)
        {
            values = SemiModularPatches.Resolve(patch, tables, samples, out _, out unknown, out missing);
            envelopes = SemiModularPatches.ResolveEnvelopes(patch);
            int tableCount = tables != null ? Math.Min(tables.Count, ModuleCatalogue.TableSlots) : 0;
            int sampleCount = samples != null ? Math.Min(samples.Count, ModuleCatalogue.SampleSlots) : 0;
            _tableSlots = New<WavetableDescriptor>(Math.Max(1, tableCount));
            _sampleSlots = New<SampleDescriptor>(Math.Max(1, sampleCount));
            // As the generator does: only what the patch names is loaded.
            for (int p = 0; p < SemiModularParameters.LevelA; p++)
            {
                CellContent content = SemiModularPatches.ContentOf(p, SemiModularPatches.ModuleIn(values, SemiModularParameters.SlotOf(p)));
                int index = (int)values[p];
                if (content == CellContent.Table && index < tableCount && _tableSlots[index].IsEmpty && WavetableStore.Acquire(tables.tables[index], out _tableSlots[index]))
                    _tables.Add(tables.tables[index]);
                if (content == CellContent.Sample && index < sampleCount && _sampleSlots[index].IsEmpty && SampleStore.Acquire(samples.samples[index], out _sampleSlots[index]))
                    _samples.Add(samples.samples[index]);
            }
            synth = SemiModularSynth.Create(PatchRenderer.SampleRate, seed);
            synth->limiterOn = true;
            synth->SetBank(_tableSlots, tableCount);
            synth->SetSamples(_sampleSlots, sampleCount);
            for (int p = 0; p < SemiModularParameters.Count; p++) synth->Initialise(p, values[p]);
            for (int k = 0; k < envelopes.Length; k++) synth->InitialiseShape(k, envelopes[k]);
        }

        static T* New<T>(int count) where T : unmanaged
        {
            var p = (T*)UnsafeUtility.Malloc((long)sizeof(T) * count, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(p, (long)sizeof(T) * count);
            return p;
        }

        /// <summary>Plays on from where it is. The events' times are frames of the instrument.</summary>
        public void Render(IEnumerable<SynthEvent> events, float[] left, float[] right)
        {
            fixed (float* l = left, r = right) OfflineRenderer.RenderStereo(synth, events, l, r, left.Length, PatchRenderer.HostBlock);
        }

        public void Dispose()
        {
            SemiModularSynth.Destroy(synth);
            foreach (WavetableAsset a in _tables) WavetableStore.Release(a);
            foreach (SampleAsset a in _samples) SampleStore.Release(a);
            UnsafeUtility.Free(_tableSlots, Allocator.Persistent);
            UnsafeUtility.Free(_sampleSlots, Allocator.Persistent);
        }
    }
}
