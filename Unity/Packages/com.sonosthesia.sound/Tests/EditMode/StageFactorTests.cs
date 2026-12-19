// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 6 plan §5.4: M1's spike S2, M2 to M5).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;
using Debug = UnityEngine.Debug;
using D = Sonosthesia.Sound.Engine.WavetableDestination;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// A note's own envelopes (sound phase 6): stage factors on the breakpoint envelope (M2) and
    /// the ADSR (M4), on the wavetable instrument's notes (M3) and the subtractive synth's (M4),
    /// and absolute per-voice values (M5). Offline, through the Burst-compiled renderers.
    /// </summary>
    public unsafe class StageFactorTests
    {
        const int Sr = 48000;
        const float Rate = Sr / 32f;

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        WavetableTestBank _bank;

        [OneTimeSetUp]
        public void BuildTables() => _bank = new WavetableTestBank("Basics", "Vowels", "Harmonic Sweep");

        [OneTimeTearDown]
        public void FreeTables() => _bank?.Dispose();

        // ================================================================== the breakpoint envelope (M2)

        static BreakpointEnvelope Envelope(params (float time, float level, float curve)[] points)
        {
            var e = new BreakpointEnvelope();
            e.Init(Rate);
            e.SetCount(points.Length);
            for (int i = 0; i < points.Length; i++) e.SetPoint(i, points[i].time, points[i].level, points[i].curve);
            return e;
        }

        /// <summary>Attack 0.1 s to 1, decay 0.2 s to a sustain of 0.4, release 0.3 s to 0.</summary>
        static BreakpointEnvelope Adsr()
        {
            var e = Envelope((0f, 0f, 0f), (0.1f, 1f, 0.3f), (0.2f, 0.4f, -0.2f), (0.3f, 0f, 0.5f));
            e.SetSustain(2);
            return e;
        }

        /// <summary>The updates the attack, the decay and the release take, with the given factors set before the gate.</summary>
        static (int attack, int decay, int release) StageUpdates(float a, float d, float r)
        {
            BreakpointEnvelope e = Adsr();
            e.SetStageFactors(a, d, r, 0f, 0f);
            e.GateOn();
            int attack = 0, decay = 0, release = 0;
            while (e.TargetPoint == 1) { e.Next(); attack++; }
            // The decay ends when the sustain's level is reached.
            while (e.Value != 0.4f) { e.Next(); decay++; }
            e.GateOff();
            while (e.IsActive) { e.Next(); release++; }
            return (attack, decay, release);
        }

        [Test, Category("P6M2")]
        public void EachStageTakesItsTimeTimesTwoToItsFactor([Values(-6f, -3f, -1f, 0f, 0.5f, 1f, 3f)] float octaves)
        {
            var (a0, d0, r0) = StageUpdates(0f, 0f, 0f);
            Assert.That((a0, d0, r0), Is.EqualTo((150, 300, 450)), "the patch's times");
            float scale = math.exp2(octaves);
            int Expected(float seconds) => Math.Max(1, (int)Math.Round(seconds * scale * Rate));
            Assert.That(StageUpdates(octaves, 0f, 0f), Is.EqualTo((Expected(0.1f), 300, 450)), "attack");
            Assert.That(StageUpdates(0f, octaves, 0f), Is.EqualTo((150, Expected(0.2f), 450)), "decay");
            Assert.That(StageUpdates(0f, 0f, octaves), Is.EqualTo((150, 300, Expected(0.3f))), "release");
        }

        [Test, Category("P6M2")]
        public void FactorsAreClampedToSixOctaves()
        {
            Assert.That(StageUpdates(9f, 0f, 0f).attack, Is.EqualTo(150 * 64));
            Assert.That(StageUpdates(0f, 0f, -9f).release, Is.EqualTo((int)Math.Round(0.3 / 64 * Rate)));
        }

        /// <summary>The value at the middle of a one-second segment of curve 0, bent.</summary>
        static float Middle(bool release, float bend)
        {
            var e = Envelope((0f, release ? 1f : 0f, 0f), (1f, 1f, 0f), (1f, 0f, 0f));
            if (release) e.SetSustain(1);
            e.SetStageFactors(0f, 0f, 0f, release ? 0f : bend, release ? bend : 0f);
            e.GateOn();
            if (release)
            {
                for (int i = 0; i < 1600; i++) e.Next();
                e.GateOff();
            }
            float v = 0f;
            for (int i = 0; i < 750; i++) v = e.Next();
            return v;
        }

        [Test, Category("P6M2")]
        public void BendsBendTheAttackAndTheReleaseOnly()
        {
            Assert.That(Middle(false, 0f), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(Middle(false, 1f), Is.LessThan(0.1f), "an attack bent up is slow at first");
            Assert.That(Middle(false, -1f), Is.GreaterThan(0.9f), "an attack bent down is fast at first");
            Assert.That(Middle(true, 0f), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(Middle(true, 1f), Is.GreaterThan(0.9f), "a release bent up falls slowly at first");
            Assert.That(Middle(true, -1f), Is.LessThan(0.1f), "a release bent down falls fast at first");
            // The decay keeps its own curve whatever the bends.
            BreakpointEnvelope a = Adsr(), b = Adsr();
            b.SetStageFactors(0f, 0f, 0f, 0f, 2f);
            a.GateOn();
            b.GateOn();
            for (int i = 0; i < 600; i++) Assert.That(b.Next(), Is.EqualTo(a.Next()), "update " + i);
            Assert.That(Envelope((0f, 0f, 0f), (1f, 1f, 0.7f)).EffectiveCurve(1, EnvelopeSegmentStage.Attack), Is.EqualTo(0.7f));
            var c = Envelope((0f, 0f, 0f), (1f, 1f, 0.7f));
            c.SetStageFactors(0f, 0f, 0f, 2f, 0f);
            Assert.That(c.EffectiveCurve(1, EnvelopeSegmentStage.Attack), Is.EqualTo(1f), "the sum is clamped to 1");
        }

        [Test, Category("P6M2")]
        public void ALoopTurnsAtItsDecayTime([Values(-1f, 0f, 1f)] float octaves)
        {
            // Points 2 and 3 loop: 0.04 s back to 2, 0.06 s to 3 (whole updates at every factor, so no rounding at half an update).
            var e = Envelope((0f, 0f, 0f), (0.01f, 1f, 0f), (0.04f, 0.2f, 0.3f), (0.06f, 0.9f, -0.4f), (0.1f, 0.5f, 0f), (0.3f, 0f, 0f));
            e.SetLoop(2, 3);
            e.SetSustain(4);
            e.SetStageFactors(0f, octaves, 0f, 0f, 0f);
            e.GateOn();
            var arrivals = new List<int>();
            int last = e.TargetPoint;
            for (int i = 0; i < 20000 && arrivals.Count < 12; i++)
            {
                e.Next();
                if (e.TargetPoint == 3 && last == 2) arrivals.Add(i);
                last = e.TargetPoint;
            }
            int period = arrivals[11] - arrivals[10];
            int expected = (int)Math.Round(0.04 * Math.Pow(2, octaves) * Rate) + (int)Math.Round(0.06 * Math.Pow(2, octaves) * Rate);
            Assert.That(period, Is.EqualTo(expected));
            Assert.That(arrivals[11] - arrivals[1], Is.EqualTo(10 * expected), "no drift");
        }

        [Test, Category("P6M2")]
        public void NeutralFactorsChangeNothing()
        {
            var a = Envelope((0.02f, 0.1f, 0f), (0.03f, 1f, 0.4f), (0.05f, 0.2f, -0.6f), (0.04f, 0.8f, 0.2f), (0.1f, 0.5f, 0f), (0.2f, 0f, -0.3f));
            a.SetLoop(2, 3);
            a.SetSustain(4);
            BreakpointEnvelope b = a;
            a.GateOn();
            b.GateOn();
            for (int i = 0; i < 3000; i++)
            {
                if (i == 40) { a.SetPoint(3, 0.06f, 0.7f, 0.1f); b.SetPoint(3, 0.06f, 0.7f, 0.1f); }
                if (i == 900) { a.GateOff(); b.GateOff(); }
                b.SetStageFactors(0f, 0f, 0f, 0f, 0f);
                Assert.That(BitConverter.SingleToInt32Bits(b.Next()), Is.EqualTo(BitConverter.SingleToInt32Bits(a.Next())), "update " + i);
            }
            Assert.That(b.HasStageFactors, Is.False);
        }

        /// <summary>
        /// Spike S2: a stage's time changed in the middle of a segment. The value goes on from where
        /// it was, at the same place along the curve, and the step at the change is no larger than
        /// the steps either side would give at the new speed, plus rounding to a whole update.
        /// </summary>
        [Test, Category("P6M2"), Category("P6Spike")]
        public void ATimeChangedMidSegmentKeepsThePlaceAndHasNoStep([Values(-3f, -1f, 1f, 3f)] float octaves, [Values(-1f, 0f, 0.6f)] float curve)
        {
            var e = Envelope((0f, 0f, 0f), (1f, 1f, curve), (0.5f, 0.3f, 0f));
            e.SetSustain(2);
            e.GateOn();
            var values = new List<float> { 0f };
            const int change = 600;
            for (int i = 0; i < change; i++) values.Add(e.Next());
            e.SetStageFactors(octaves, 0f, 0f, 0f, 0f);
            int updates = change;
            while (e.TargetPoint == 1) { values.Add(e.Next()); updates++; }
            int expected = change + (int)Math.Round((1500 - change) * Math.Pow(2, octaves));
            Assert.That(Math.Abs(updates - expected), Is.LessThanOrEqualTo(2), $"{updates} updates, {expected} expected");
            float before = Math.Abs(values[change] - values[change - 1]);
            float at = Math.Abs(values[change + 1] - values[change]);
            float after = Math.Abs(values[change + 2] - values[change + 1]);
            // A whole update of rounding at most: at the new speed, one more step's worth.
            float bound = Math.Max(before, after) * 1.5f + 1e-6f;
            Debug.Log(Inv($"P6 S2 time {octaves:+0;-0} oct, curve {curve}: steps before {before:E3}, at the change {at:E3}, after {after:E3} (ratio to the larger {at / Math.Max(before, after):F2})"));
            Assert.That(at, Is.LessThanOrEqualTo(bound));
            // The same place along the curve: the value after the change is where the curve would be at the same share of the segment.
            double u = change / 1500.0;
            double k = BreakpointEnvelope.CurveExponent * curve;
            double shape = Math.Abs(k) < 1e-3 ? u : (Math.Exp(k * u) - 1) / (Math.Exp(k) - 1);
            Assert.That(values[change], Is.EqualTo((float)shape).Within(1e-5f));
        }

        /// <summary>Spike S2: a bend changed in the middle of a segment re-aims the rest from the value, with no jump.</summary>
        [Test, Category("P6M2"), Category("P6Spike")]
        public void ABendChangedMidSegmentReaimsFromTheValue([Values(-1f, 1f)] float bend)
        {
            var e = Envelope((0f, 0f, 0f), (1f, 1f, 0f), (0.5f, 0.3f, 0f));
            e.SetSustain(2);
            e.GateOn();
            var values = new List<float> { 0f };
            const int change = 600;
            for (int i = 0; i < change; i++) values.Add(e.Next());
            e.SetStageFactors(0f, 0f, 0f, bend, 0f);
            int updates = change;
            while (e.TargetPoint == 1) { values.Add(e.Next()); updates++; }
            Assert.That(updates, Is.EqualTo(1500), "the time is kept");
            float regular = values[change] - values[change - 1];
            float at = values[change + 1] - values[change];
            Debug.Log(Inv($"P6 S2 bend {bend:+0;-0}: step before {regular:E3}, at the change {at:E3} (ratio {at / regular:F2}); a straight segment's step is {1f / 1500:E3}"));
            Assert.That(at, Is.GreaterThan(0f), "it keeps rising");
            // The step of a segment of the new curve from this value over the 900 updates left: what that curve gives at its start anyway.
            double k = BreakpointEnvelope.CurveExponent * bend;
            double first = (1 - values[change]) * (Math.Exp(k / 900) - 1) / (Math.Exp(k) - 1);
            Debug.Log(Inv($"P6 S2 bend {bend:+0;-0}: the new curve's own first step {first:E3}"));
            Assert.That(at, Is.EqualTo((float)first).Within(1e-6f));
        }

        [Test, Category("P6M2")]
        public void AReleaseFactorDuringTheReleaseScalesWhatIsLeft([Values(-1f, 1f)] float octaves)
        {
            var e = Envelope((0f, 0f, 0f), (0.01f, 1f, 0f), (1f, 0f, 0f));
            e.SetSustain(1);
            e.GateOn();
            for (int i = 0; i < 100; i++) e.Next();
            e.GateOff();
            for (int i = 0; i < 500; i++) e.Next();
            float value = e.Value;
            e.SetStageFactors(0f, 0f, octaves, 0f, 0f);
            float next = e.Next();
            Assert.That(Math.Abs(next - value), Is.LessThan(3f / 1500f), "no jump: a step at the new speed at most");
            int rest = 1;
            while (e.IsActive) { e.Next(); rest++; }
            Assert.That(rest, Is.EqualTo((int)Math.Round(1000 * Math.Pow(2, octaves))).Within(2));
            Assert.That(e.SegmentStage, Is.EqualTo(EnvelopeSegmentStage.Release));
        }

        [Test, Category("P6M2")]
        public void StagesAreAttackThenDecayThenRelease()
        {
            var e = Envelope((0f, 0f, 0f), (0.01f, 1f, 0f), (0.01f, 0.5f, 0f), (0.01f, 0.8f, 0f), (0.01f, 0f, 0f));
            e.SetSustain(3);
            e.GateOn();
            Assert.That(e.SegmentStage, Is.EqualTo(EnvelopeSegmentStage.Attack));
            while (e.TargetPoint == 1) e.Next();
            Assert.That(e.SegmentStage, Is.EqualTo(EnvelopeSegmentStage.Decay));
            while (e.TargetPoint == 2) e.Next();
            Assert.That(e.SegmentStage, Is.EqualTo(EnvelopeSegmentStage.Decay), "every segment up to the sustain");
            e.GateOff();
            Assert.That(e.SegmentStage, Is.EqualTo(EnvelopeSegmentStage.Release));
            // A one-shot (no sustain, no loop): the gate off changes nothing, so everything after the attack is decay.
            var o = Envelope((0f, 0f, 0f), (0.01f, 1f, 0f), (0.5f, 0f, 0f));
            o.GateOn();
            while (o.TargetPoint == 1) o.Next();
            o.GateOff();
            Assert.That(o.SegmentStage, Is.EqualTo(EnvelopeSegmentStage.Decay));
        }

        // ================================================================== the ADSR (M4)

        static (int attack, int decay, int release) AdsrUpdates(float a, float d, float r)
        {
            var e = new AdsrEnvelope();
            e.Init(Rate);
            e.attackSeconds = 0.1f;
            e.decaySeconds = 0.2f;
            e.sustainLevel = 0.4f;
            e.releaseSeconds = 0.3f;
            e.Reset();
            e.GateOn();
            e.SetTimeScales(a, d, r);
            int attack = 0, decay = 0, release = 0;
            while (e.Stage == EnvelopeStage.Attack) { e.Next(); attack++; }
            while (e.Stage == EnvelopeStage.Decay) { e.Next(); decay++; }
            e.GateOff();
            while (e.Stage == EnvelopeStage.Release) { e.Next(); release++; }
            return (attack, decay, release);
        }

        [Test, Category("P6M4")]
        public void AdsrStagesTakeTheirTimesTimesTwoToTheirFactors([Values(-1f, 0f, 1f, 3f)] float octaves)
        {
            int Expected(float seconds) => Math.Max(1, (int)Math.Round(seconds * Math.Pow(2, octaves) * Rate));
            Assert.That(AdsrUpdates(octaves, 0f, 0f), Is.EqualTo((Expected(0.1f), 300, 450)));
            Assert.That(AdsrUpdates(0f, octaves, 0f), Is.EqualTo((150, Expected(0.2f), 450)));
            Assert.That(AdsrUpdates(0f, 0f, octaves), Is.EqualTo((150, 300, Expected(0.3f))));
        }

        [Test, Category("P6M4")]
        public void AnAdsrScaleChangedMidSegmentDoesNotJump()
        {
            var e = new AdsrEnvelope();
            e.Init(Rate);
            e.attackSeconds = 1f;
            e.Reset();
            e.GateOn();
            float v = 0f;
            for (int i = 0; i < 500; i++) v = e.Next();
            e.SetTimeScales(-1f, 0f, 0f);
            float next = e.Next();
            Assert.That(next - v, Is.GreaterThan(0f));
            Assert.That(next - v, Is.LessThan(0.01f));
            int rest = 1;
            while (e.Stage == EnvelopeStage.Attack) { e.Next(); rest++; }
            Assert.That(rest, Is.EqualTo(500).Within(1), "1000 updates left, halved");
        }

        // ================================================================== the wavetable instrument (M3)

        static WavetableSynthTests.Setup EnvelopeSetup()
        {
            var s = new WavetableSynthTests.Setup
            {
                [W.Osc1Position] = 0.4f, [W.Filter1Type] = (int)WavetableFilterType.LowPass12, [W.Filter1Cutoff] = 3000f,
                [W.VelocitySensitivity] = 1f,
            };
            Points(s, 3, (0f, 0f, 0f), (0.05f, 1f, 0.3f), (0.2f, 0.6f, -0.2f), (0.3f, 0f, 0.4f));
            s[W.Env4Sustain] = 3;
            // Envelope 1 on the cutoff, so a stage of it is heard.
            Points(s, 0, (0f, 0f, 0f), (0.1f, 1f, 0f), (0.3f, 0.2f, 0f), (0.4f, 0f, 0f));
            s[W.Env1Sustain] = 3;
            s[W.Route1Source] = (int)WavetableSource.Envelope1;
            s[W.Route1Destination] = (int)D.Filter1Cutoff;
            s[W.Route1Amount] = 0.25f;
            return s;
        }

        static void Points(WavetableSynthTests.Setup s, int envelope, params (float time, float level, float curve)[] points)
        {
            s[WavetableParameters.EnvelopeBase(envelope)] = points.Length;
            for (int p = 0; p < points.Length; p++)
            {
                W t = WavetableParameters.PointTime(envelope, p);
                s[t] = points[p].time;
                s[t + 1] = points[p].level;
                s[t + 2] = points[p].curve;
            }
        }

        static WavetableSynthTests.Setup Copy(WavetableSynthTests.Setup s)
        {
            var c = new WavetableSynthTests.Setup();
            foreach (var kv in s) c[kv.Key] = kv.Value;
            return c;
        }

        WavetableSynthTests.Render Run(WavetableSynthTests.Setup setup, List<SynthEvent> events, int frames = Sr) =>
            WavetableSynthTests.Run(_bank.Bank, setup, events, frames);

        static double MaxDifference(float[] a, float[] b)
        {
            double m = 0;
            for (int i = 0; i < a.Length; i++) m = Math.Max(m, Math.Abs(a[i] - b[i]));
            return m;
        }

        static double Peak(float[] a) => a.Max(x => Math.Abs((double)x));

        static List<SynthEvent> NoteWith(int offFrame, params (D d, float v)[] shape)
        {
            var e = new List<SynthEvent> { SynthEvent.NoteOn(0, 1, 57f, 0.9f) };
            foreach (var (d, v) in shape) e.Add(WavetableEvents.Voice(0, 1, d, v, 0));
            e.Add(SynthEvent.NoteOff(offFrame, 1));
            return e;
        }

        [Test, Category("P6M3")]
        public void AShapeSentWithTheNoteEqualsTheEditedPatch()
        {
            WavetableSynthTests.Setup setup = EnvelopeSetup();
            var shaped = Run(setup, NoteWith(24000,
                (D.Env4Attack, 1f), (D.Env4Decay, -1f), (D.Env4Release, 0.5f), (D.Env4AttackCurve, 0.4f), (D.Env4ReleaseCurve, -0.9f),
                (D.Env1Attack, -1f), (D.Env1Decay, 1f)));
            WavetableSynthTests.Setup edited = Copy(setup);
            edited[WavetableParameters.PointTime(3, 1)] = 0.1f;
            edited[WavetableParameters.PointTime(3, 1) + 2] = 0.7f;
            edited[WavetableParameters.PointTime(3, 2)] = 0.1f;
            edited[WavetableParameters.PointTime(3, 3)] = 0.3f * math.exp2(0.5f);
            edited[WavetableParameters.PointTime(3, 3) + 2] = -0.5f;
            edited[WavetableParameters.PointTime(0, 1)] = 0.05f;
            edited[WavetableParameters.PointTime(0, 2)] = 0.6f;
            var reference = Run(edited, NoteWith(24000));
            double difference = Math.Max(MaxDifference(shaped.left, reference.left), MaxDifference(shaped.right, reference.right));
            Debug.Log(Inv($"P6M3 a shape sent with the note against the edited patch: largest difference {difference:E2}, peak {Peak(reference.left):F3}"));
            Assert.That(Peak(reference.left), Is.GreaterThan(0.05));
            Assert.That(difference, Is.LessThan(1e-6), "in force from the first sample");
            Assert.That(MaxDifference(shaped.left, Run(setup, NoteWith(24000)).left), Is.GreaterThan(1e-3), "and it differs from the patch");
        }

        [Test, Category("P6M3")]
        public void AReleaseShapeSentBeforeTheNoteOffShapesThatRelease()
        {
            WavetableSynthTests.Setup setup = EnvelopeSetup();
            var events = new List<SynthEvent> { SynthEvent.NoteOn(0, 1, 57f, 0.9f), WavetableEvents.Voice(20000, 1, D.Env4Release, 1f, 0), SynthEvent.NoteOff(20000, 1) };
            var shaped = Run(setup, events);
            WavetableSynthTests.Setup edited = Copy(setup);
            edited[WavetableParameters.PointTime(3, 3)] = 0.6f;
            var reference = Run(edited, NoteWith(20000));
            Assert.That(MaxDifference(shaped.left, reference.left), Is.LessThan(1e-6));
        }

        [Test, Category("P6M3")]
        public void VelocityRoutedToAnAttackTimeEqualsTheEditedPatch()
        {
            WavetableSynthTests.Setup setup = EnvelopeSetup();
            setup[W.Route2Source] = (int)WavetableSource.Velocity;
            setup[W.Route2Destination] = (int)D.Env4Attack;
            // A whole amount is 6 octaves: 1/6 at velocity 0.9 is 0.9 octave.
            setup[W.Route2Amount] = 1f / 6f;
            var routed = Run(setup, NoteWith(24000));
            WavetableSynthTests.Setup edited = Copy(setup);
            edited[W.Route2Amount] = 0f;
            edited[WavetableParameters.PointTime(3, 1)] = 0.05f * math.exp2(0.9f * (1f / 6f) * 6f);
            var reference = Run(edited, NoteWith(24000));
            Assert.That(MaxDifference(routed.left, reference.left), Is.LessThan(1e-6));
        }

        [Test, Category("P6M3")]
        public void TwoNotesOfOnePatchTakeTheirOwnShapes()
        {
            WavetableSynthTests.Setup setup = EnvelopeSetup();
            List<VoiceEvent> Ends(params (D d, float v)[] second)
            {
                var e = new List<SynthEvent> { SynthEvent.NoteOn(0, 1, 57f, 0.9f), SynthEvent.NoteOn(0, 2, 64f, 0.9f) };
                foreach (var (d, v) in second) e.Add(WavetableEvents.Voice(0, 2, d, v, 0));
                // A change while both sound reaches the second note only.
                e.Add(WavetableEvents.Voice(4800, 2, D.Env4Release, 2f, 0));
                e.Add(SynthEvent.NoteOff(9600, 1));
                e.Add(SynthEvent.NoteOff(9600, 2));
                return Run(setup, e, 3 * Sr).voiceEvents.Where(v => v.kind == VoiceEventKind.Ended).ToList();
            }
            List<VoiceEvent> ends = Ends((D.Env4Attack, 2f));
            long end1 = ends.First(v => v.voiceId == 1).frame, end2 = ends.First(v => v.voiceId == 2).frame;
            // Note 1: 0.3 s of release after 9600; note 2: four times longer.
            Assert.That(end1 - 9600, Is.EqualTo(0.3 * Sr).Within(64));
            Assert.That(end2 - 9600, Is.EqualTo(1.2 * Sr).Within(64));
            List<VoiceEvent> plain = Ends();
            Assert.That(plain.First(v => v.voiceId == 1).frame, Is.EqualTo(end1), "note 1 is the same whatever note 2 does");
        }

        [Test, Category("P6M3")]
        public void ThePeakOfEnvelopeFourIsLevelAndOfTheOthersScalesThem()
        {
            WavetableSynthTests.Setup setup = EnvelopeSetup();
            var peak = Run(setup, NoteWith(24000, (D.Env4Peak, -0.4f)));
            var level = Run(setup, NoteWith(24000, (D.Level, -0.4f)));
            Assert.That(MaxDifference(peak.left, level.left), Is.LessThan(1e-6), "envelope 4's peak is added to Level");
            var both = Run(setup, NoteWith(24000, (D.Env4Peak, 0.5f), (D.Level, 0.25f)));
            var sum = Run(setup, NoteWith(24000, (D.Level, 0.75f)));
            Assert.That(MaxDifference(both.left, sum.left), Is.LessThan(1e-6), "the two add: no factor raises a note beyond what Level reaches");
            // Envelope 1's peak at -0.5 halves what its route moves.
            var halved = Run(setup, NoteWith(24000, (D.Env1Peak, -0.5f)));
            WavetableSynthTests.Setup half = Copy(setup);
            half[W.Route1Amount] = 0.125f;
            Assert.That(MaxDifference(halved.left, Run(half, NoteWith(24000)).left), Is.LessThan(1e-5));
        }

        [Test, Category("P6M3")]
        public void TheVoiceReportsItsFactors()
        {
            WavetableSynth* s = WavetableSynth.Create(Sr);
            var buffers = new float[512];
            try
            {
                // No bank: the oscillators read nothing, the envelopes run as ever.
                s->Enqueue(SynthEvent.NoteOn(0, 7, 60f, 1f));
                s->Enqueue(WavetableEvents.Voice(0, 7, D.Env2Decay, -2f, 0));
                s->Enqueue(WavetableEvents.Voice(0, 7, D.Env3ReleaseCurve, 9f, 0));
                fixed (float* b = buffers) WavetableSynthBurst.RenderStereo(s, b, b + 256, 256);
                WavetableVoice v = s->Voice(0);
                Assert.That(v.HasStageFactors);
                Assert.That(v.Modulation(D.Env2Decay), Is.EqualTo(-2f));
                Assert.That(v.Modulation(D.Env3ReleaseCurve), Is.EqualTo(2f), "clamped to the offset's limit");
                Assert.That(v.EnvelopeOf(1).DecayScale, Is.EqualTo(0.25f));
            }
            finally { WavetableSynth.Destroy(s); }
        }

        // ================================================================== the subtractive synth (M4)

        static List<SynthEvent> SubtractivePatch(float attack = 0.05f, float decay = 0.2f, float release = 0.3f,
            float filterAttack = 0.1f, float filterDecay = 0.3f, float filterRelease = 0.4f)
        {
            SynthEvent Set(P p, float v) => SynthEvent.SetParameter(0, p, v);
            return new List<SynthEvent>
            {
                Set(P.MasterGainDb, 0f), Set(P.Osc1Shape, 0f), Set(P.CutoffHz, 800f), Set(P.Resonance, 0.3f), Set(P.FilterEnvOctaves, 2f),
                Set(P.AmpAttack, attack), Set(P.AmpDecay, decay), Set(P.AmpSustain, 0.6f), Set(P.AmpRelease, release),
                Set(P.FilterAttack, filterAttack), Set(P.FilterDecay, filterDecay), Set(P.FilterSustain, 0.3f), Set(P.FilterRelease, filterRelease),
            };
        }

        /// <summary>Notes start after the parameters set at frame 0 have finished their glide.</summary>
        const long Start = 4800;

        static float[] RenderSubtractive(List<SynthEvent> events, int frames = Sr) => OfflineRenderer.RenderStereo(events, frames).left;

        static List<SynthEvent> SubtractiveNote(List<SynthEvent> patch, long off, params (ModDestination d, float v)[] shape)
        {
            var e = new List<SynthEvent>(patch) { SynthEvent.NoteOn(Start, 1, 50f, 0.8f) };
            foreach (var (d, v) in shape) e.Add(SynthEvent.VoiceParameter(Start, 1, d, v, 0));
            e.Add(SynthEvent.NoteOff(off, 1));
            return e;
        }

        [Test, Category("P6M4")]
        public void ASubtractiveShapeEqualsTheEditedPatch()
        {
            float[] shaped = RenderSubtractive(SubtractiveNote(SubtractivePatch(), 24000,
                (ModDestination.AmpAttack, 1f), (ModDestination.AmpDecay, -1f), (ModDestination.AmpRelease, 1f),
                (ModDestination.FilterAttack, -1f), (ModDestination.FilterDecay, 1f), (ModDestination.FilterRelease, -1f)));
            float[] reference = RenderSubtractive(SubtractiveNote(SubtractivePatch(0.1f, 0.1f, 0.6f, 0.05f, 0.6f, 0.2f), 24000));
            double difference = MaxDifference(shaped, reference);
            Debug.Log(Inv($"P6M4 a subtractive shape against the edited patch: largest difference {difference:E2}"));
            Assert.That(Peak(reference), Is.GreaterThan(0.05));
            Assert.That(difference, Is.LessThan(1e-6));
            Assert.That(MaxDifference(shaped, RenderSubtractive(SubtractiveNote(SubtractivePatch(), 24000))), Is.GreaterThan(1e-3));
        }

        [Test, Category("P6M4")]
        public void ASubtractiveSlotFromVelocityToTheAttackEqualsTheEditedPatch()
        {
            List<SynthEvent> patch = SubtractivePatch();
            patch.Add(SynthEvent.SetParameter(0, SubtractiveParameters.SlotSource(0), (float)ModSource.Velocity));
            patch.Add(SynthEvent.SetParameter(0, SubtractiveParameters.SlotDestination(0), (float)ModDestination.AmpAttack));
            // 1/6 of 6 octaves at velocity 0.8: 0.8 octave.
            patch.Add(SynthEvent.SetParameter(0, SubtractiveParameters.SlotAmount(0), 1f / 6f));
            float[] routed = RenderSubtractive(SubtractiveNote(patch, 24000));
            float[] reference = RenderSubtractive(SubtractiveNote(SubtractivePatch(0.05f * math.exp2(0.8f)), 24000));
            Assert.That(MaxDifference(routed, reference), Is.LessThan(1e-6));
        }

        [Test, Category("P6M4")]
        public void TheFilterEnvelopesPeakScalesIt()
        {
            float[] peak = RenderSubtractive(SubtractiveNote(SubtractivePatch(), 24000, (ModDestination.FilterPeak, -0.5f)));
            List<SynthEvent> half = SubtractivePatch();
            half.Add(SynthEvent.SetParameter(0, P.FilterEnvOctaves, 1f));
            Assert.That(MaxDifference(peak, RenderSubtractive(SubtractiveNote(half, 24000))), Is.LessThan(1e-5));
        }

        // ================================================================== accuracy (M9)

        /// <summary>
        /// One oscillator, no filter, envelope 4 straight lines: attack 80 ms to 1, decay 50 ms to a
        /// sustain of 0.5, release 200 ms to 0. Straight lines make each time readable on the output.
        /// </summary>
        static WavetableSynthTests.Setup LinearSetup()
        {
            var s = new WavetableSynthTests.Setup { [W.Filter1Type] = 0, [W.Filter2Type] = 0, [W.VelocitySensitivity] = 0f };
            Points(s, 3, (0f, 0f, 0f), (0.08f, 1f, 0f), (0.05f, 0.5f, 0f), (0.2f, 0f, 0f));
            s[W.Env4Sustain] = 3;
            return s;
        }

        /// <summary>The output's envelope: the peak of each window of 64 frames, both channels, by window start.</summary>
        static float[] Peaks(float[] left, float[] right, int window)
        {
            var peaks = new float[left.Length / window];
            for (int w = 0; w < peaks.Length; w++)
            {
                float p = 0f;
                for (int i = w * window; i < (w + 1) * window; i++) p = Math.Max(p, Math.Max(Math.Abs(left[i]), Math.Abs(right[i])));
                peaks[w] = p;
            }
            return peaks;
        }

        /// <summary>
        /// M9 (plan done-when 5): attack, decay and release measured on rendered notes against the
        /// factors asked for, −3 to +3 octaves. Each time is read where the output's envelope crosses
        /// 90 % of the way through its stage; the expected time is 0.9 of the stage's time times 2^x.
        /// Within 1.5 ms (a control update, the amplitude's ramp over it, the 64-frame window) plus 1 %.
        /// </summary>
        [Test, Category("P6M9")]
        public void MeasuredTimesFollowTheFactors()
        {
            const int window = 64;
            const long off = 72000;
            double ms(long frames) => frames * 1000.0 / Sr;
            var lines = new List<string>();
            double worst = 0;
            foreach (StageFactor factor in new[] { StageFactor.Attack, StageFactor.Decay, StageFactor.Release })
                for (int x = -3; x <= 3; x++)
                {
                    var events = new List<SynthEvent>
                    {
                        SynthEvent.NoteOn(0, 1, 81f, 1f),
                        WavetableEvents.Voice(0, 1, WavetableParameters.StageDestination(3, factor), x, 0),
                        SynthEvent.NoteOff(off, 1),
                    };
                    var r = Run(LinearSetup(), events, 4 * Sr);
                    float[] env = Peaks(r.left, r.right, window);
                    // The held level: the sustain's, read just before the note-off.
                    float held = env[(int)(off / window) - 2];
                    float peak = env.Take((int)(off / window)).Max();
                    double scale = Math.Pow(2, x);
                    double expected, measured;
                    if (factor == StageFactor.Attack)
                    {
                        expected = 0.9 * 80 * scale;
                        measured = ms(window * Array.FindIndex(env, v => v >= 0.9f * peak));
                    }
                    else if (factor == StageFactor.Decay)
                    {
                        // From the peak (reached at 80 ms) down to the sustain: 90 % of the way at 0.9 D.
                        int top = Array.FindIndex(env, v => v >= 0.999f * peak);
                        float target = peak - 0.9f * (peak - held);
                        int k = top;
                        while (k < env.Length && env[k] > target) k++;
                        expected = 80 + 0.9 * 50 * scale;
                        measured = ms(window * (long)k);
                    }
                    else
                    {
                        int k = (int)(off / window);
                        while (k < env.Length && env[k] > 0.1f * held) k++;
                        expected = 0.9 * 200 * scale;
                        measured = ms(window * (long)k - off);
                    }
                    double error = measured - expected;
                    worst = Math.Max(worst, Math.Abs(error) - 0.01 * expected);
                    lines.Add(Inv($"{factor} {x:+0;-0;0} oct: expected {expected:F1} ms, measured {measured:F1} ms ({error:+0.0;-0.0} ms)"));
                    Assert.That(Math.Abs(error), Is.LessThanOrEqualTo(1.5 + 0.01 * expected), lines[lines.Count - 1]);
                }
            Debug.Log("P6M9 accuracy of the times:\n" + string.Join("\n", lines));
        }

        // ================================================================== absolute values (M5)

        static List<SynthEvent> AbsoluteNote(int destination, float value)
        {
            var e = NoteWith(30000);
            e.Insert(1, SynthEvent.VoiceValue(0, 1, destination, value, 0));
            return e;
        }

        static IEnumerable<TestCaseData> WavetableAbsolutes()
        {
            yield return new TestCaseData(D.Filter1Cutoff, 1500f, new[] { (W.Filter1Cutoff, 1500f) });
            yield return new TestCaseData(D.Cutoff, 900f, new[] { (W.Filter1Cutoff, 900f), (W.Filter2Cutoff, 900f) });
            yield return new TestCaseData(D.Osc1Position, 0.8f, new[] { (W.Osc1Position, 0.8f) });
            yield return new TestCaseData(D.Position, 0.1f, new[] { (W.Osc1Position, 0.1f), (W.Osc2Position, 0.1f), (W.Osc3Position, 0.1f) });
            yield return new TestCaseData(D.Level, 0.4f, new[] { (W.AmpLevel, 0.4f) });
            yield return new TestCaseData(D.Pan, -0.6f, new[] { (W.Pan, -0.6f) });
            yield return new TestCaseData(D.Osc1Pitch, 7f, new[] { (W.Osc1Pitch, 7f) });
            yield return new TestCaseData(D.Filter1Resonance, 0.7f, new[] { (W.Filter1Resonance, 0.7f) });
            yield return new TestCaseData(D.Osc1Warp, 0.5f, new[] { (W.Osc1Warp, (float)WarpMode.Bend), (W.Osc1WarpAmount, 0.5f) });
        }

        [Test, Category("P6M5"), TestCaseSource(nameof(WavetableAbsolutes))]
        public void AnAbsoluteValueEqualsThePatchsValue(D destination, float value, (W p, float v)[] patch)
        {
            WavetableSynthTests.Setup setup = EnvelopeSetup();
            WavetableSynthTests.Setup edited = Copy(setup);
            foreach (var (p, v) in patch) edited[p] = v;
            // Warp's mode is a choice, not a destination: both renders take it.
            if (destination == D.Osc1Warp) setup[W.Osc1Warp] = (float)WarpMode.Bend;
            var absolute = Run(setup, AbsoluteNote((int)destination, value));
            var reference = Run(edited, NoteWith(30000));
            double difference = Math.Max(MaxDifference(absolute.left, reference.left), MaxDifference(absolute.right, reference.right));
            Assert.That(difference, Is.LessThan(1e-6), destination.ToString());
            var plain = Run(setup, NoteWith(30000));
            // Both channels: the pan is a balance, so a pan to the left leaves the left channel as it was.
            Assert.That(Math.Max(MaxDifference(absolute.left, plain.left), MaxDifference(absolute.right, plain.right)), Is.GreaterThan(1e-4), "and it differs from the patch");
        }

        [Test, Category("P6M5")]
        public void AnAbsolutePitchIsTheNotesPitch()
        {
            var absolute = Run(EnvelopeSetup(), AbsoluteNote((int)D.Pitch, 64f));
            var events = NoteWith(30000);
            events[0] = SynthEvent.NoteOn(0, 1, 64f, 0.9f);
            Assert.That(MaxDifference(absolute.left, Run(EnvelopeSetup(), events).left), Is.LessThan(1e-6));
        }

        [Test, Category("P6M5")]
        public void RoutesAndOffsetsAddToAnAbsoluteValue()
        {
            WavetableSynthTests.Setup setup = EnvelopeSetup();
            List<SynthEvent> events = AbsoluteNote((int)D.Filter1Cutoff, 1000f);
            events.Insert(2, WavetableEvents.Voice(0, 1, D.Filter1Cutoff, 1f, 0));
            WavetableSynthTests.Setup edited = Copy(setup);
            edited[W.Filter1Cutoff] = 1000f;
            List<SynthEvent> offset = NoteWith(30000, (D.Filter1Cutoff, 1f));
            Assert.That(MaxDifference(Run(setup, events).left, Run(edited, offset).left), Is.LessThan(1e-6), "the offset (and Envelope 1's route) on the absolute base");
        }

        [Test, Category("P6M5")]
        public void AnAbsoluteStageFactorIsTheNotesBase()
        {
            WavetableSynthTests.Setup setup = EnvelopeSetup();
            List<SynthEvent> events = AbsoluteNote((int)D.Env4Attack, 0.5f);
            events.Insert(2, WavetableEvents.Voice(0, 1, D.Env4Attack, 0.5f, 0));
            Assert.That(MaxDifference(Run(setup, events).left, Run(setup, NoteWith(30000, (D.Env4Attack, 1f))).left), Is.LessThan(1e-6));
        }

        [Test, Category("P6M5")]
        public void ClearingAnAbsoluteValueReturnsToThePatch()
        {
            WavetableSynthTests.Setup setup = EnvelopeSetup();
            setup[W.Filter1Type] = 0;
            List<SynthEvent> events = AbsoluteNote((int)D.Level, 0.3f);
            events.Add(SynthEvent.ClearVoiceValue(12000, 1, (int)D.Level));
            float[] cleared = Run(setup, events).left, plain = Run(setup, NoteWith(30000)).left;
            double before = 0, after = 0;
            for (int i = 4800; i < 11000; i++) before = Math.Max(before, Math.Abs(cleared[i] - plain[i]));
            // The next update at or after 12000, and one block of ramp.
            for (int i = 12000 + 64; i < Sr; i++) after = Math.Max(after, Math.Abs(cleared[i] - plain[i]));
            Assert.That(before, Is.GreaterThan(1e-3));
            Assert.That(after, Is.LessThan(1e-6));
        }

        [Test, Category("P6M5")]
        public void AnAbsoluteValueRampsFromThePatchs()
        {
            WavetableSynth* s = WavetableSynth.Create(Sr);
            var buffer = new float[64];
            try
            {
                s->Initialise(W.Pan, 0.2f);
                s->Enqueue(SynthEvent.NoteOn(0, 3, 60f, 1f));
                // 320 frames: ten updates from 0.2 to -0.8.
                s->Enqueue(SynthEvent.VoiceValue(0, 3, (int)D.Pan, -0.8f, 320));
                var pans = new List<float>();
                fixed (float* b = buffer)
                    for (int k = 0; k < 12; k++)
                    {
                        WavetableSynthBurst.RenderStereo(s, b, b + 32, 32);
                        pans.Add(s->Voice(0).State.pan);
                    }
                Assert.That(pans[0], Is.EqualTo(0.1f).Within(1e-5f), "one step of ten at the first update");
                Assert.That(pans[9], Is.EqualTo(-0.8f).Within(1e-6f));
                Assert.That(pans[11], Is.EqualTo(-0.8f).Within(1e-6f));
                Assert.That(s->Voice(0).TryGetAbsolute(D.Pan, out float v) && v == -0.8f);
            }
            finally { WavetableSynth.Destroy(s); }
        }

        static IEnumerable<TestCaseData> SubtractiveAbsolutes()
        {
            yield return new TestCaseData(ModDestination.Cutoff, 2000f, P.CutoffHz, 2000f);
            yield return new TestCaseData(ModDestination.Resonance, 0.7f, P.Resonance, 0.7f);
            yield return new TestCaseData(ModDestination.Osc1Level, 0.4f, P.Osc1Level, 0.4f);
            yield return new TestCaseData(ModDestination.PulseWidth, 0.3f, P.PulseWidth, 0.3f);
        }

        [Test, Category("P6M5"), TestCaseSource(nameof(SubtractiveAbsolutes))]
        public void ASubtractiveAbsoluteValueEqualsThePatchsValue(ModDestination destination, float value, P parameter, float patchValue)
        {
            List<SynthEvent> patch = SubtractivePatch();
            patch.Add(SynthEvent.SetParameter(0, P.Osc1Shape, 1f));
            List<SynthEvent> absolute = SubtractiveNote(patch, 24000);
            absolute.Insert(absolute.Count - 1, SynthEvent.VoiceValue(Start, 1, (int)destination, value, 0));
            List<SynthEvent> edited = new List<SynthEvent>(patch) { SynthEvent.SetParameter(0, parameter, patchValue) };
            Assert.That(MaxDifference(RenderSubtractive(absolute), RenderSubtractive(SubtractiveNote(edited, 24000))), Is.LessThan(1e-6));
        }

        [Test, Category("P6M5")]
        public void SubtractiveLevelAndPanAreAGainAndAPosition()
        {
            List<SynthEvent> level = SubtractiveNote(SubtractivePatch(), 24000);
            level.Insert(level.Count - 1, SynthEvent.VoiceValue(Start, 1, (int)ModDestination.Level, 0.5f, 0));
            float[] offset = RenderSubtractive(SubtractiveNote(SubtractivePatch(), 24000, (ModDestination.Level, -0.5f)));
            Assert.That(MaxDifference(RenderSubtractive(level), offset), Is.LessThan(1e-6), "a gain of 0.5 is an offset of -0.5");
            List<SynthEvent> pan = SubtractiveNote(SubtractivePatch(), 24000, (ModDestination.Pan, 0.25f));
            pan.Insert(pan.Count - 1, SynthEvent.VoiceValue(Start, 1, (int)ModDestination.Pan, 0.25f, 0));
            var (l, r) = OfflineRenderer.RenderStereo(pan, Sr);
            var (ol, or) = OfflineRenderer.RenderStereo(SubtractiveNote(SubtractivePatch(), 24000, (ModDestination.Pan, 0.5f)), Sr);
            Assert.That(Math.Max(MaxDifference(l, ol), MaxDifference(r, or)), Is.LessThan(1e-6), "the offset adds to the absolute pan");
        }
    }
}
