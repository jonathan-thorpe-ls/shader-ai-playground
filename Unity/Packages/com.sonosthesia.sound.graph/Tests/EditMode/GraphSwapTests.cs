// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §6, M1 S2).

using System;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Testing;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>One graph replaced by another while it plays (plan §5.6).</summary>
    public unsafe class GraphSwapTests
    {
        const int Block = 256;

        static void Render(GraphPlayer* player, float[] left, float[] right, int from, int frames)
        {
            fixed (float* l = left, r = right)
                for (int done = 0; done < frames; done += Block) GraphPlayerBurst.Render(player, l + from + done, r + from + done, Math.Min(Block, frames - done));
        }

        /// <summary>Eight sines held: nothing in the sound moves fast, so that a step shows.</summary>
        static SoundGraphModel Sines(float level, bool envelope = true)
        {
            var g = new SoundGraphModel { name = "Sines" };
            SoundGraphNode osc = g.Add("Oscillator").Set("Shape", 3), amp = g.Add("Amp"), voices = g.Add("VoiceMix"), output = g.Add("Output");
            SoundGraphNode loud = g.Add("Parameter").Set("Name", "Loudness").Set("Default", level).Set("PerNote", 1f);
            SoundGraphNode adsr = g.Add("Adsr").Set("Attack", 0.005f).Set("Sustain", 1f), times = g.Add("Times");
            g.Connect(loud["Out"], times["A"]);
            if (envelope) g.Connect(adsr["Out"], times["B"]);
            g.Connect(osc["Out"], amp["In"]).Connect(times["Out"], amp["Gain"]).Connect(amp["Out"], voices["Left"]);
            g.Connect(voices["Left"], output["Left"]).Connect(voices["Right"], output["Right"]);
            return g;
        }

        static float LargestStep(float[] x, int from)
        {
            float step = 0f;
            for (int i = from; i < x.Length; i++) step = Math.Max(step, Math.Abs(x[i] - x[i - 1]));
            return step;
        }

        [Test]
        public void S2_AThousandSwapsWithEightNotesSounding()
        {
            const int Swaps = 1000, Between = 8 * Block;
            SoundProgram a = GraphRig.Compile(Sines(0.1f)), b = GraphRig.Compile(Sines(0.1f));
            int[] map = GraphPlayer.DestinationMap(a, b);
            GraphPlayer* player = GraphPlayer.Create(GraphEngine.Create(a, GraphRig.SampleRate));
            try
            {
                for (int n = 0; n < 8; n++) player->Enqueue(SynthEvent.NoteOn(0, n + 1, 48 + 5 * n, 1f));
                var left = new float[Between];
                var right = new float[Between];
                Render(player, left, right, 0, Between);
                float still = LargestStep(left, Between / 2), step = 0f, quietest = float.MaxValue;
                float last = left[Between - 1];
                long allocated = 0;
                for (int s = 0; s < Swaps; s++)
                {
                    GraphEngine* next = GraphEngine.Create(s % 2 == 0 ? b : a, GraphRig.SampleRate, (uint)s + 2);
                    Assert.That(player->Offer(next, s + 2, map), Is.True);
                    long bytes;
                    using (AllocationMeter meter = AllocationMeter.Start())
                    {
                        Render(player, left, right, 0, Between);
                        bytes = meter.Bytes;
                    }
                    // The Editor's own threads allocate now and then: what the swap itself did would show every time.
                    if (bytes > 0) allocated++;
                    step = Math.Max(step, Math.Max(Math.Abs(left[0] - last), LargestStep(left, 1)));
                    last = left[Between - 1];
                    quietest = Math.Min(quietest, GraphRig.Peak(left));
                    Assert.That(player->TryCollect(out GraphEngine* old), Is.True, "swap " + s + " is not over");
                    GraphEngine.Destroy(old);
                    Assert.That(player->ActiveVoices, Is.EqualTo(8), "swap " + s);
                }
                Report.Line("swap", $"S2: {Swaps} swaps; largest step {step:0.0000}, without a swap {still:0.0000}; quietest peak {quietest:0.000}; blocks that allocated {allocated}");
                Assert.That(player->Swaps, Is.EqualTo(Swaps));
                Assert.That(player->Serial, Is.EqualTo(Swaps + 1));
                Assert.That(player->Frame, Is.EqualTo((Swaps + 1L) * Between), "the clock goes on");
                Assert.That(step, Is.LessThan(still * 2f), "a step in the sound");
                Assert.That(allocated, Is.LessThan(Swaps / 20));
            }
            finally
            {
                GraphPlayer.Destroy(player);
            }
        }

        [Test]
        public void ANoteKeepsWhatItWasSentAndStillEnds()
        {
            SoundProgram a = GraphRig.Compile(Sines(0.5f)), b = GraphRig.Compile(Sines(0.5f));
            GraphPlayer* player = GraphPlayer.Create(GraphEngine.Create(a, GraphRig.SampleRate));
            try
            {
                int loudness = a.parameters[a.FindParameter("Loudness")].destination;
                player->Enqueue(SynthEvent.NoteOn(0, 7, 60, 1f));
                player->Enqueue(SynthEvent.VoiceValue(4800, 7, loudness, 0.25f, 0));
                var left = new float[9600];
                var right = new float[9600];
                Render(player, left, right, 0, 9600);
                float before = GraphRig.Peak(left, 7200);
                Assert.That(before / GraphRig.Peak(left, 2400, 4800), Is.EqualTo(0.5f).Within(0.02f));
                // One event waits in the queue across the swap.
                player->Enqueue(SynthEvent.NoteOff(9600 + 4800, 7));
                player->Offer(GraphEngine.Create(b, GraphRig.SampleRate), 2, GraphPlayer.DestinationMap(a, b));
                Render(player, left, right, 0, 9600);
                Assert.That(GraphRig.Peak(left, 2400, 4800), Is.EqualTo(before).Within(0.01f * before));
                for (int k = 0; k < 4; k++) Render(player, left, right, 0, 9600);
                Assert.That(player->ActiveVoices, Is.Zero);
                Assert.That(player->EventsDropped, Is.Zero);
            }
            finally
            {
                GraphPlayer.Destroy(player);
            }
        }

        [Test]
        public void ASecondOfferWaitsForTheFirst()
        {
            SoundProgram p = GraphRig.Compile(Sines(0.5f));
            GraphPlayer* player = GraphPlayer.Create(GraphEngine.Create(p, GraphRig.SampleRate));
            GraphEngine* second = GraphEngine.Create(p, GraphRig.SampleRate);
            try
            {
                Assert.That(player->Offer(GraphEngine.Create(p, GraphRig.SampleRate), 2, null), Is.True);
                Assert.That(player->Offer(second, 3, null), Is.False);
                Assert.That(player->TryCollect(out _), Is.False);
                var left = new float[2048];
                Render(player, left, new float[2048], 0, 2048);
                Assert.That(player->TryCollect(out GraphEngine* old), Is.True);
                GraphEngine.Destroy(old);
                Assert.That(player->IsChanging, Is.False);
            }
            finally
            {
                GraphEngine.Destroy(second);
                GraphPlayer.Destroy(player);
            }
        }

        [Test]
        public void AValueForAProgramThatIsGoneIsNotTaken()
        {
            SoundProgram p = GraphRig.Compile(Sines(0.5f));
            GraphPlayer* player = GraphPlayer.Create(GraphEngine.Create(p, GraphRig.SampleRate), 5);
            try
            {
                int cell = p.parameters[p.FindParameter("Loudness")].cell;
                var left = new float[512];
                foreach ((int serial, float value, float expected) in new[] { (4, 0.1f, 0.5f), (5, 0.2f, 0.2f), (0, 0.3f, 0.3f) })
                {
                    SynthEvent e = SynthEvent.SetParameter(0, (SubtractiveParam)cell, value);
                    e.voiceId = serial;
                    player->Enqueue(e);
                    Render(player, left, new float[512], 0, 512);
                    Assert.That(player->Engine->Target(cell), Is.EqualTo(expected).Within(1e-6f), "serial " + serial);
                }
            }
            finally
            {
                GraphPlayer.Destroy(player);
            }
        }
    }
}
