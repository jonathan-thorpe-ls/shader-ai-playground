// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.2, M2).

using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Ramp events for global parameters (phase 4 plan §5.2, M2).</summary>
    public unsafe class RampParameterTests
    {
        const int Sr = 48000;
        const int B = SubtractiveSynth.ControlBlockFrames;

        /// <summary>A synthesizer with the events queued; the caller renders and reads it.</summary>
        static SubtractiveSynth* Synth(params SynthEvent[] events)
        {
            SubtractiveSynth* s = SubtractiveSynth.Create(Sr);
            s->Initialise(P.CutoffHz, 1000f);
            foreach (SynthEvent e in events) s->Enqueue(e);
            return s;
        }

        /// <summary>Renders up to (not including) <paramref name="frame"/>.</summary>
        static void RenderTo(SubtractiveSynth* s, long frame)
        {
            float* l = stackalloc float[B];
            float* r = stackalloc float[B];
            while (s->Frame < frame)
            {
                int n = (int)System.Math.Min(B, frame - s->Frame);
                SubtractiveSynthBurst.RenderStereo(s, l, r, n);
            }
        }

        /// <summary>The value after each control update from <paramref name="first"/>, for <paramref name="count"/> updates.</summary>
        static float[] ValuesAtUpdates(SubtractiveSynth* s, P p, long first, int count)
        {
            var values = new float[count];
            for (int k = 0; k < count; k++)
            {
                RenderTo(s, first + k * B + 1);
                values[k] = s->Value(p);
            }
            return values;
        }

        [Test, Category("P4M2")]
        public void RampsAreRoundedUpToWholeBlocksWithOneAtLeast()
        {
            Assert.That(SubtractiveSynth.RampUpdates(0), Is.EqualTo(1));
            Assert.That(SubtractiveSynth.RampUpdates(1), Is.EqualTo(1));
            Assert.That(SubtractiveSynth.RampUpdates(32), Is.EqualTo(1));
            Assert.That(SubtractiveSynth.RampUpdates(33), Is.EqualTo(2));
            Assert.That(SubtractiveSynth.RampUpdates(800), Is.EqualTo(25));
            Assert.That(SubtractiveSynth.RampUpdates(-5), Is.EqualTo(1));
            Assert.That(SubtractiveSynth.RampUpdates(float.NaN), Is.EqualTo(1));
        }

        /// <summary>
        /// A ramp sent at frame 100 over 800 frames begins at the first control update at or after
        /// its frame (128), moves by equal steps, and reaches its target 25 updates later (at 896,
        /// within one block of 100 + 800).
        /// </summary>
        [Test, Category("P4M2")]
        public void ARampIsLinearAndEndsWithinOneBlockOfItsLength()
        {
            SubtractiveSynth* s = Synth(SynthEvent.Ramp(100, P.CutoffHz, 2000f, 800));
            try
            {
                RenderTo(s, 128);
                Assert.That(s->Value(P.CutoffHz), Is.EqualTo(1000f), "nothing moves before the first update at or after the event");
                float[] v = ValuesAtUpdates(s, P.CutoffHz, 128, 27);
                for (int k = 0; k < 25; k++) Assert.That(v[k], Is.EqualTo(1000f + 40f * (k + 1)).Within(0.01f), $"update {k}");
                Assert.That(v[24], Is.EqualTo(2000f), "the target exactly at the last update");
                Assert.That(v[25], Is.EqualTo(2000f));
                long end = 128 + 24 * B;
                Assert.That(System.Math.Abs(end - (100 + 800)), Is.LessThanOrEqualTo(B));
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        [Test, Category("P4M2")]
        public void ARampOfZeroIsInForceAtTheNextUpdate()
        {
            SubtractiveSynth* s = Synth(SynthEvent.Ramp(70, P.CutoffHz, 3000f, 0));
            try
            {
                RenderTo(s, 96);
                Assert.That(s->Value(P.CutoffHz), Is.EqualTo(1000f));
                RenderTo(s, 97);
                Assert.That(s->Value(P.CutoffHz), Is.EqualTo(3000f));
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        /// <summary>A parameter that is not smoothed (a shape, a time) ignores the ramp and changes at its event.</summary>
        [Test, Category("P4M2")]
        public void AParameterWithNoSmoothingIgnoresTheRamp()
        {
            SubtractiveSynth* s = Synth(SynthEvent.Ramp(50, P.AmpAttack, 2f, 4000), SynthEvent.Ramp(50, P.Osc1Shape, 2f, 4000));
            try
            {
                RenderTo(s, 51);
                Assert.That(s->Value(P.AmpAttack), Is.EqualTo(2f));
                Assert.That(s->Value(P.Osc1Shape), Is.EqualTo(2f));
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        /// <summary>After a ramp, a SetParameter takes the parameter's own smoothing time again (10 ms: 15 updates).</summary>
        [Test, Category("P4M2")]
        public void ASetParameterAfterARampUsesTheSmoothingTime()
        {
            SubtractiveSynth* s = Synth(SynthEvent.Ramp(0, P.CutoffHz, 2000f, 3200), SynthEvent.SetParameter(6400, P.CutoffHz, 500f));
            try
            {
                RenderTo(s, 6400);
                Assert.That(s->Value(P.CutoffHz), Is.EqualTo(2000f));
                float[] v = ValuesAtUpdates(s, P.CutoffHz, 6400, 16);
                int n = (int)System.Math.Round(0.01 * Sr / B);
                Assert.That(n, Is.EqualTo(15));
                Assert.That(v[n - 2], Is.GreaterThan(500f));
                Assert.That(v[n - 1], Is.EqualTo(500f));
                Assert.That(v[0], Is.EqualTo(2000f - 1500f / n).Within(0.01f));
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        /// <summary>A ramp that interrupts another starts from the value reached, with no jump, and takes its own length.</summary>
        [Test, Category("P4M2")]
        public void ANewRampStartsFromTheCurrentValue()
        {
            SubtractiveSynth* s = Synth(SynthEvent.Ramp(0, P.CutoffHz, 2000f, 25 * B), SynthEvent.Ramp(10 * B, P.CutoffHz, 1000f, 4 * B));
            try
            {
                float[] v = ValuesAtUpdates(s, P.CutoffHz, 0, 16);
                // Updates 0 to 9 climb 40 Hz each; at update 10 the new ramp starts from 1400 and falls 100 per update.
                Assert.That(v[9], Is.EqualTo(1400f).Within(0.01f));
                Assert.That(v[10], Is.EqualTo(1300f).Within(0.01f));
                Assert.That(v[13], Is.EqualTo(1000f));
                Assert.That(v[15], Is.EqualTo(1000f));
            }
            finally { SubtractiveSynth.Destroy(s); }
        }

        /// <summary>The smoother's new target with its own number of updates, alone.</summary>
        [Test, Category("P4M2")]
        public void SmootherTargetOverUpdates()
        {
            var sm = new LinearSmoother();
            sm.Init(1500f, 0.01f, 0f);
            sm.SetTargetOver(1f, 4);
            Assert.That(sm.Next(), Is.EqualTo(0.25f));
            Assert.That(sm.Next(), Is.EqualTo(0.5f));
            sm.SetTargetOver(0f, 0);
            Assert.That(sm.IsMoving, Is.True);
            Assert.That(sm.Next(), Is.EqualTo(0f));
            sm.SetTarget(1f);
            int n = 0;
            while (sm.IsMoving) { sm.Next(); n++; }
            Assert.That(n, Is.EqualTo(15), "SetTarget keeps the smoothing time");
        }

        /// <summary>A stream of ramp events on two parameters renders the same whatever the host block.</summary>
        [Test, Category("P4M2")]
        public void RampsAreBlockSizeInvariant([Values(37, 64, 1024)] int hostBlock)
        {
            var events = new List<SynthEvent>
            {
                SynthEvent.SetParameter(0, P.Resonance, 0.4f),
                SynthEvent.NoteOn(10, 1, 48f, 0.8f), SynthEvent.NoteOn(333, 2, 55f, 0.7f),
            };
            for (int k = 0; k < 60; k++)
            {
                long t = 17 + 811L * k;
                events.Add(SynthEvent.Ramp(t, P.CutoffHz, 500f + 400f * (k % 7), 811));
                events.Add(SynthEvent.Ramp(t + 3, P.MasterGainDb, -6f - (k % 5), 811));
            }
            var (a, ar) = OfflineRenderer.RenderStereo(events, 50000, 256);
            var (b, br) = OfflineRenderer.RenderStereo(events, 50000, hostBlock);
            Assert.That(b, Is.EqualTo(a));
            Assert.That(br, Is.EqualTo(ar));
        }
    }
}
