// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Tests
{
    public class AdsrEnvelopeTests
    {
        /// <summary>48 kHz with 32-frame control blocks.</summary>
        const float UpdateRate = 1500f;

        static AdsrEnvelope Create(float attack, float decay, float sustain, float release)
        {
            var envelope = new AdsrEnvelope();
            envelope.Init(UpdateRate);
            envelope.attackSeconds = attack;
            envelope.decaySeconds = decay;
            envelope.sustainLevel = sustain;
            envelope.releaseSeconds = release;
            return envelope;
        }

        /// <summary>Updates until the stage changes; returns the number of updates and the values.</summary>
        static (int updates, List<float> values) RunStage(ref AdsrEnvelope envelope, int limit = 100000)
        {
            EnvelopeStage stage = envelope.Stage;
            var values = new List<float>();
            while (envelope.Stage == stage && values.Count < limit) values.Add(envelope.Next());
            return (values.Count, values);
        }

        [Test]
        public void EachStageReachesItsTargetAtTheStatedTime(
            [Values(0f, 0.001f, 0.1f, 1.234f)] float time, [Values(0f, 0.3f, 1f)] float sustain)
        {
            var envelope = Create(time, time * 2f, sustain, time * 3f);
            envelope.GateOn();

            var (attack, attackValues) = RunStage(ref envelope);
            Assert.That(attack, Is.EqualTo(envelope.Updates(time)), "attack updates");
            Assert.That(attackValues[attack - 1], Is.EqualTo(1f), "attack ends at 1");
            for (int i = 0; i < attack - 1; i++) Assert.That(attackValues[i], Is.LessThan(1f));
            Assert.That(envelope.Stage, Is.EqualTo(EnvelopeStage.Decay));

            var (decay, decayValues) = RunStage(ref envelope);
            Assert.That(decay, Is.EqualTo(envelope.Updates(time * 2f)), "decay updates");
            Assert.That(decayValues[decay - 1], Is.EqualTo(sustain), "decay ends at sustain");
            foreach (float v in decayValues) Assert.That(v, Is.InRange(sustain, 1f));
            Assert.That(envelope.Stage, Is.EqualTo(EnvelopeStage.Sustain));

            for (int i = 0; i < 100; i++) Assert.That(envelope.Next(), Is.EqualTo(sustain));

            envelope.GateOff();
            var (release, releaseValues) = RunStage(ref envelope);
            Assert.That(release, Is.EqualTo(envelope.Updates(time * 3f)), "release updates");
            Assert.That(releaseValues[release - 1], Is.EqualTo(0f), "release ends at 0");
            Assert.That(envelope.Stage, Is.EqualTo(EnvelopeStage.Idle));
            Assert.That(envelope.Next(), Is.EqualTo(0f));

            // Within one control block of the stated time: the rounding to whole updates.
            Assert.That(Math.Abs(attack / UpdateRate - Math.Max(time, 1 / UpdateRate)), Is.LessThanOrEqualTo(1 / UpdateRate));
        }

        /// <summary>The largest step of a full-scale segment: its first one.</summary>
        static float FirstStep(float attack, float release, bool isAttack)
        {
            var envelope = Create(attack, 0.1f, 1f, release);
            envelope.GateOn();
            if (isAttack) return envelope.Next();
            while (envelope.Stage != EnvelopeStage.Sustain) envelope.Next();
            envelope.GateOff();
            return 1f - envelope.Next();
        }

        [Test]
        public void ReleaseFromAnyStageIsContinuousAndEndsOnTime([Values(5, 60, 200, 400)] int gateOffAfter)
        {
            const float attack = 0.05f, decay = 0.1f, sustain = 0.4f, release = 0.2f;
            var envelope = Create(attack, decay, sustain, release);
            envelope.GateOn();
            float last = 0f;
            for (int i = 0; i < gateOffAfter; i++) last = envelope.Next();
            EnvelopeStage stageAtGateOff = envelope.Stage;
            envelope.GateOff();

            float largest = FirstStep(attack, release, false) + 1e-6f;
            var (updates, values) = RunStage(ref envelope);
            Assert.That(Math.Abs(values[0] - last), Is.LessThanOrEqualTo(largest), $"jump at gate off in {stageAtGateOff}");
            Assert.That(values[0], Is.LessThanOrEqualTo(last), "release does not rise");
            for (int i = 1; i < values.Count; i++) Assert.That(values[i], Is.LessThanOrEqualTo(values[i - 1]));
            Assert.That(updates, Is.EqualTo(envelope.Updates(release)), $"release updates from {stageAtGateOff}");
            Assert.That(values[updates - 1], Is.EqualTo(0f));
        }

        [Test]
        public void SustainChangeDuringDecayIsContinuousAndKeepsTheDecayTime()
        {
            var envelope = Create(0f, 0.2f, 0.1f, 0.2f);
            envelope.GateOn();
            envelope.Next();
            Assert.That(envelope.Stage, Is.EqualTo(EnvelopeStage.Decay));
            float last = 0f;
            for (int i = 0; i < 50; i++) last = envelope.Next();
            envelope.sustainLevel = 0.9f;
            var (updates, values) = RunStage(ref envelope);
            Assert.That(updates + 50, Is.EqualTo(envelope.Updates(0.2f)), "decay end moved");
            Assert.That(values[values.Count - 1], Is.EqualTo(0.9f));
            Assert.That(Math.Abs(values[0] - last), Is.LessThan(0.05f), "jump when the sustain level changed");
            Assert.That(envelope.Next(), Is.EqualTo(0.9f));
        }

        [Test]
        public void RetriggerFromNonZeroIsContinuous([Values(EnvelopeStage.Attack, EnvelopeStage.Decay, EnvelopeStage.Sustain, EnvelopeStage.Release)] EnvelopeStage from)
        {
            const float attack = 0.05f, decay = 0.1f, sustain = 0.4f, release = 0.2f;
            var envelope = Create(attack, decay, sustain, release);
            envelope.GateOn();
            float last = 0f;
            switch (from)
            {
                case EnvelopeStage.Attack: for (int i = 0; i < 30; i++) last = envelope.Next(); break;
                case EnvelopeStage.Decay: for (int i = 0; i < 100; i++) last = envelope.Next(); break;
                case EnvelopeStage.Sustain: for (int i = 0; i < 400; i++) last = envelope.Next(); break;
                default:
                    for (int i = 0; i < 400; i++) envelope.Next();
                    envelope.GateOff();
                    for (int i = 0; i < 50; i++) last = envelope.Next();
                    break;
            }
            Assert.That(envelope.Stage, Is.EqualTo(from));
            Assert.That(last, Is.GreaterThan(0f));

            envelope.GateOn();
            float first = envelope.Next();
            float largest = FirstStep(attack, release, true) + 1e-6f;
            Assert.That(first, Is.GreaterThanOrEqualTo(last), "retrigger does not drop");
            Assert.That(first - last, Is.LessThanOrEqualTo(largest), "retrigger step");
            var (updates, values) = RunStage(ref envelope);
            Assert.That(updates + 1, Is.EqualTo(envelope.Updates(attack)), "attack from non-zero takes the attack time");
            Assert.That(values[values.Count - 1], Is.EqualTo(1f));
        }
    }

    public class LfoTests
    {
        const float UpdateRate = 1500f;

        static float[] Render(LfoShape shape, float hz, int updates)
        {
            var lfo = new Lfo();
            lfo.Init(UpdateRate);
            lfo.shape = shape;
            lfo.SetRate(hz);
            var output = new float[updates];
            for (int i = 0; i < updates; i++) output[i] = lfo.Next();
            return output;
        }

        [Test]
        public void RateAndRange([Values(LfoShape.Sine, LfoShape.Triangle)] LfoShape shape, [Values(0.5f, 2f, 7f, 20f)] float hz)
        {
            float[] values = Render(shape, hz, (int)UpdateRate * 60);
            double measured = SignalAnalysis.EstimateFrequency(values, UpdateRate);
            Assert.That(Math.Abs(measured - hz) / hz, Is.LessThan(0.001), $"measured {measured:F5} Hz");
            float min = float.MaxValue, max = float.MinValue;
            foreach (float v in values) { min = Math.Min(min, v); max = Math.Max(max, v); }
            Assert.That(min, Is.GreaterThanOrEqualTo(-1f));
            Assert.That(max, Is.LessThanOrEqualTo(1f));
            // The phase is sampled once per update, so a peak can be missed by half an update.
            float reach = 1f - 2.5f * hz / UpdateRate;
            Assert.That(max, Is.GreaterThan(reach));
            Assert.That(min, Is.LessThan(-reach));
            Assert.That(values[0], Is.EqualTo(0f).Within(1e-6f), "starts at 0");
            Assert.That(values[1], Is.GreaterThan(0f), "rising");
        }
    }

    public class LinearSmootherTests
    {
        const float UpdateRate = 1500f;

        [Test]
        public void ReachesTargetExactlyWithoutOvershoot([Values(0f, 0.1f, -3f)] float from, [Values(0.7f, -0.2f, 20000f)] float to,
            [Values(0.002f, 0.05f, 0.333f)] float seconds)
        {
            var smoother = new LinearSmoother();
            smoother.Init(UpdateRate, seconds, from);
            smoother.SetTarget(to);
            int n = (int)Math.Round(seconds * UpdateRate);
            float previous = from;
            for (int i = 1; i < n; i++)
            {
                float v = smoother.Next();
                Assert.That(v, Is.Not.EqualTo(to), $"reached at update {i} of {n}");
                if (to > from) { Assert.That(v, Is.GreaterThanOrEqualTo(previous)); Assert.That(v, Is.LessThan(to)); }
                else { Assert.That(v, Is.LessThanOrEqualTo(previous)); Assert.That(v, Is.GreaterThan(to)); }
                previous = v;
            }
            Assert.That(smoother.Next(), Is.EqualTo(to), $"after {n} updates");
            Assert.That(smoother.IsMoving, Is.False);
            Assert.That(smoother.Next(), Is.EqualTo(to));
        }

        [Test]
        public void ZeroTimeJumpsAndRetargetStartsFromCurrentValue()
        {
            var smoother = new LinearSmoother();
            smoother.Init(UpdateRate, 0f, 0f);
            smoother.SetTarget(5f);
            Assert.That(smoother.Value, Is.EqualTo(5f));

            smoother.SetTime(0.1f);
            smoother.SetTarget(0f);
            for (int i = 0; i < 50; i++) smoother.Next();
            float middle = smoother.Value;
            smoother.SetTarget(10f);
            float first = smoother.Next();
            Assert.That(first, Is.GreaterThan(middle));
            for (int i = 1; i < 149; i++) smoother.Next();
            Assert.That(smoother.Value, Is.Not.EqualTo(10f));
            Assert.That(smoother.Next(), Is.EqualTo(10f));
        }
    }
}
