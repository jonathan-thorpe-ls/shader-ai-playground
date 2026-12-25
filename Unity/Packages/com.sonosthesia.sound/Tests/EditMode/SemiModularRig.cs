// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8, M10).

using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// A semi-modular instrument for a test: a bank of three tables and of the test's samples, its
    /// parameters by the name of a slot and of a cell, and renders cut as a host cuts them.
    /// </summary>
    public sealed unsafe class SemiModularRig : IDisposable
    {
        public const int Sr = 48000;
        /// <summary>The slots by name, in their order.</summary>
        public static readonly string[] SlotNames = { "A", "B", "C", "A1", "A2", "B1", "B2", "C1", "C2", "N1", "N2", "O1", "O2", "O3" };

        /// <summary>Tables and samples that several rigs read; the test class owns them.</summary>
        public sealed class Sounds : IDisposable
        {
            public readonly WavetableTestBank tables = new WavetableTestBank("Basics", "Vowels", "Glass");
            public readonly SampleTestBank samples = SampleTestBank.Usual();
            public WavetableDescriptor* bank;

            public Sounds()
            {
                bank = (WavetableDescriptor*)UnsafeUtility.Malloc(sizeof(WavetableDescriptor) * tables.Bank.Length, 16, Allocator.Persistent);
                for (int i = 0; i < tables.Bank.Length; i++) bank[i] = tables.Bank[i];
            }

            public void Dispose()
            {
                UnsafeUtility.Free(bank, Allocator.Persistent);
                tables.Dispose();
                samples.Dispose();
            }
        }

        const int BankCells = 32;
        public SemiModularSynth* synth;
        readonly EnvelopeShape* _shapes;
        int _nextShape;
        int _nextRoute;

        public SemiModularRig(Sounds sounds, uint seed = 1)
        {
            synth = SemiModularSynth.Create(Sr, seed);
            synth->SetBank(sounds.bank, sounds.tables.Bank.Length);
            synth->SetSamples(sounds.samples.Slots, sounds.samples.Count);
            _shapes = (EnvelopeShape*)UnsafeUtility.Malloc(sizeof(EnvelopeShape) * BankCells, 16, Allocator.Persistent);
            synth->SetShapeBank(_shapes, BankCells);
            Set(SemiModularParameters.MasterGainDb, 0);
            Set(SemiModularParameters.VelocitySensitivity, 0);
        }

        public void Dispose()
        {
            SemiModularSynth.Destroy(synth);
            synth = null;
            UnsafeUtility.Free(_shapes, Allocator.Persistent);
        }

        public static int Slot(string name) => Array.IndexOf(SlotNames, name);

        /// <summary>A parameter of a slot by name: <c>Type</c>, <c>On</c>, <c>Mix</c>, <c>Level</c>, <c>From</c>, <c>Cross</c>, <c>Pitch</c>, or a cell of the module it holds.</summary>
        public int Parameter(string slot, string name)
        {
            int s = Slot(slot);
            Assertion(s >= 0, slot);
            switch (name)
            {
                case "Type": return SemiModularParameters.Of(s, SemiModularParameters.Type);
                case "On": return SemiModularParameters.Of(s, SemiModularParameters.On);
                case "Mix": return SemiModularParameters.Of(s, SemiModularParameters.Mix);
                case "Level" when s >= 3: return SemiModularParameters.Of(s, SemiModularParameters.LevelDb);
                case "Level": return SemiModularParameters.LevelA + s;
                case "Pan": return SemiModularParameters.PanA + s;
                case "From": return SemiModularParameters.Of(s, SemiModularParameters.CrossFrom);
                case "Cross": return SemiModularParameters.Of(s, SemiModularParameters.CrossAmount);
                case "Pitch" when s < 3: return SemiModularParameters.Of(s, SemiModularParameters.Pitch);
            }
            var cells = ModuleInfo.Of(synth->Module(s)).cells;
            int cell = cells.ToList().FindIndex(c => c.id == name);
            Assertion(cell >= 0, $"{slot}.{name} of {synth->Module(s)}");
            return SemiModularParameters.Cell(s, cell);
        }

        static void Assertion(bool holds, string message)
        {
            if (!holds) throw new ArgumentException("no such parameter: " + message);
        }

        public static float Index(string slot, ModuleType module) => SemiModularParameters.IndexOf(SemiModularParameters.KindOf(Slot(slot)), module);

        public SemiModularRig Set(int parameter, float value)
        {
            synth->Initialise(parameter, value);
            return this;
        }

        public SemiModularRig Set(string slot, string name, float value) => Set(Parameter(slot, name), value);

        /// <summary>A slot's module, then its cells.</summary>
        public SemiModularRig Put(string slot, ModuleType module, params (string name, float value)[] cells)
        {
            Set(slot, "Type", Index(slot, module));
            foreach (var (name, value) in cells) Set(slot, name, value);
            return this;
        }

        public SemiModularRig Route(SemiModularSource from, SemiModularDestination to, float amount, SemiModularSource scale = SemiModularSource.None)
        {
            int r = SemiModularParameters.Route(_nextRoute++);
            Set(r, (float)from);
            Set(r + 1, (float)scale);
            Set(r + 2, (float)to);
            return Set(r + 3, amount);
        }

        public SemiModularRig Shape(int envelope, EnvelopeShape shape)
        {
            synth->InitialiseShape(envelope, shape);
            return this;
        }

        /// <summary>An envelope at 1 at once, held, and gone in <paramref name="release"/> seconds.</summary>
        public static EnvelopeShape Held(float release = 0.01f) => Points(2, (0f, 0f), (0.002f, 1f), (0.002f, 1f), (release, 0f));

        /// <param name="sustain">The point it waits at, from 0; -1 for none.</param>
        public static EnvelopeShape Points(int sustain, params (float time, float level)[] points)
        {
            var s = new EnvelopeShape { count = points.Length, sustain = sustain, loopStart = -1, loopEnd = -1 };
            for (int i = 0; i < points.Length; i++) s.SetPoint(i, points[i].time, points[i].level);
            return s;
        }

        public void Send(in SynthEvent e) => synth->Enqueue(e);
        public void On(long time, int id, float pitch, float velocity = 1f) => Send(SynthEvent.NoteOn(time, id, pitch, velocity));
        public void Off(long time, int id) => Send(SynthEvent.NoteOff(time, id));

        /// <summary>A shape sent as a host sends it: written in the next cell of the bank, and named by an event.</summary>
        public void SendShape(long time, int envelope, EnvelopeShape shape)
        {
            int cell = _nextShape++ % BankCells;
            _shapes[cell] = shape;
            Send(SemiModularEvents.Shape(time, envelope, cell));
        }

        public (float[] left, float[] right) Stereo(int frames, int piece = 256)
        {
            var l = new float[frames];
            var r = new float[frames];
            fixed (float* pl = l, pr = r)
                for (int done = 0; done < frames; done += piece)
                    SemiModularSynthBurst.RenderStereo(synth, pl + done, pr + done, Math.Min(piece, frames - done));
            return (l, r);
        }

        public float[] Render(int frames, int piece = 256)
        {
            var (l, r) = Stereo(frames, piece);
            for (int i = 0; i < frames; i++) l[i] = 0.5f * (l[i] + r[i]);
            return l;
        }

        public List<VoiceEvent> Events()
        {
            var list = new List<VoiceEvent>();
            int n = synth->SortReadyVoiceEvents();
            for (int i = 0; i < n; i++) list.Add(synth->ReadyVoiceEvent(i));
            synth->ConsumeVoiceEvents(n);
            return list;
        }

        /// <summary>The slot a note sounds in; -1 for none.</summary>
        public int Of(int id)
        {
            for (int v = 0; v < EngineLimits.SlotCount; v++)
                if (synth->Voice(v).SlotNoteId == id) return v;
            return -1;
        }
    }
}
