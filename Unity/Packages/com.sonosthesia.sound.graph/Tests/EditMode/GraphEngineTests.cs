// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M3 and M4).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Testing;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>Notes, values, loops and delays of the engine that runs a graph.</summary>
    public unsafe class GraphEngineTests
    {
        const float Rate = GraphRig.SampleRate;

        static GraphRig Loud(SoundGraphModel g)
        {
            var rig = new GraphRig(g);
            rig.engine->Initialise(GraphLayout.MasterGainDb, 0f);
            return rig;
        }

        /// <summary>The frequency of a tone, from where it rises through zero.</summary>
        static double Frequency(float[] x, int from)
        {
            double first = -1, last = 0;
            int count = 0;
            for (int i = from; i < x.Length; i++)
            {
                if (x[i - 1] >= 0f || x[i] < 0f) continue;
                last = i - x[i] / (double)(x[i] - x[i - 1]);
                if (first < 0) first = last;
                else count++;
            }
            return count * Rate / (last - first);
        }

        // ------------------------------------------------------------------ notes

        [Test]
        public void ANinthNoteTakesTheOldestSlotWithoutAClick()
        {
            using GraphRig rig = Loud(Graphs.Instrument());
            for (int k = 0; k < 8; k++) rig.On(0.01 * k, k + 1, 40 + 5 * k, 0.1f);
            rig.On(0.3, 9, 90, 0.1f);
            (float[] left, _) = rig.Render(0.5);
            Assert.That(rig.engine->Steals, Is.EqualTo(1));
            Assert.That(rig.engine->ActiveVoices, Is.EqualTo(8));
            var ids = new List<int>();
            for (int v = 0; v < EngineLimits.SlotCount; v++) ids.Add(rig.engine->VoiceStateAt(v).voiceId);
            Assert.That(ids, Has.Member(9).And.No.Member(1));
            float before = 0f, after = 0f;
            for (int i = 10000; i < left.Length; i++)
            {
                float step = Math.Abs(left[i] - left[i - 1]);
                if (i < 14400) before = Math.Max(before, step);
                else after = Math.Max(after, step);
            }
            // The ninth note is the highest: its own slope is what may be added.
            Assert.That(after, Is.LessThan(before + 1.1f * 2f * MathF.PI * 1480f / Rate));
        }

        [Test]
        public void WithNoEnvelopeANoteFollowsItsKey()
        {
            SoundGraphModel g = Graphs.Instrument();
            g.Disconnect(g.Find("Amp")["Gain"]);
            SoundGraphBuild build = SoundGraphBuilder.Build(g);
            Assert.That(build.program.gated, Is.True);
            Assert.That(build.messages.Any(m => !m.isError && m.text.Contains("no envelope")), Is.True);
            using GraphRig rig = Loud(g);
            rig.On(0, 1, 60).Off(0.1, 1);
            (float[] left, _) = rig.Render(0.2);
            Assert.That(GraphRig.Peak(left, 2400, 4800), Is.EqualTo(1f).Within(0.02f));
            Assert.That(GraphRig.Peak(left, 5200), Is.Zero);
            Assert.That(rig.engine->ActiveVoices, Is.Zero);
        }

        [Test]
        public void ANoteEndsWithItsEnvelopeWhenNothingRings()
        {
            using GraphRig rig = Loud(Graphs.Instrument());
            Assert.That(rig.program.rings, Is.False);
            rig.On(0, 1, 60).Off(0.1, 1);
            rig.Render(0.3);
            Assert.That(rig.engine->ActiveVoices, Is.Zero);
        }

        [TestCase(0.5f)] [TestCase(2f)]
        public void WhatRingsLastsAsLongAsTheTail(float tail)
        {
            // A loop that never dies away, fed before the envelope is over.
            SoundGraphModel g = Graphs.Instrument();
            SoundGraphNode sum = g.Add("Mix"), loop = g.Add("Feedback").Set("Tuned", 1f).Set("Gain", 1f);
            g.Connect(g.Find("Amp")["Out"], sum["A"]).Connect(loop["Out"], sum["B"]).Connect(sum["Out"], loop["In"]).Connect(sum["Out"], g.Find("VoiceMix")["Left"]);
            g.Find("VoiceMix").Set("Tail", tail);
            using GraphRig rig = Loud(g);
            Assert.That(rig.program.rings, Is.True);
            rig.On(0, 1, 48).Off(0.1, 1);
            rig.Render(0.15 + tail * 0.9);
            Assert.That(rig.engine->ActiveVoices, Is.EqualTo(1));
            rig.Render(0.1 + tail * 0.1 + 0.1);
            Assert.That(rig.engine->ActiveVoices, Is.Zero);
        }

        [Test]
        public void EventsAreToldInTheirOrder()
        {
            using GraphRig rig = Loud(Graphs.Instrument());
            rig.On(0.01, 5, 60).Off(0.1, 5);
            rig.Render(0.3);
            int n = rig.engine->SortReadyVoiceEvents();
            var kinds = new List<VoiceEventKind>();
            for (int i = 0; i < n; i++) kinds.Add(rig.engine->ReadyVoiceEvent(i).kind);
            Assert.That(kinds.First(), Is.EqualTo(VoiceEventKind.Started));
            Assert.That(kinds.Last(), Is.EqualTo(VoiceEventKind.Ended));
            Assert.That(rig.engine->ReadyVoiceEvent(0).frame, Is.EqualTo(480));
        }

        [TestCase(1f, 1f)] [TestCase(2f, 0.6f)]
        public void OneVoiceGlidesFromNoteToNote(float mode, float again)
        {
            SoundGraphModel g = Graphs.Instrument();
            g.Add("Mode").Set("Voices", mode).Set("Glide", 0.1f);
            g.Find("Adsr").Set("Decay", 0.02f).Set("Sustain", 0.6f);
            using GraphRig rig = Loud(g);
            rig.On(0, 1, 48).On(0.3, 2, 60);
            (float[] left, _) = rig.Render(0.8);
            Assert.That(rig.engine->ActiveVoices, Is.EqualTo(1));
            Assert.That(Frequency(left, 24000), Is.EqualTo(261.63).Within(0.5));
            // Mono starts the envelope again, legato does not.
            Assert.That(GraphRig.Peak(left, 14400, 15400), Is.EqualTo(again).Within(0.08f));
        }

        // ------------------------------------------------------------------ values

        [Test]
        public void AParameterMovesEveryNoteAndAnOffsetOne()
        {
            SoundGraphModel g = Graphs.Instrument();
            g.Connect(g.Add("Parameter").Set("Name", "Bent").Set("Minimum", -12f).Set("Maximum", 12f).Set("Default", 0f).Set("PerNote", 1f)["Out"], g.Find("Oscillator")["Detune"]);
            using GraphRig rig = Loud(g);
            SoundParameter bent = rig.program.parameters[rig.program.FindParameter("Bent")];
            rig.On(0, 1, 60);
            rig.engine->Enqueue(SynthEvent.SetParameter(0, (SubtractiveParam)bent.cell, 5f));
            Assert.That(Frequency(rig.Render(0.5).left, 12000), Is.EqualTo(440.0 * Math.Pow(2, (65 - 69) / 12.0)).Within(0.2));
            rig.engine->Enqueue(new SynthEvent { time = 0, kind = SynthEventKind.VoiceParameter, voiceId = 1, parameter = bent.destination, value0 = 2f });
            rig.On(0, 2, 72);
            Assert.That(rig.engine->VoiceEventsUnmatched, Is.Zero);
            rig.Off(0, 2);
            Assert.That(Frequency(rig.Render(1.0).left, 30000), Is.EqualTo(440.0 * Math.Pow(2, (67 - 69) / 12.0)).Within(0.2));
            // Another note, with nothing sent to it, has the parameter's value alone.
            rig.Off(0, 1);
            rig.Render(0.5);
            rig.On(0, 3, 60);
            Assert.That(Frequency(rig.Render(0.5).left, 12000), Is.EqualTo(440.0 * Math.Pow(2, (65 - 69) / 12.0)).Within(0.2));
        }

        [Test]
        public void ANoteTakesAPitchOfItsOwn()
        {
            using GraphRig rig = Loud(Graphs.Instrument());
            rig.On(0, 1, 60);
            rig.engine->Enqueue(SynthEvent.VoiceValue(4800, 1, GraphLayout.PitchDestination, 69f, 0));
            Assert.That(Frequency(rig.Render(1.0).left, 20000), Is.EqualTo(440.0).Within(0.2));
        }

        /// <summary>What a node that makes a value gives, heard as a constant.</summary>
        static float Value(string type, params (string name, float value)[] inputs)
        {
            var g = new SoundGraphModel { name = type };
            SoundGraphNode node = g.Add(type, "Subject"), audio = g.Add("ToAudio"), output = g.Add("Output"), scale = g.Add("Times").Set("B", 0.001f);
            foreach (var (name, value) in inputs) node.Set(name, value);
            g.Connect(node[SoundNodeCatalogue.Of(type).outputs[0].id], scale["A"]).Connect(scale["Out"], audio["In"]).Connect(audio["Out"], output["Left"]);
            using GraphRig rig = Loud(g);
            return 1000f * rig.Render(0.1).left[4799];
        }

        [Test]
        public void TheNodesThatReckon()
        {
            void Is(float expected, string type, params (string, float)[] inputs) => Assert.That(Value(type, inputs), NUnit.Framework.Is.EqualTo(expected).Within(1e-3f * Math.Max(1f, Math.Abs(expected))), type);
            Is(3f, "Constant", ("Value", 3f));
            Is(7f, "Add", ("A", 3f), ("B", 4f));
            Is(12f, "Times", ("A", 3f), ("B", 4f));
            Is(150f, "Scale", ("In", 0.25f), ("OutMin", 100f), ("OutMax", 300f));
            Is(500f, "Scale", ("In", 2f), ("OutMin", 100f), ("OutMax", 300f));
            Is(2f, "Clamp", ("In", 5f), ("Min", -1f), ("Max", 2f));
            Is(0.5f, "Curve", ("In", 0.5f), ("Bend", 0f));
            Is(-1f, "Curve", ("In", -1f), ("Bend", 0.7f));
            Is(9f, "Quantise", ("In", 8f), ("Step", 3f));
            Is(8.2f, "Quantise", ("In", 8.2f), ("Step", 0f));
            Is(4000f, "Octaves", ("In", 1000f), ("Shift", 2f));
            Is(0.1f, "Decibels", ("In", -20f));
            Is(440f, "PitchToHz", ("Pitch", 69f));
        }

        [Test]
        public void AModulatorStartsAnEnvelopeAgainAndAgain()
        {
            // A drone that plucks itself four times a second.
            SoundGraphModel g = Graphs.Drone();
            SoundGraphNode clock = g.Add("Modulator").Set("Shape", 4f).Set("Rate", 4f), envelope = g.Add("Envelope").Set("Points", "0 0; 0.002 1; 0.05 0"), amp = g.Add("Amp");
            g.Connect(clock["Gate"], envelope["Gate"]).Connect(envelope["Out"], amp["Gain"]).Connect(g.Find("Oscillator")["Out"], amp["In"]).Connect(amp["Out"], g.Find("Output")["Left"]);
            using GraphRig rig = Loud(g);
            (float[] left, _) = rig.Render(2.0);
            int starts = 0;
            bool on = false;
            for (int i = 0; i + 480 <= left.Length; i += 480)
            {
                bool now = GraphRig.Peak(left, i, i + 480) > 0.05f;
                if (now && !on) starts++;
                on = now;
            }
            Assert.That(starts, Is.EqualTo(8));
        }

        // ------------------------------------------------------------------ loops and delays

        [TestCase(36f)] [TestCase(60f)] [TestCase(84f)]
        public void ATunedFeedbackRingsAtItsPitch(float pitch)
        {
            // A plucked string: a burst of noise in a loop with a filter.
            SoundGraphModel g = Graphs.Instrument();
            SoundGraphNode burst = g.Add("PlainNoise"), pluck = g.Add("Envelope").Set("Points", "0 0; 0.001 1; 0.01 0"), hit = g.Add("Amp", "Hit");
            SoundGraphNode sum = g.Add("Mix"), loop = g.Add("Feedback").Set("Tuned", 1f).Set("Gain", 0.995f), amp = g.Find("Amp");
            g.Connect(burst["Out"], hit["In"]).Connect(pluck["Out"], hit["Gain"]).Connect(hit["Out"], sum["A"]).Connect(loop["Out"], sum["B"]).Connect(sum["Out"], loop["In"]).Connect(sum["Out"], amp["In"]);
            using GraphRig rig = Loud(g);
            rig.On(0, 1, pitch);
            (float[] left, _) = rig.Render(1.5);
            // Its period, where the sound is most like itself, near the one it should have.
            double expected = Rate / (440.0 * Math.Pow(2, (pitch - 69) / 12.0)), best = double.MinValue, at = 0;
            const int From = 24000, Window = 24000;
            double Like(int lag)
            {
                double sumOf = 0;
                for (int i = From; i < From + Window; i++) sumOf += left[i] * (double)left[i + lag];
                return sumOf;
            }
            // Over several periods, so that part of a sample shows.
            int periods = (int)Math.Max(1, 2000 / expected);
            int middle = (int)Math.Round(periods * expected), reach = (int)Math.Max(3, periods * expected * 0.02);
            for (int lag = middle - reach; lag <= middle + reach; lag++)
            {
                double b = Like(lag);
                if (b <= best) continue;
                best = b;
                double a = Like(lag - 1), c = Like(lag + 1);
                at = lag + 0.5 * (a - c) / (a - 2 * b + c);
            }
            double cents = 1200 * Math.Log(expected * periods / at, 2);
            Report.Line("feedback", $"pitch {pitch}: {cents:F2} cents");
            Assert.That(cents, Is.EqualTo(0).Within(5));
        }

        [Test]
        public void ALoopDoesNotRunAway()
        {
            SoundGraphModel g = Graphs.Drone(0f);
            SoundGraphNode sum = g.Add("Mix").Set("LevelB", 4f), loop = g.Add("Feedback").Set("Time", 0.01f).Set("Gain", 1f);
            g.Connect(g.Find("Oscillator")["Out"], sum["A"]).Connect(loop["Out"], sum["B"]).Connect(sum["Out"], loop["In"]).Connect(sum["Out"], g.Find("Output")["Left"]);
            using GraphRig rig = Loud(g);
            Assert.That(GraphRig.Peak(rig.Render(3.0).left), Is.LessThan(6f));
        }

        [Test]
        public void ADelayLineIsExact()
        {
            SoundGraphModel g = Graphs.Effect();
            SoundGraphNode line = g.Add("DelayLine").Set("Time", 1000f / Rate);
            g.Connect(g.Find("AudioIn")["Left"], line["In"]).Connect(line["Out"], g.Find("Output")["Left"]);
            using GraphRig rig = Loud(g);
            var click = new float[4096];
            click[100] = 1f;
            (float[] left, float[] right) = GraphRig.Render(rig.engine, 4096, 256, click);
            Assert.That(Array.IndexOf(left, left.Max()), Is.EqualTo(1100));
            Assert.That(left[1100], Is.EqualTo(1f).Within(0.01f));
            Assert.That(right[100], Is.EqualTo(1f).Within(1e-4f), "the other side passes");
        }

        /// <summary>How many samples a module that mixes itself holds a low tone back.</summary>
        static double Delay(string type, float hz)
        {
            SoundGraphModel g = Graphs.Effect();
            SoundGraphNode node = g.Add(type, "Subject").Set("Mix", 1f);
            if (type == "Shaper") node.Set("Drive", 0f);
            g.Connect(g.Find("AudioIn")["Left"], node["In"]).Connect(node["Out"], g.Find("Output")["Left"]);
            using GraphRig rig = Loud(g);
            var x = new float[19200];
            double w = 2 * Math.PI * hz / Rate, re = 0, im = 0;
            for (int i = 0; i < x.Length; i++) x[i] = 0.01f * (float)Math.Sin(w * i);
            (float[] y, _) = GraphRig.Render(rig.engine, x.Length, 256, x);
            for (int i = 9600; i < 19200; i++)
            {
                re += y[i] * Math.Sin(w * i);
                im += y[i] * Math.Cos(w * i);
            }
            return -Math.Atan2(im, re) / w;
        }

        [Test]
        public void TheShapersDelayIsTheOneTheBuilderCountsOn()
        {
            foreach (float hz in new[] { 100f, 1000f, 5000f, 10000f }) Report.Line("delays", $"Shaper at {hz} Hz: {Delay("Shaper", hz):F2} samples");
            Assert.That(Delay("Shaper", 1000f), Is.EqualTo(GraphDelays.Of(ModuleType.Shaper)).Within(0.5));
        }

        [Test]
        public void PathsOfDifferentDelayMeetInTime()
        {
            // A sound less itself through a shaper that does nothing to it: what is left is the delay.
            SoundGraphModel g = Graphs.Effect();
            SoundGraphNode shaper = g.Add("Shaper").Set("Mix", 1f).Set("Drive", 0f), mix = g.Add("Mix");
            SoundGraphNode turned = g.Add("Multiply"), minus = g.Add("ToAudio").Set("In", -1f);
            g.Connect(g.Find("AudioIn")["Left"], shaper["In"]).Connect(g.Find("AudioIn")["Left"], turned["A"]).Connect(minus["Out"], turned["B"]);
            g.Connect(shaper["Out"], mix["A"]).Connect(turned["Out"], mix["B"]).Connect(mix["Out"], g.Find("Output")["Left"]);
            SoundProgram program = GraphRig.Compile(g);
            // One for the path beside the shaper, one for the right side, which went through none.
            Assert.That(program.sharedOps.Count(o => o.code == GraphOp.Align), Is.EqualTo(2));
            using GraphRig rig = Loud(g);
            var x = new float[9600];
            for (int i = 0; i < x.Length; i++) x[i] = 0.01f * (float)Math.Sin(2 * Math.PI * 500 * i / Rate);
            Assert.That(GraphRig.Peak(GraphRig.Render(rig.engine, x.Length, 256, x).left, 4800), Is.LessThan(0.0005f));
        }

        // ------------------------------------------------------------------ drones, effects, the host's part

        [Test]
        public void ADroneSoundsWithNoNotesAndTakesNone()
        {
            using GraphRig rig = Loud(Graphs.Drone());
            rig.On(0, 1, 60);
            Assert.That(GraphRig.Peak(rig.Render(0.2).left), Is.EqualTo(1f).Within(0.02f));
            Assert.That(rig.engine->ActiveVoices, Is.Zero);
        }

        [Test]
        public void AnEffectWithNothingInItPassesTheSound()
        {
            using GraphRig rig = Loud(Graphs.Effect());
            float[] x = Enumerable.Range(0, 2000).Select(i => 0.3f * MathF.Sin(0.05f * i)).ToArray();
            Assert.That(GraphRig.DifferenceDb(GraphRig.Render(rig.engine, 2000, 100, x).left, x), Is.LessThan(-120));
        }

        [Test]
        public void AResetIsSilenceAndTheNextNoteIsAsTheFirst()
        {
            using GraphRig rig = Loud(Graphs.Instrument());
            rig.On(0, 1, 60);
            float[] first = rig.Render(0.2).left;
            rig.engine->Reset();
            Assert.That(rig.engine->ActiveVoices, Is.Zero);
            Assert.That(GraphRig.Peak(rig.Render(0.2).left), Is.Zero);
            rig.On(0.4, 2, 60);
            Assert.That(GraphRig.DifferenceDb(rig.Render(0.2).left, first), Is.LessThan(-100));
        }

        [Test]
        public void RenderingAllocatesNothing()
        {
            using GraphRig rig = Loud(SubtractiveGraph.Of(SubtractiveGraph.Busy()));
            var left = new float[4800];
            var right = new float[4800];
            int id = 0;
            void Window()
            {
                rig.engine->Enqueue(SynthEvent.NoteOn(0, ++id, 60, 1f));
                fixed (float* l = left, r = right) GraphEngineBurst.Render(rig.engine, l, r, 4800);
            }
            Window();
            Assert.That(AllocationProbe.SteadyAllocation(Window), Is.Zero);
        }

        [Test]
        public void AProgramOfAnotherVersionIsRefused()
        {
            SoundProgram p = GraphRig.Compile(Graphs.Drone());
            p.version++;
            Assert.Throws<InvalidOperationException>(() => GraphEngine.Create(p, Rate));
        }
    }
}
