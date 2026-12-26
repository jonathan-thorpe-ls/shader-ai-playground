// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M5).

using System;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Tests;
using Unity.Collections.LowLevel.Unsafe;
using S = Sonosthesia.Sound.Engine.SemiModularParameters;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>The semi-modular instrument as a graph, in sound and in cost (plan §6, M5).</summary>
    public unsafe class SemiModularProofTests
    {
        static readonly string[] Tables = { "Basics", "Vowels", "Glass" };
        static readonly int[] Chord = { 36, 43, 48, 52, 55, 60, 64, 72 };
        SemiModularRig.Sounds _sounds;

        [OneTimeSetUp] public void Make() => _sounds = new SemiModularRig.Sounds();
        [OneTimeTearDown] public void Free() => _sounds.Dispose();

        static EnvelopeShape[] Shapes() => new[]
        {
            SemiModularRig.Points(2, (0f, 0f), (0.01f, 1f), (0.3f, 0.7f), (0.2f, 0f)),
            SemiModularRig.Points(2, (0f, 0f), (0.05f, 1f), (0.2f, 0.5f), (0.3f, 0f)),
            SemiModularRig.Points(1, (0f, 0f), (0.002f, 1f), (0.25f, 0f)),
            SemiModularRig.Points(2, (0f, 0f), (0.03f, 1f), (0.4f, 0.2f), (0.3f, 0f)),
            SemiModularRig.Points(2, (0f, 0f), (0.5f, 1f), (0.5f, 0.4f), (0.3f, 0f)),
            SemiModularRig.Held(), SemiModularRig.Held(), SemiModularRig.Held(),
        };

        /// <summary>A plain patch: a channel, a filter with its envelope, a chorus.</summary>
        static void Plain(SemiModularRig rig)
        {
            rig.Put("A", ModuleType.Wave, ("Position", 0.4f), ("Table", 0f)).Put("B", ModuleType.Off).Put("C", ModuleType.Off);
            rig.Put("A1", ModuleType.Filter, ("Cutoff", 700f), ("Resonance", 0.3f), ("KeyFollow", 0.5f), ("Response", 1f));
            rig.Put("O1", ModuleType.Chorus, ("Rate", 0.4f), ("Depth", 0.3f)).Set("O1", "Mix", 0.3f);
            rig.Route(SemiModularSource.Envelope4, SemiModularDestination.A1Cell1, 0.4f).Route(SemiModularSource.Velocity, SemiModularDestination.A1Cell1, 0.1f);
        }

        /// <summary>One that uses the whole instrument: three channels, one that moves another, inserts, slots on the note, effects, routes with a scale.</summary>
        static void Full(SemiModularRig rig)
        {
            rig.Put("A", ModuleType.Fm, ("Index", 1.2f), ("Ratio", 2f), ("Position", 0.1f), ("Table", 0f), ("ModulatorTable", 0f));
            rig.Put("B", ModuleType.Wave, ("Position", 0.3f), ("Warp", 0.2f), ("Table", 1f), ("WarpMode", 1f)).Set("B", "Pitch", 12f).Set("B", "From", 1f).Set("B", "Cross", 0.25f);
            rig.Put("C", ModuleType.Ring, ("Amount", 0.6f), ("Ratio", 1.5f), ("Position", 0.2f), ("Table", 2f)).Set("C", "Pitch", -12f);
            rig.Put("A1", ModuleType.Filter, ("Cutoff", 900f), ("Resonance", 0.3f), ("KeyFollow", 0.5f));
            rig.Put("A2", ModuleType.Comb, ("Frequency", 440f), ("Feedback", 0.5f)).Set("A2", "Mix", 0.4f);
            rig.Put("B1", ModuleType.Drive, ("Cutoff", 1500f), ("Drive", 6f)).Set("B1", "Level", -3f);
            rig.Put("C1", ModuleType.InsertPhaser, ("Rate", 0.5f));
            rig.Put("N1", ModuleType.Filter, ("Cutoff", 6000f), ("KeyFollow", 0f)).Put("N2", ModuleType.RingMod, ("Frequency", 90f)).Set("N2", "Mix", 0.2f);
            rig.Put("O1", ModuleType.Chorus).Set("O1", "Mix", 0.3f).Put("O2", ModuleType.Reverb, ("Decay", 1f)).Set("O2", "Mix", 0.2f);
            rig.Set("A", "Level", 0.7f).Set("B", "Level", 0.4f).Set("C", "Level", 0.5f).Set("A", "Pan", -0.4f).Set("B", "Pan", 0.5f);
            rig.Set(S.VelocitySensitivity, 0.6f).Set(S.ModWheel, 0.5f);
            int lfo = S.Modulator(0), steps = S.Modulator(1);
            rig.Set(lfo + 2, 4f).Set(steps, 1f).Set(steps + 2, 7f).Set(steps + 5, 1f).Set(steps + 6, 3f).Set(steps + WavetableParameters.ModulatorHeader, 1f).Set(steps + WavetableParameters.ModulatorHeader + 1, -0.5f);
            rig.Route(SemiModularSource.Envelope4, SemiModularDestination.A1Cell1, 0.4f).Route(SemiModularSource.Modulator1, SemiModularDestination.Pitch, 0.01f, SemiModularSource.ModWheel);
            rig.Route(SemiModularSource.Modulator2, SemiModularDestination.BCell1, 0.3f).Route(SemiModularSource.Envelope5, SemiModularDestination.CrossB, 0.3f);
            rig.Route(SemiModularSource.Key, SemiModularDestination.PanC, 0.5f).Route(SemiModularSource.Velocity, SemiModularDestination.ACell1, 0.2f);
            rig.Route(SemiModularSource.Envelope4, SemiModularDestination.N1Cell1, -0.2f).Route(SemiModularSource.Modulator1, SemiModularDestination.LevelC, 0.3f);
        }

        /// <summary>The same with the ladder and the shapers in it, which cost the most.</summary>
        static void Heavy(SemiModularRig rig)
        {
            Full(rig);
            rig.Put("A1", ModuleType.Ladder, ("Cutoff", 900f), ("Resonance", 0.4f)).Put("N1", ModuleType.Shaper, ("Drive", 9f));
        }

        sealed class Pair : IDisposable
        {
            public readonly SemiModularRig instrument;
            public readonly GraphRig graph;
            readonly WavetableDescriptor* _bank;

            public Pair(SemiModularRig.Sounds sounds, Action<SemiModularRig> patch)
            {
                instrument = new SemiModularRig(sounds);
                EnvelopeShape[] shapes = Shapes();
                for (int k = 0; k < shapes.Length; k++) instrument.Shape(k, shapes[k]);
                patch(instrument);
                SoundGraphModel model = SemiModularGraph.Of(p => instrument.synth->Value(p), shapes, Tables);
                graph = new GraphRig(model);
                graph.engine->Initialise(GraphLayout.MasterGainDb, 0f);
                string[] names = graph.program.tables;
                _bank = (WavetableDescriptor*)UnsafeUtility.Malloc(sizeof(WavetableDescriptor) * Math.Max(1, names.Length), 16, Unity.Collections.Allocator.Persistent);
                for (int i = 0; i < names.Length; i++) _bank[i] = sounds.bank[Array.IndexOf(Tables, names[i])];
                graph.engine->SetBank(_bank, names.Length);
            }

            public void Send(SynthEvent e)
            {
                instrument.Send(e);
                graph.engine->Enqueue(e);
            }

            public void Dispose()
            {
                graph.Dispose();
                instrument.Dispose();
                UnsafeUtility.Free(_bank, Unity.Collections.Allocator.Persistent);
            }
        }

        static Action<SemiModularRig> Patch(string name) => name == "Plain" ? Plain : name == "Full" ? (Action<SemiModularRig>)Full : Heavy;

        [TestCase("Plain")] [TestCase("Full")] [TestCase("Heavy")]
        public void TheSemiModularInstrumentIsAGraph(string patch)
        {
            using var pair = new Pair(_sounds, Patch(patch));
            for (int k = 0; k < 4; k++)
            {
                pair.Send(SynthEvent.NoteOn(1000 + 4801 * k, k, Chord[2 * k], 0.4f + 0.2f * k));
                pair.Send(SynthEvent.NoteOff(48000 + 3001 * k, k));
            }
            var a = pair.instrument.Stereo(96000);
            var b = pair.graph.Render(2.0);
            double left = GraphRig.DifferenceDb(a.left, b.left), right = GraphRig.DifferenceDb(a.right, b.right);
            Report.Line("proof", $"semi-modular {patch}: {left:F1} and {right:F1} dB, peak {GraphRig.Peak(a.left):F3}, {pair.graph.program.nodes.Length} nodes");
            Assert.That(GraphRig.Peak(a.left), Is.GreaterThan(0.02f));
            Assert.That(Math.Max(left, right), Is.LessThan(-80.0));
        }

        [Test, Explicit("a measurement"), Category("SoundPerformance")]
        public void TheCostBesideTheSemiModularInstrument()
        {
            foreach (string patch in new[] { "Plain", "Full", "Heavy" })
            {
                using var pair = new Pair(_sounds, Patch(patch));
                for (int k = 0; k < 8; k++) pair.Send(SynthEvent.NoteOn(0, k, Chord[k], 0.7f));
                double a = double.MaxValue, b = double.MaxValue;
                for (int run = 0; run < 150; run++)
                {
                    long t = Stopwatch.GetTimestamp();
                    pair.instrument.Stereo(4800);
                    long u = Stopwatch.GetTimestamp();
                    GraphRig.Render(pair.graph.engine, 4800);
                    a = Math.Min(a, u - t);
                    b = Math.Min(b, Stopwatch.GetTimestamp() - u);
                }
                double ns = 1e9 / Stopwatch.Frequency / 4800 / 8;
                Report.Line("s1", $"semi-modular {patch}: instrument {a * ns:F1} ns a note's sample, graph {b * ns:F1}: {b / a:F2} times; estimated {pair.graph.program.voiceCost + pair.graph.program.sharedCost / 8:F0}");
                Assert.That(b / a, Is.LessThan(1.5));
            }
        }
    }
}
