// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M13), on the pattern of WavetableBank.

using System.Collections.Generic;
using System.Threading;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// What an instance of the semi-modular instrument reads and its generator writes, in native
    /// memory: the tables, the samples, and the shapes that envelope events name. A table's or a
    /// sample's place is written once, before it is first chosen. A shape's cell is written again only
    /// when the audio thread has copied the shapes before it (<see cref="taken"/>). Reference
    /// counted: the generator and the instance's control part each hold one.
    /// </summary>
    unsafe struct SemiModularBank
    {
        public const int ShapeCells = 32;

        public WavetableDescriptor* tables;
        public SampleDescriptor* samples;
        /// <summary>The cells, and after them the eight shapes the instance starts with.</summary>
        public EnvelopeShape* shapes;
        /// <summary>The shapes the audio thread has copied; it alone writes this.</summary>
        public long taken;
        int _references;

        public int References => Volatile.Read(ref _references);

        static T* Cleared<T>(int count) where T : unmanaged
        {
            long bytes = (long)sizeof(T) * count;
            var p = (T*)UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(p, bytes);
            return p;
        }

        public static SemiModularBank* Create()
        {
            SemiModularBank* bank = Cleared<SemiModularBank>(1);
            bank->tables = Cleared<WavetableDescriptor>(ModuleCatalogue.TableSlots);
            bank->samples = Cleared<SampleDescriptor>(ModuleCatalogue.TableSlots);
            bank->shapes = Cleared<EnvelopeShape>(ShapeCells + SemiModularParameters.Envelopes);
            bank->_references = 1;
            return bank;
        }

        public static void AddRef(SemiModularBank* bank) => Interlocked.Increment(ref bank->_references);

        /// <summary>Drops a reference; the last one frees the bank (not what its tables and samples point to).</summary>
        public static void Release(SemiModularBank* bank)
        {
            if (bank == null || Interlocked.Decrement(ref bank->_references) > 0) return;
            UnsafeUtility.Free(bank->tables, Allocator.Persistent);
            UnsafeUtility.Free(bank->samples, Allocator.Persistent);
            UnsafeUtility.Free(bank->shapes, Allocator.Persistent);
            UnsafeUtility.Free(bank, Allocator.Persistent);
        }
    }

    /// <summary>
    /// A bank with the assets written into it. A generator that is done with one hands it over
    /// (<see cref="Retire"/>); the assets' copies are released once the instance has let go too.
    /// Main thread only.
    /// </summary>
    [NoAutoStaticsCleanup]
    sealed unsafe class SemiModularBankHold
    {
        public readonly SemiModularBank* bank = SemiModularBank.Create();
        readonly WavetableAsset[] _tables = new WavetableAsset[ModuleCatalogue.TableSlots];
        readonly SampleAsset[] _samples = new SampleAsset[ModuleCatalogue.TableSlots];
        /// <summary>The shapes written, and of those the ones given up as lost.</summary>
        long _sent, _lost;

        static readonly List<SemiModularBankHold> Retired = new List<SemiModularBankHold>();
#if UNITY_EDITOR
        static bool _hooked;
#endif

        /// <summary>Banks whose generator is done with them and whose instance is not.</summary>
        public static int RetiredCount
        {
            get
            {
                Settle();
                return Retired.Count;
            }
        }

        /// <summary>Table <paramref name="index"/> of a set, written into its place unless it is there. False when the set has none.</summary>
        public bool EnsureTable(WavetableSet set, int index)
        {
            if ((uint)index >= ModuleCatalogue.TableSlots || set == null || index >= set.Count) return false;
            if (_tables[index] != null) return true;
            if (!WavetableStore.Acquire(set.tables[index], out WavetableDescriptor d)) return false;
            bank->tables[index] = d;
            _tables[index] = set.tables[index];
            return true;
        }

        /// <summary>As <see cref="EnsureTable"/>, for a sample.</summary>
        public bool EnsureSample(SampleSet set, int index)
        {
            if ((uint)index >= ModuleCatalogue.TableSlots || set == null || index >= set.Count) return false;
            if (_samples[index] != null) return true;
            if (!SampleStore.Acquire(set.samples[index], out SampleDescriptor d)) return false;
            bank->samples[index] = d;
            _samples[index] = set.samples[index];
            return true;
        }

        /// <summary>Writes a shape into a free cell for an event to name; -1 when the audio thread has yet to copy those before.</summary>
        public int Write(in EnvelopeShape shape)
        {
            if (_sent - _lost - Volatile.Read(ref bank->taken) >= SemiModularBank.ShapeCells) return -1;
            var cell = (int)(_sent++ % SemiModularBank.ShapeCells);
            bank->shapes[cell] = shape;
            return cell;
        }

        /// <summary>No shape has been copied for so long that the events were lost: the cells are free again.</summary>
        public void GiveUpWaiting() => _lost = _sent - Volatile.Read(ref bank->taken);

        public void Retire()
        {
            Hook();
            Retired.Add(this);
            Settle();
        }

        /// <summary>Releases what the retired banks hold whose instance has let go. Allocates nothing.</summary>
        public static void Settle()
        {
            for (int i = Retired.Count - 1; i >= 0; i--)
            {
                SemiModularBankHold h = Retired[i];
                if (h.bank->References > 1) continue;
                Retired.RemoveAt(i);
                foreach (WavetableAsset a in h._tables)
                    if (a != null) WavetableStore.Release(a);
                foreach (SampleAsset a in h._samples)
                    if (a != null) SampleStore.Release(a);
                SemiModularBank.Release(h.bank);
            }
        }

        static void Hook()
        {
#if UNITY_EDITOR
            if (_hooked) return;
            _hooked = true;
            // The instances are disposed with the domain; the banks themselves are small and left to them.
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Retired.Clear;
            UnityEditor.EditorApplication.update += Settle;
#endif
        }
    }
}
