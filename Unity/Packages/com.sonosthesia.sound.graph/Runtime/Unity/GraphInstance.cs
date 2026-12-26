// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.6 and §5.7, M6).

using System;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Graph.Unity
{
    /// <summary>What a graph is to start with: its program, each cell's value, each envelope's shape, and where its tables and samples are.</summary>
    sealed class GraphSetting
    {
        public SoundProgram program;
        public float[] values;
        public EnvelopeShape[] shapes;
        public WavetableSet tables;
        public SampleSet samples;
        /// <summary>The number that events for its cells carry.</summary>
        public int serial;
    }

    /// <summary>An engine with what it reads: its tables, its samples, and the shapes that envelope events name. Main thread only.</summary>
    sealed unsafe class GraphBank
    {
        public const int ShapeCells = 32;

        public readonly GraphEngine* engine;
        readonly WavetableDescriptor* _tables;
        readonly SampleDescriptor* _samples;
        readonly EnvelopeShape* _shapes;
        readonly WavetableAsset[] _tableAssets;
        readonly SampleAsset[] _sampleAssets;
        long _sent, _lost;

        public GraphBank(GraphSetting s, float sampleRate, uint seed)
        {
            string[] tables = s.program.tables, samples = s.program.samples;
            _tableAssets = new WavetableAsset[tables.Length];
            _sampleAssets = new SampleAsset[samples.Length];
            _tables = Cleared<WavetableDescriptor>(tables.Length);
            _samples = Cleared<SampleDescriptor>(samples.Length);
            _shapes = Cleared<EnvelopeShape>(ShapeCells);
            for (int i = 0; i < tables.Length; i++)
            {
                WavetableAsset asset = Find(s.tables, tables[i]);
                if (asset != null && WavetableStore.Acquire(asset, out _tables[i])) _tableAssets[i] = asset;
            }
            for (int i = 0; i < samples.Length; i++)
            {
                SampleAsset asset = Find(s.samples, samples[i]);
                if (asset != null && SampleStore.Acquire(asset, out _samples[i])) _sampleAssets[i] = asset;
            }
            engine = GraphEngine.Create(s.program, sampleRate, seed);
            engine->limiterOn = true;
            engine->SetBank(_tables, tables.Length);
            engine->SetSamples(_samples, samples.Length);
            engine->SetShapeBank(_shapes, ShapeCells);
            for (int c = 0; c < s.values.Length; c++) engine->Initialise(c, s.values[c]);
            for (int k = 0; k < s.shapes.Length; k++) engine->InitialiseShape(k, s.shapes[k]);
        }

        /// <summary>A table by its name; the first of the set for an empty name or one it lacks.</summary>
        public static WavetableAsset Find(WavetableSet set, string name) => set == null ? null : (string.IsNullOrEmpty(name) ? null : set.Find(name)) ?? set.First;

        public static SampleAsset Find(SampleSet set, string name)
        {
            if (set == null || set.Count == 0) return null;
            int at = string.IsNullOrEmpty(name) ? 0 : set.IndexOf(name);
            return set.samples[at < 0 ? 0 : at];
        }

        static T* Cleared<T>(int count) where T : unmanaged
        {
            long bytes = (long)sizeof(T) * Math.Max(1, count);
            var p = (T*)UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(p, bytes);
            return p;
        }

        /// <summary>Writes a shape into a free cell for an event to name; -1 when the audio thread has yet to copy those before.</summary>
        public int Write(in EnvelopeShape shape)
        {
            if (_sent - _lost - engine->ShapesTaken >= ShapeCells) return -1;
            var cell = (int)(_sent++ % ShapeCells);
            _shapes[cell] = shape;
            return cell;
        }

        /// <summary>No shape has been copied for so long that the events were lost: the cells are free again.</summary>
        public void GiveUpWaiting() => _lost = _sent - engine->ShapesTaken;

        /// <summary>Lets go of what the engine read, once the engine is gone.</summary>
        public void Release()
        {
            foreach (WavetableAsset a in _tableAssets) if (a != null) WavetableStore.Release(a);
            foreach (SampleAsset a in _sampleAssets) if (a != null) SampleStore.Release(a);
            UnsafeUtility.Free(_tables, Allocator.Persistent);
            UnsafeUtility.Free(_samples, Allocator.Persistent);
            UnsafeUtility.Free(_shapes, Allocator.Persistent);
        }
    }

    /// <summary>
    /// The player of one instance and the banks of its engines. The component holds it to change the
    /// program and write shapes; the instance's control part holds it too, by a handle, makes the
    /// player when it is configured and ends it when it is disposed. Main thread only.
    /// </summary>
    sealed unsafe class GraphInstance
    {
        GraphSetting _setting;
        readonly uint _seed;
        bool _poison;
        GraphBank _current, _leaving;
        float _rate;

        public GraphPlayer* Player { get; private set; }
        public bool IsDisposed { get; private set; }
        public GraphBank Bank => _current;
        public long Swaps { get; private set; }

        public GraphInstance(GraphSetting setting, uint seed, bool poison)
        {
            _setting = setting;
            _seed = seed;
            _poison = poison;
        }

        /// <summary>Makes the player, or makes it again for another sample rate.</summary>
        public void Configure(float sampleRate)
        {
            FreePlayer();
            _rate = sampleRate;
            _current = new GraphBank(_setting, sampleRate, _seed);
            if (_poison) _current.engine->PoisonForTest();
            _poison = false;
            Player = GraphPlayer.Create(_current.engine, _setting.serial);
        }

        /// <summary>
        /// Offers another program. False while the last change is not over, or before the player is made:
        /// then the setting is what it will start with. The caller sends <see cref="GraphPlayer.Change"/>.
        /// </summary>
        public bool TryChange(GraphSetting to)
        {
            if (Player == null)
            {
                _setting = to;
                return true;
            }
            if (Player->IsChanging) return false;
            var next = new GraphBank(to, _rate, _seed);
            Player->Offer(next.engine, to.serial, GraphPlayer.DestinationMap(_setting.program, to.program));
            _setting = to;
            _leaving = _current;
            _current = next;
            Swaps++;
            return true;
        }

        public bool IsChanging => Player != null && Player->IsChanging;

        /// <summary>Takes back an engine that has faded, and frees it.</summary>
        public void Collect()
        {
            if (Player == null || !Player->TryCollect(out GraphEngine* old)) return;
            GraphEngine.Destroy(old);
            _leaving?.Release();
            _leaving = null;
        }

        void FreePlayer()
        {
            GraphPlayer.Destroy(Player);
            Player = null;
            _leaving?.Release();
            _current?.Release();
            _leaving = _current = null;
        }

        /// <summary>The audio thread is done with it.</summary>
        public void Dispose()
        {
            IsDisposed = true;
            FreePlayer();
        }
    }
}
