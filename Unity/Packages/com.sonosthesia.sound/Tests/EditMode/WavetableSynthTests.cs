// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.6, M6).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using Debug = UnityEngine.Debug;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The wavetable synthesizer's voice (phase 5 plan §5.6, M6).</summary>
    public unsafe class WavetableSynthTests
    {
        const int Sr = 48000;
        const int Block = WavetableSynth.ControlBlockFrames;
        const float MinQ = 0.70710678f;
        const float QOctaves = 5.1438562f;

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        WavetableTestBank _bank;

        /// <summary>Bank slots: 0 Basics, 1 Vowels, 2 Harmonic Sweep.</summary>
        [OneTimeSetUp]
        public void BuildTables() => _bank = new WavetableTestBank("Basics", "Vowels", "Harmonic Sweep");

        [OneTimeTearDown]
        public void FreeTables() => _bank?.Dispose();

        /// <summary>Initial values, set with <see cref="WavetableSynth.Initialise"/> so they hold from the first sample. Master gain 0 dB unless named.</summary>
        public sealed class Setup : Dictionary<W, float> { }

        public struct Render
        {
            public float[] left, right;
            public List<VoiceEvent> voiceEvents;
        }

        public static Render Run(WavetableDescriptor[] bank, Setup setup, IEnumerable<SynthEvent> events, int frames, int hostBlock = 256)
        {
            var voiceEvents = new List<VoiceEvent>();
            var (left, right) = OfflineRenderer.RenderWavetable(events, frames, bank, hostBlock, Sr, voiceEvents: voiceEvents, setup: p =>
            {
                var s = (WavetableSynth*)p;
                s->Initialise(W.MasterGainDb, 0f);
                if (setup != null) foreach (var kv in setup) s->Initialise(kv.Key, kv.Value);
            });
            return new Render { left = left, right = right, voiceEvents = voiceEvents };
        }

        Render Run(Setup setup, IEnumerable<SynthEvent> events, int frames, int hostBlock = 256) => Run(_bank.Bank, setup, events, frames, hostBlock);

        static List<SynthEvent> Note(float pitch, float velocity, int offFrame, int id = 1) => new List<SynthEvent>
        {
            SynthEvent.NoteOn(0, id, pitch, velocity),
            SynthEvent.NoteOff(offFrame, id),
        };

        static float Hz(float pitch) => 440f * math.exp2((pitch - 69f) * (1f / 12f));

        // ------------------------------------------------------------------ parameters

        [Test, Category("P5M6")]
        public void ParameterTableIsComplete()
        {
            Array all = Enum.GetValues(typeof(W));
            Assert.That(all.Length, Is.EqualTo(WavetableParameters.Count));
            for (int p = 0; p < WavetableParameters.Count; p++) Assert.That(Enum.IsDefined(typeof(W), p), "no gap at " + p);
            Assert.That(Enum.GetValues(typeof(WavetableSource)).Length, Is.EqualTo(WavetableParameters.SourceCount));
            Assert.That(Enum.GetValues(typeof(WavetableDestination)).Length, Is.EqualTo(WavetableParameters.DestinationCount));
            Assert.That(Enum.GetValues(typeof(WavetableFilterType)).Length, Is.EqualTo(WavetableParameters.FilterTypeCount));
            Assert.That(WavetableParameters.SourceLabels().Length, Is.EqualTo(WavetableParameters.SourceCount));
            Assert.That(WavetableParameters.DestinationLabels().Length, Is.EqualTo(WavetableParameters.DestinationCount));

            // The group counts of plan §5.8.
            Assert.That(W.ModOscPitch - W.Osc1Table, Is.EqualTo(24));
            Assert.That(W.NoiseLevel - W.ModOscPitch, Is.EqualTo(11));
            Assert.That(W.Filter1Type - W.NoiseLevel, Is.EqualTo(5));
            Assert.That(W.Insert1Type - W.Filter1Type, Is.EqualTo(12));
            Assert.That(W.AmpLevel - W.Insert1Type, Is.EqualTo(8));
            Assert.That(W.Env1Points - W.AmpLevel, Is.EqualTo(3));
            Assert.That(W.Modulator1Kind - W.Env1Points, Is.EqualTo(112));
            Assert.That(W.Macro1 - W.Modulator1Kind, Is.EqualTo(96));
            Assert.That(W.Route1Source - W.Macro1, Is.EqualTo(8));
            Assert.That(W.UnisonVoices - W.Route1Source, Is.EqualTo(64));
            Assert.That(W.ChorusOn - W.UnisonVoices, Is.EqualTo(10));
            Assert.That(WavetableParameters.Count - (int)W.ChorusOn, Is.EqualTo(18));

            // The address helpers.
            Assert.That(WavetableParameters.Osc(2, W.Osc1PhaseRestart), Is.EqualTo(W.Osc3PhaseRestart));
            Assert.That(WavetableParameters.Filter(1, W.Filter1Level), Is.EqualTo(W.Filter2Level));
            Assert.That(WavetableParameters.Insert(1, W.Insert1Mix), Is.EqualTo(W.Insert2Mix));
            Assert.That(WavetableParameters.PointTime(3, 7), Is.EqualTo(W.Env4Point8Time));
            Assert.That(WavetableParameters.PointTime(0, 0) + 2, Is.EqualTo(W.Env1Point1Curve));
            Assert.That(WavetableParameters.Step(3, 15), Is.EqualTo(W.Modulator4Step16));
            Assert.That(WavetableParameters.RouteAmount(15), Is.EqualTo(W.Route16Amount));
            Assert.That(WavetableParameters.RouteScale(0), Is.EqualTo(W.Route1Scale));

            var ids = new HashSet<string>();
            for (int p = 0; p < WavetableParameters.Count; p++)
            {
                var parameter = (W)p;
                ParamSpec spec = WavetableParameters.Spec(parameter);
                ParamInfo info = WavetableParameters.Info(parameter);
                Assert.That(spec.max, Is.GreaterThan(spec.min), parameter.ToString());
                Assert.That(spec.defaultValue, Is.InRange(spec.min, spec.max), parameter.ToString());
                Assert.That(info.id, Is.EqualTo(parameter.ToString()));
                Assert.That(info.label, Is.Not.Empty, parameter.ToString());
                // The fallback of Info (the id as its label, in Output) is left to the master gain alone.
                if (parameter != W.MasterGainDb) Assert.That(info.group, Is.Not.EqualTo(ParamGroup.Output), parameter + " has its own entry");
                Assert.That(ids.Add(info.id));
                Assert.That(WavetableParameters.TryParse(info.id, out W parsed) && parsed == parameter);
                if (info.kind == ParamKind.Choice)
                    Assert.That(info.choices.Length, Is.EqualTo((int)(spec.max - spec.min) + 1), parameter + ": one label per value");
                if (info.taper == ParamTaper.Exponential) Assert.That(spec.min, Is.GreaterThan(0f), parameter.ToString());
            }
            Assert.That(WavetableParameters.Info(W.PitchBend).persist, Is.False);
            Assert.That(WavetableParameters.Info(W.ModWheel).persist, Is.False);
        }

        // ------------------------------------------------------------------ hand renders

        /// <summary>
        /// One note made by hand from the primitives, as the voice's loop computes it (plan M6):
        /// up to three oscillators per part at the given positions and start phases, a balance, two
        /// filters of the state variable types or off, <c>FilterSerial</c> and <c>FilterMix</c>,
        /// envelope 4 at its defaults, velocity sensitivity 1, level 1, centred, no detune.
        /// Returns the left channel (equal to the right).
        /// </summary>
        public sealed class Hand
        {
            public WavetableDescriptor[] bank;
            public float pitch = 60f, velocity = 0.8f;
            public int offFrame;
            public int parts = 1;
            public int[] table = { 0, 0, 0 };
            public float[] level = { 1f, 0f, 0f }, balance = { 0f, 0f, 0f }, oscPitch = { 0f, 0f, 0f };
            public float position = 0f, positionSpread = 0f;
            public WavetableFilterType type1 = WavetableFilterType.Off, type2 = WavetableFilterType.Off;
            public float cutoff1 = 8000f, cutoff2 = 1000f, resonance1, resonance2, level1 = 1f, level2 = 1f;
            public float serial, mix = 0.5f;

            public Setup ToSetup()
            {
                var s = new Setup
                {
                    [W.UnisonVoices] = parts, [W.UnisonDetuneCents] = 0f, [W.UnisonSpread] = 0f, [W.UnisonPositionSpread] = positionSpread,
                    [W.Filter1Type] = (int)type1, [W.Filter2Type] = (int)type2,
                    [W.Filter1Cutoff] = cutoff1, [W.Filter2Cutoff] = cutoff2, [W.Filter1Resonance] = resonance1, [W.Filter2Resonance] = resonance2,
                    [W.Filter1Level] = level1, [W.Filter2Level] = level2, [W.FilterSerial] = serial, [W.FilterMix] = mix,
                };
                for (int j = 0; j < 3; j++)
                {
                    s[WavetableParameters.Osc(j, W.Osc1Table)] = table[j];
                    s[WavetableParameters.Osc(j, W.Osc1Level)] = level[j];
                    s[WavetableParameters.Osc(j, W.Osc1Balance)] = balance[j];
                    s[WavetableParameters.Osc(j, W.Osc1Pitch)] = oscPitch[j];
                    s[WavetableParameters.Osc(j, W.Osc1Position)] = position;
                }
                return s;
            }

            static float Filter(ref StateVariableFilter f, WavetableFilterType type, float x)
            {
                if (type == WavetableFilterType.Off) return x;
                f.Next(x + 1e-18f, out float low, out float band, out float high);
                return type == WavetableFilterType.LowPass12 ? low : type == WavetableFilterType.BandPass ? band : type == WavetableFilterType.HighPass ? high : low + high;
            }

            public float[] Render(int frames)
            {
                var y = new float[frames];
                var osc = new WavetableOscillator[parts * 3];
                var f1 = new StateVariableFilter[parts];
                var f2 = new StateVariableFilter[parts];
                for (int k = 0; k < parts; k++)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        ref WavetableOscillator o = ref osc[3 * k + j];
                        o.Init(Sr);
                        o.SetTable(bank[table[j]]);
                        o.Reset(k / (float)parts);
                    }
                    f1[k].Init(Sr);
                    f1[k].SetCoefficients(cutoff1, MinQ * math.exp2(resonance1 * QOctaves));
                    f2[k].Init(Sr);
                    f2[k].SetCoefficients(cutoff2, MinQ * math.exp2(resonance2 * QOctaves));
                }
                var env = new BreakpointEnvelope();
                env.Init(Sr / (float)Block);
                env.endsAtZero = true;
                env.SetCount(4);
                env.SetSustain(2);
                env.SetPoint(0, 0f, 0f, 0f);
                env.SetPoint(1, 0.005f, 1f, 0f);
                env.SetPoint(2, 0.2f, 0.8f, 0f);
                env.SetPoint(3, 0.2f, 0f, 0f);
                env.GateOn();
                float unisonGain = parts == 1 ? 1f : math.rsqrt(parts);
                float g1 = (1f - serial) * math.min(1f, 2f - 2f * mix);
                float g2 = (1f - serial) * math.min(1f, 2f * mix) + serial;
                float ampTo = 0f;
                for (int start = 0; start < frames; start += Block)
                {
                    if (start >= offFrame && env.Gate) env.GateOff();
                    float ampFrom = ampTo;
                    ampTo = env.Next() * 1f * (1f - 1f + 1f * velocity);
                    for (int k = 0; k < parts; k++)
                    {
                        float factor = SubtractiveVoice.UnisonFactor(k, parts);
                        for (int j = 0; j < 3; j++)
                            osc[3 * k + j].SetBlock(Hz(pitch + 0.01f * 0f * factor + oscPitch[j]), position + positionSpread * factor, 0f);
                    }
                    int n = Math.Min(Block, frames - start);
                    for (int i = 0; i < n; i++)
                    {
                        float ramp = (i + 1) * (1f / Block);
                        float amp = (ampFrom + (ampTo - ampFrom) * ramp) * unisonGain;
                        float sum = 0f;
                        for (int k = 0; k < parts; k++)
                        {
                            float in1 = 0f, in2 = 0f;
                            for (int j = 0; j < 3; j++)
                            {
                                if (level[j] == 0f) continue;
                                float s = osc[3 * k + j].Next(ramp) * level[j];
                                in1 += s - s * balance[j];
                                in2 += s * balance[j];
                            }
                            float y1 = Filter(ref f1[k], type1, in1) * level1;
                            float y2 = Filter(ref f2[k], type2, in2 + serial * y1) * level2;
                            sum += (g1 * y1 + g2 * y2) * amp * 1f;
                        }
                        y[start + i] = sum;
                    }
                }
                return y;
            }
        }

        static void AssertClose(float[] actual, float[] expected, float tolerance, string what)
        {
            double worst = 0;
            int at = -1, first = -1;
            for (int i = 0; i < expected.Length; i++)
            {
                double d = Math.Abs(actual[i] - expected[i]);
                if (first < 0 && d > 1e-6) first = i;
                if (d > worst) { worst = d; at = i; }
            }
            Debug.Log(Inv($"P5M6 {what}: largest difference from the hand render {worst:E2} at frame {at} (first above 1e-6 at {first}), peak {expected.Max(Math.Abs):F3}"));
            Assert.That(worst, Is.LessThanOrEqualTo(tolerance), what);
        }

        [Test, Category("P5M6")]
        public void BasicsAtPositionZeroThroughOpenFiltersIsTheOscillatorTimesTheEnvelope()
        {
            int frames = Sr;
            var hand = new Hand { bank = _bank.Bank, offFrame = Sr / 2, type1 = WavetableFilterType.Off };
            Render r = Run(hand.ToSetup(), Note(hand.pitch, hand.velocity, hand.offFrame), frames);
            float[] expected = hand.Render(frames);
            AssertClose(r.left, expected, 1e-6f, "Basics at position 0, filters off");
            Assert.That(r.right, Is.EqualTo(r.left));
            Assert.That(expected.Max(Math.Abs), Is.GreaterThan(0.5f));
            // The envelope's release ends the note: the voice ends and the last frames are silent.
            Assert.That(r.voiceEvents.Any(e => e.kind == VoiceEventKind.Ended && e.voiceId == 1));
            Assert.That(r.left.Skip(frames - 1000).Max(Math.Abs), Is.EqualTo(0f));
        }

        [Test, Category("P5M6")]
        public void FilterSerialMatchesHandRenders([Values(0f, 0.5f, 1f)] float serial, [Values(0.5f, 0.25f)] float mix)
        {
            int frames = Sr / 2;
            var hand = new Hand
            {
                bank = _bank.Bank, offFrame = Sr / 4, pitch = 55f,
                table = new[] { 0, 1, 0 }, level = new[] { 1f, 0.5f, 0f }, balance = new[] { 0f, 1f, 0f }, oscPitch = new[] { 0f, 7f, 0f },
                position = 0.66f,
                type1 = WavetableFilterType.LowPass12, cutoff1 = 1500f, resonance1 = 0.4f,
                type2 = WavetableFilterType.BandPass, cutoff2 = 800f, resonance2 = 0.6f, level2 = 0.8f,
                serial = serial, mix = mix,
            };
            Render r = Run(hand.ToSetup(), Note(hand.pitch, hand.velocity, hand.offFrame), frames);
            // The engine runs under Burst, the hand render in Mono: through the resonant filters their
            // rounding parts from about frame 160 and grows to about -78 dB below the peak (M6). A
            // fault of logic shows at once and at the signal's own size.
            float[] expected = hand.Render(frames);
            AssertClose(r.left, expected, 1e-3f * expected.Max(Math.Abs), Inv($"serial {serial}, mix {mix}"));
        }

        [Test, Category("P5M6")]
        public void FilterMixTakesEachFilterAloneAtItsEnds()
        {
            int frames = Sr / 4;
            Setup Make(float mix, float level1, float level2) => new Setup
            {
                [W.Osc1Position] = 0.66f, [W.Osc2Level] = 0.7f, [W.Osc2Table] = 1, [W.Osc2Balance] = 1f, [W.Osc1Balance] = 0.3f,
                [W.Filter1Type] = (int)WavetableFilterType.LowPass24, [W.Filter1Cutoff] = 900f, [W.Filter1Resonance] = 0.5f,
                [W.Filter2Type] = (int)WavetableFilterType.HighPass, [W.Filter2Cutoff] = 2000f,
                [W.FilterMix] = mix, [W.Filter1Level] = level1, [W.Filter2Level] = level2,
            };
            List<SynthEvent> note = Note(57f, 1f, frames / 2);
            Assert.That(Run(Make(0f, 1f, 1f), note, frames).left, Is.EqualTo(Run(Make(0.5f, 1f, 0f), note, frames).left), "mix 0: filter 1 alone");
            Assert.That(Run(Make(1f, 1f, 1f), note, frames).left, Is.EqualTo(Run(Make(0.5f, 0f, 1f), note, frames).left), "mix 1: filter 2 alone");
            float[] both = Run(Make(0.5f, 1f, 1f), note, frames).left, one = Run(Make(0f, 1f, 1f), note, frames).left;
            Assert.That(both, Is.Not.EqualTo(one));
        }

        [Test, Category("P5M6")]
        public void FilterTypeChangeClearsItsState()
        {
            // A ringing low-pass (Q 25 at 200 Hz) whose input stops; then its type changes to band-pass,
            // which uses the same state: cleared, the output falls to the anti-denormal floor at once.
            int t0 = 8192, t1 = t0 + 1024, frames = t1 + 4096;
            var setup = new Setup
            {
                [W.Osc1Position] = 0.66f, [W.Filter1Type] = (int)WavetableFilterType.LowPass12, [W.Filter1Cutoff] = 200f, [W.Filter1Resonance] = 1f,
            };
            var events = Note(45f, 1f, frames + 1);
            events.Add(WavetableEvents.Ramp(t0, W.Osc1Level, 0f, 0));
            events.Add(WavetableEvents.Set(t1, W.Filter1Type, (int)WavetableFilterType.BandPass));
            Render r = Run(setup, events, frames);
            float ringing = r.left.Skip(t0 + 3 * Block).Take(t1 - t0 - 3 * Block).Max(Math.Abs);
            float after = r.left.Skip(t1 + Block).Max(Math.Abs);
            Debug.Log(Inv($"P5M6 type change: ringing before {ringing:E3}, after {after:E3}"));
            Assert.That(ringing, Is.GreaterThan(1e-2f));
            Assert.That(after, Is.LessThan(1e-12f));
        }

        [Test, Category("P5M6")]
        public void EveryFilterTypeChangeAtFullResonanceStaysFinite()
        {
            int step = Sr / 10, frames = step * WavetableParameters.FilterTypeCount * 3;
            var setup = new Setup
            {
                [W.Osc1Position] = 0.66f, [W.NoiseLevel] = 0.3f, [W.Osc2Level] = 1f, [W.Osc2Table] = 2, [W.Osc2Balance] = 0.5f,
                [W.Filter1Resonance] = 1f, [W.Filter2Resonance] = 1f, [W.Filter1Cutoff] = 300f, [W.Filter2Cutoff] = 3000f, [W.FilterSerial] = 0.5f,
                [W.UnisonVoices] = 2,
            };
            var events = new List<SynthEvent> { SynthEvent.NoteOn(0, 1, 40f, 1f), SynthEvent.NoteOn(0, 2, 52f, 1f) };
            int k = 0;
            for (int t = step; t < frames; t += step, k++)
            {
                events.Add(WavetableEvents.Set(t, W.Filter1Type, k % WavetableParameters.FilterTypeCount));
                events.Add(WavetableEvents.Set(t, W.Filter2Type, (k * 3 + 1) % WavetableParameters.FilterTypeCount));
            }
            Render r = Run(setup, events, frames);
            Assert.That(r.left.All(float.IsFinite) && r.right.All(float.IsFinite));
            Debug.Log(Inv($"P5M6 every type change at resonance 1: peak {r.left.Max(Math.Abs):F2} (no limiter, master 0 dB)"));
        }

        // ------------------------------------------------------------------ engine

        /// <summary>A sequence with steals, releases, overlapping notes and parameter moves, for the engine checks.</summary>
        public static List<SynthEvent> Sequence(int frames)
        {
            var e = new List<SynthEvent>();
            for (int n = 0; n < 12; n++)
            {
                int on = 1500 * n + 7 * n;
                e.Add(SynthEvent.NoteOn(on, n + 1, 48 + 3 * n, 0.5f + 0.04f * n));
                e.Add(SynthEvent.NoteOff(on + 20000 + 333 * n, n + 1));
            }
            e.Add(WavetableEvents.Ramp(4001, W.Osc1Position, 0.9f, 9000));
            e.Add(WavetableEvents.Set(9999, W.Filter1Type, (int)WavetableFilterType.LowPass24));
            e.Add(WavetableEvents.Ramp(12345, W.Filter1Cutoff, 900f, 3000));
            e.Add(WavetableEvents.Set(15000, W.Filter2Type, (int)WavetableFilterType.Comb));
            e.Add(WavetableEvents.Set(15000, W.Osc2Balance, 1f));
            e.Add(WavetableEvents.Set(frames / 2, W.PitchBend, 0.5f));
            e.Add(WavetableEvents.Ramp(20000, W.PositionAmount, 0.4f, 6000));
            // M8: offsets on sounding notes (one ramped, one at once), one in a release, one to no note; an expression, a macro and the wheel.
            e.Add(WavetableEvents.Voice(3000, 3, WavetableDestination.Filter1Cutoff, -1f, 2400));
            e.Add(WavetableEvents.Voice(9100, 7, WavetableDestination.Pitch, 0.5f, 0));
            e.Add(WavetableEvents.Voice(21000, 1, WavetableDestination.Osc2Level, -0.3f, 800));
            e.Add(WavetableEvents.Voice(21000, 99, WavetableDestination.Pan, 0.5f, 0));
            e.Add(SynthEvent.Expression(6100, 5, NoteExpression.X, 0.8f));
            e.Add(WavetableEvents.Ramp(8000, W.Macro1, 1f, 4000));
            e.Add(WavetableEvents.Set(16000, W.ModWheel, 0.6f));
            return e;
        }

        public static Setup SequenceSetup() => new Setup
        {
            [W.Osc2Level] = 0.6f, [W.Osc2Table] = 1, [W.Osc2Warp] = (int)WarpMode.Sync, [W.Osc2WarpAmount] = 0.4f, [W.Osc2Pitch] = 12f,
            [W.NoiseLevel] = 0.1f, [W.NoiseColour] = -0.5f, [W.UnisonVoices] = 2, [W.UnisonPositionSpread] = 0.2f,
            [W.Filter2Cutoff] = 1200f, [W.Filter2Resonance] = 0.5f, [W.Filter2KeyTrack] = 1f,
            // M7: every audio-rate modulation, feedback and both inserts, at moderate amounts.
            [W.ModOscPitch] = 7f, [W.RingTarget] = 0, [W.RingAmount] = 0.25f, [W.PhaseTarget] = 1, [W.PhaseAmount] = 0.08f,
            [W.FilterFmTarget] = 1, [W.FilterFmAmount] = 0.2f, [W.FeedbackAmount] = 0.3f, [W.FeedbackBalance] = 0.5f,
            [W.Insert1Type] = (int)InsertType.Drive, [W.Insert1Place] = (int)InsertPlace.AfterFilters, [W.Insert1Amount] = 0.3f,
            [W.Insert2Type] = (int)InsertType.Crush, [W.Insert2Place] = (int)InsertPlace.Feedback, [W.Insert2Amount] = 0.5f,
            // M8: two modulators (one per note, one free and synced), envelope 1, and six routes, two scaled.
            [W.Modulator1Kind] = (int)ModulatorKind.Lfo, [W.Modulator1Shape] = (int)LfoShape.Triangle, [W.Modulator1Rate] = 3f, [W.Modulator1Trigger] = (int)ModulatorTrigger.Note,
            [W.Modulator2Kind] = (int)ModulatorKind.Steps, [W.Modulator2Sync] = 1f, [W.Modulator2Division] = (int)SyncDivision.Eighth, [W.Modulator2Steps] = 3,
            [W.Modulator2Glide] = 0.5f, [W.Modulator2Step1] = 1f, [W.Modulator2Step2] = -0.5f, [W.Modulator2Step3] = 0.2f, [W.Tempo] = 100f,
            [W.Env1Point3Level] = 0.3f, [W.Macro1] = 0.2f,
            [W.Route1Source] = (int)WavetableSource.Envelope1, [W.Route1Destination] = (int)WavetableDestination.Filter1Cutoff, [W.Route1Amount] = 0.15f,
            [W.Route2Source] = (int)WavetableSource.Modulator1, [W.Route2Destination] = (int)WavetableDestination.Osc1Position, [W.Route2Amount] = 0.1f,
            [W.Route3Source] = (int)WavetableSource.Modulator2, [W.Route3Scale] = (int)WavetableSource.Macro1, [W.Route3Destination] = (int)WavetableDestination.Pan, [W.Route3Amount] = 0.6f,
            [W.Route4Source] = (int)WavetableSource.NoteX, [W.Route4Destination] = (int)WavetableDestination.Pitch, [W.Route4Amount] = 0.02f,
            [W.Route5Source] = (int)WavetableSource.Velocity, [W.Route5Scale] = (int)WavetableSource.Random, [W.Route5Destination] = (int)WavetableDestination.Level, [W.Route5Amount] = -0.2f,
            [W.Route6Source] = (int)WavetableSource.ModWheel, [W.Route6Destination] = (int)WavetableDestination.FeedbackAmount, [W.Route6Amount] = 0.3f,
            // M9: every effect and the EQ, at moderate settings.
            [W.ChorusOn] = 1f, [W.ChorusMix] = 0.3f, [W.DelayOn] = 1f, [W.DelayTimeSeconds] = 0.15f, [W.DelayMix] = 0.2f,
            [W.ReverbOn] = 1f, [W.ReverbMix] = 0.2f, [W.EqOn] = 1f, [W.EqLowGainDb] = 3f, [W.EqMidHz] = 1200f, [W.EqMidGainDb] = -4f, [W.EqHighGainDb] = 2f,
        };

        [Test, Category("P5M6")]
        public void OutputDoesNotDependOnTheHostBlock()
        {
            int frames = Sr;
            List<SynthEvent> events = Sequence(frames);
            Render reference = Run(SequenceSetup(), events, frames, 256);
            foreach (int host in new[] { 37, 64, 1024 })
            {
                Render other = Run(SequenceSetup(), events, frames, host);
                Assert.That(other.left, Is.EqualTo(reference.left), "left, host " + host);
                Assert.That(other.right, Is.EqualTo(reference.right), "right, host " + host);
                Assert.That(other.voiceEvents.Select(v => v.ToString()), Is.EqualTo(reference.voiceEvents.Select(v => v.ToString())), "events, host " + host);
            }
            Assert.That(reference.left.All(float.IsFinite));
            Assert.That(reference.voiceEvents.Count(v => v.kind == VoiceEventKind.Stolen), Is.GreaterThan(0));
        }

        [Test, Category("P5M6")]
        public void SameSeedSameOutputOtherSeedOtherNoise()
        {
            int frames = Sr / 4;
            var setup = new Setup { [W.NoiseLevel] = 1f, [W.Osc1Level] = 0f, [W.Osc1PhaseRestart] = 0f };
            List<SynthEvent> note = Note(60f, 1f, frames);
            var a = OfflineRenderer.RenderWavetable(note, frames, _bank.Bank, seed: 3, setup: p => Init(p, setup));
            var b = OfflineRenderer.RenderWavetable(note, frames, _bank.Bank, seed: 3, setup: p => Init(p, setup));
            var c = OfflineRenderer.RenderWavetable(note, frames, _bank.Bank, seed: 4, setup: p => Init(p, setup));
            Assert.That(a.left, Is.EqualTo(b.left));
            Assert.That(a.left, Is.Not.EqualTo(c.left));
        }

        static void Init(IntPtr p, Setup setup)
        {
            var s = (WavetableSynth*)p;
            foreach (var kv in setup) s->Initialise(kv.Key, kv.Value);
        }

        [Test, Category("P5M6")]
        public void NoteStartsOnItsExactFrame([Values(37, 256)] int hostBlock)
        {
            int frames = 4096, on = 1001;
            var events = new List<SynthEvent> { SynthEvent.NoteOn(on, 1, 60f, 1f) };
            Render r = Run(new Setup { [W.Osc1Position] = 0.66f, [W.Osc1PhaseRestart] = 1f }, events, frames, hostBlock);
            int first = Array.FindIndex(r.left, s => s != 0f);
            Assert.That(first, Is.EqualTo(on));
            Assert.That(r.voiceEvents.First().frame, Is.EqualTo(on));
        }

        [Test, Category("P5M6")]
        public void NinthNoteStealsTheOldestAndStartsInTheSpareSlot()
        {
            int frames = Sr / 2, ninth = 8 * 2000 + 3;
            var events = new List<SynthEvent>();
            for (int n = 0; n < 8; n++) events.Add(SynthEvent.NoteOn(n * 2000, n + 1, 50 + n, 0.8f));
            events.Add(SynthEvent.NoteOn(ninth, 9, 70, 0.8f));
            Render r = Run(new Setup(), events, frames);
            VoiceEvent stolen = r.voiceEvents.Single(v => v.kind == VoiceEventKind.Stolen);
            Assert.That(stolen.voiceId, Is.EqualTo(1));
            Assert.That(stolen.frame, Is.EqualTo(ninth));
            Assert.That(stolen.otherVoiceId, Is.EqualTo(9));
            VoiceEvent started = r.voiceEvents.Single(v => v.kind == VoiceEventKind.Started && v.voiceId == 9);
            Assert.That(started.frame, Is.EqualTo(ninth), "the new note sounds from its own frame");
            Assert.That(started.slot, Is.Not.EqualTo(stolen.slot), "in the spare slot");
            VoiceEvent ended = r.voiceEvents.Single(v => v.kind == VoiceEventKind.Ended && v.voiceId == 1);
            Assert.That(ended.frame, Is.EqualTo(ninth + (int)math.round(WavetableSynth.StealFadeSeconds * Sr)));
        }

        [Test, Category("P5M6")]
        public void RenderDoesNotAllocate()
        {
            WavetableSynth* s = WavetableSynth.Create(Sr);
            var bank = (WavetableDescriptor*)UnsafeUtility.Malloc(sizeof(WavetableDescriptor) * WavetableParameters.TableSlots, 16, Allocator.Persistent);
            var buffers = new NativeFloats(512);
            try
            {
                UnsafeUtility.MemClear(bank, sizeof(WavetableDescriptor) * WavetableParameters.TableSlots);
                for (int i = 0; i < _bank.Bank.Length; i++) bank[i] = _bank.Bank[i];
                s->SetBank(bank);
                foreach (var kv in SequenceSetup()) s->Initialise(kv.Key, kv.Value);
                List<SynthEvent> events = Sequence(Sr);
                events.Sort((a, b) => a.time.CompareTo(b.time));
                IntPtr synth = (IntPtr)s, memory = (IntPtr)buffers.Pointer;
                int next = 0;
                void Blocks()
                {
                    var ws = (WavetableSynth*)synth;
                    var left = (float*)memory;
                    for (int b = 0; b < 90; b++)
                    {
                        long end = ws->Frame + 256;
                        while (next < events.Count && events[next].time < end) ws->Enqueue(events[next++]);
                        WavetableSynthBurst.RenderStereo(ws, left, left + 256, 256);
                        ws->ConsumeVoiceEvents(ws->SortReadyVoiceEvents());
                    }
                }
                Blocks();
                Assert.That(() => Blocks(), UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
            }
            finally
            {
                WavetableSynth.Destroy(s);
                UnsafeUtility.Free(bank, Allocator.Persistent);
                buffers.Dispose();
            }
        }

        // ------------------------------------------------------------------ modes

        /// <summary>Renders a synthesizer the test owns up to an engine frame.</summary>
        static void RenderTo(WavetableSynth* s, long frame, float* left, float* right)
        {
            while (s->Frame < frame)
            {
                int n = (int)Math.Min(256, frame - s->Frame);
                WavetableSynthBurst.RenderStereo(s, left, right, n);
            }
        }

        static VoiceState Sounding(WavetableSynth* s, out int count)
        {
            count = 0;
            VoiceState found = default;
            for (int v = 0; v < WavetableSynth.SlotCount; v++)
            {
                VoiceState st = s->VoiceStateAt(v);
                if ((st.flags & VoiceFlags.Active) == 0) continue;
                count++;
                found = st;
            }
            return found;
        }

        [Test, Category("P5M6")]
        public void MonoAndLegatoShareOneVoiceAndReturnToTheNoteHeld([Values(WavetableVoiceMode.Mono, WavetableVoiceMode.Legato)] WavetableVoiceMode mode)
        {
            WavetableSynth* s = WavetableSynth.Create(Sr);
            var buffers = new NativeFloats(512);
            float* l = buffers.Pointer, r = buffers.Pointer + 256;
            try
            {
                s->Initialise(W.VoiceMode, (int)mode);
                bool legato = mode == WavetableVoiceMode.Legato;
                int t1 = Sr / 2, t2 = Sr, t3 = 3 * Sr / 2;
                s->Enqueue(SynthEvent.NoteOn(0, 1, 60f, 0.9f));
                s->Enqueue(SynthEvent.NoteOn(t1, 2, 67f, 0.7f));
                s->Enqueue(SynthEvent.NoteOff(t2, 2));
                s->Enqueue(SynthEvent.NoteOff(t3, 1));

                RenderTo(s, t1, l, r);
                VoiceState first = Sounding(s, out int count);
                Assert.That(count, Is.EqualTo(1));
                Assert.That(first.stage, Is.EqualTo(EnvelopeStage.Sustain));

                RenderTo(s, t1 + 2 * Block, l, r);
                VoiceState second = Sounding(s, out count);
                Assert.That(count, Is.EqualTo(1), "one voice for both notes");
                Assert.That(second.voiceId, Is.EqualTo(2));
                Assert.That(second.pitch, Is.EqualTo(67f));
                Assert.That(second.stage, Is.EqualTo(legato ? EnvelopeStage.Sustain : EnvelopeStage.Attack), legato ? "legato keeps the envelope" : "mono restarts it");
                Assert.That(s->HeldNotes, Is.EqualTo(2));

                RenderTo(s, t2 + 2 * Block, l, r);
                VoiceState back = Sounding(s, out count);
                Assert.That(count, Is.EqualTo(1));
                Assert.That(back.voiceId, Is.EqualTo(1), "the note still held sounds again");
                Assert.That(back.pitch, Is.EqualTo(60f));
                Assert.That(back.stage, Is.EqualTo(legato ? EnvelopeStage.Sustain : EnvelopeStage.Attack));

                RenderTo(s, t3 + 2 * Block, l, r);
                VoiceState released = Sounding(s, out count);
                Assert.That(released.stage, Is.EqualTo(EnvelopeStage.Release));
                Assert.That(s->HeldNotes, Is.EqualTo(0));

                // The events read as notes: 1 starts, ends at t1, 2 starts at t1, and so on.
                int ready = s->SortReadyVoiceEvents();
                var events = new List<VoiceEvent>();
                for (int i = 0; i < ready; i++) events.Add(s->ReadyVoiceEvent(i));
                Assert.That(events.Any(e => e.kind == VoiceEventKind.Ended && e.voiceId == 1 && e.frame == t1));
                Assert.That(events.Any(e => e.kind == VoiceEventKind.Started && e.voiceId == 2 && e.frame == t1));
                Assert.That(events.Any(e => e.kind == VoiceEventKind.Started && e.voiceId == 1 && e.frame == t2));
                Assert.That(events.Any(e => e.kind == VoiceEventKind.Released && e.voiceId == 1 && e.frame == t3));
            }
            finally
            {
                WavetableSynth.Destroy(s);
                buffers.Dispose();
            }
        }

        [Test, Category("P5M6")]
        public void GlideMovesThePitchOverItsTimeInEveryMode([Values(WavetableVoiceMode.Poly, WavetableVoiceMode.Mono, WavetableVoiceMode.Legato)] WavetableVoiceMode mode)
        {
            WavetableSynth* s = WavetableSynth.Create(Sr);
            var buffers = new NativeFloats(512);
            float* l = buffers.Pointer, r = buffers.Pointer + 256;
            try
            {
                s->Initialise(W.VoiceMode, (int)mode);
                s->Initialise(W.GlideSeconds, 0.1f);
                int t1 = Sr / 4;
                s->Enqueue(SynthEvent.NoteOn(0, 1, 60f, 0.9f));
                s->Enqueue(SynthEvent.NoteOn(t1, 2, 72f, 0.9f));
                RenderTo(s, t1 + Sr / 20, l, r);
                float halfway = -1f;
                for (int v = 0; v < WavetableSynth.SlotCount; v++)
                    if (s->VoiceStateAt(v).voiceId == 2) halfway = s->VoiceStateAt(v).pitch;
                RenderTo(s, t1 + Sr / 5, l, r);
                float after = -1f;
                for (int v = 0; v < WavetableSynth.SlotCount; v++)
                    if (s->VoiceStateAt(v).voiceId == 2) after = s->VoiceStateAt(v).pitch;
                Debug.Log(Inv($"P5M6 glide {mode}: 50 ms into a 100 ms glide from 60 to 72: {halfway:F2}; after 200 ms: {after:F2}"));
                Assert.That(halfway, Is.EqualTo(66f).Within(0.5f));
                Assert.That(after, Is.EqualTo(72f));
            }
            finally
            {
                WavetableSynth.Destroy(s);
                buffers.Dispose();
            }
        }

        // ------------------------------------------------------------------ unison

        [Test, Category("P5M6")]
        public void UnisonKeepsTheLevel([Values(2, 3, 4)] int parts)
        {
            int frames = 2 * Sr;
            Setup Make(int n) => new Setup
            {
                [W.Osc1Position] = 0.66f, [W.Filter1Type] = (int)WavetableFilterType.Off, [W.UnisonVoices] = n,
                [W.UnisonDetuneCents] = 15f, [W.UnisonSpread] = 0f,
            };
            List<SynthEvent> note = Note(48f, 1f, frames);
            double Rms(float[] x) => Math.Sqrt(x.Skip(Sr / 2).Average(v => (double)v * v));
            double one = Rms(Run(Make(1), note, frames).left), many = Rms(Run(Make(parts), note, frames).left);
            double db = 20 * Math.Log10(many / one);
            Debug.Log(Inv($"P5M6 unison {parts} at 15 cents against 1: {db:+0.00;-0.00} dB"));
            Assert.That(Math.Abs(db), Is.LessThan(1.5));
        }

        [Test, Category("P5M6")]
        public void UnisonSpreadsThePositionAroundTheNotes()
        {
            int frames = Sr / 2;
            var hand = new Hand { bank = _bank.Bank, offFrame = Sr / 4, parts = 2, position = 0.5f, positionSpread = 0.5f, pitch = 50f };
            Render r = Run(hand.ToSetup(), Note(hand.pitch, hand.velocity, hand.offFrame), frames);
            AssertClose(r.left, hand.Render(frames), 1e-5f, "unison 2, position 0.5, spread 0.5 (parts at 0 and 1)");
            var flat = new Hand { bank = _bank.Bank, offFrame = Sr / 4, parts = 2, position = 0.5f, positionSpread = 0f, pitch = 50f };
            Assert.That(r.left, Is.Not.EqualTo(Run(flat.ToSetup(), Note(50f, 0.8f, Sr / 4), frames).left));
        }

        // ------------------------------------------------------------------ cost

        /// <summary>Plan §5.6's Plain configuration: three oscillators, no warp, two 12 dB filters in parallel, unison 1, no effect.</summary>
        public static Setup PlainSetup() => new Setup
        {
            [W.Osc1Position] = 0.66f, [W.Osc2Level] = 0.7f, [W.Osc2Table] = 1, [W.Osc2Position] = 0.3f, [W.Osc2Balance] = 1f, [W.Osc2Pitch] = 7f,
            [W.Osc3Level] = 0.5f, [W.Osc3Table] = 2, [W.Osc3Position] = 0.5f, [W.Osc3Balance] = 0.5f, [W.Osc3Pitch] = -12f,
            [W.Filter1Type] = (int)WavetableFilterType.LowPass12, [W.Filter1Cutoff] = 2500f, [W.Filter1Resonance] = 0.3f,
            [W.Filter2Type] = (int)WavetableFilterType.LowPass12, [W.Filter2Cutoff] = 1200f, [W.Filter2Resonance] = 0.5f,
        };

        public static List<SynthEvent> EightHeld()
        {
            var e = new List<SynthEvent>();
            int[] pitches = { 36, 43, 48, 52, 55, 60, 64, 67 };
            for (int n = 0; n < 8; n++) e.Add(SynthEvent.NoteOn(n, n + 1, pitches[n], 0.8f));
            return e;
        }

        double SecondsPerSecond(Setup setup, List<SynthEvent> events, int seconds = 5)
        {
            int frames = seconds * Sr;
            double best = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                var watch = Stopwatch.StartNew();
                Run(setup, events, frames);
                best = Math.Min(best, watch.Elapsed.TotalSeconds);
            }
            return best / seconds;
        }

        /// <summary>Seconds of the Burst render calls alone per second rendered, on an instance made beforehand (best of three).</summary>
        double EngineSecondsPerSecond(Setup setup, List<SynthEvent> events, int seconds = 5) => EngineSecondsPerSecond(_bank.Bank, setup, events, seconds);

        public static double EngineSecondsPerSecond(WavetableDescriptor[] tables, Setup setup, List<SynthEvent> events, int seconds = 5)
        {
            double best = double.MaxValue;
            var bank = (WavetableDescriptor*)UnsafeUtility.Malloc(sizeof(WavetableDescriptor) * WavetableParameters.TableSlots, 16, Allocator.Persistent);
            var buffers = new NativeFloats(512);
            try
            {
                UnsafeUtility.MemClear(bank, sizeof(WavetableDescriptor) * WavetableParameters.TableSlots);
                for (int t = 0; t < tables.Length; t++) bank[t] = tables[t];
                for (int run = 0; run < 3; run++)
                {
                    WavetableSynth* s = WavetableSynth.Create(Sr);
                    try
                    {
                        s->SetBank(bank);
                        s->Initialise(W.MasterGainDb, 0f);
                        foreach (var kv in setup) s->Initialise(kv.Key, kv.Value);
                        foreach (SynthEvent e in events) s->Enqueue(e);
                        var watch = Stopwatch.StartNew();
                        for (int f = 0; f < seconds * Sr; f += 256)
                        {
                            WavetableSynthBurst.RenderStereo(s, buffers.Pointer, buffers.Pointer + 256, 256);
                            s->ConsumeVoiceEvents(s->SortReadyVoiceEvents());
                        }
                        best = Math.Min(best, watch.Elapsed.TotalSeconds);
                    }
                    finally { WavetableSynth.Destroy(s); }
                }
            }
            finally
            {
                UnsafeUtility.Free(bank, Allocator.Persistent);
                buffers.Dispose();
            }
            return best / seconds;
        }

        /// <summary>
        /// The profile of the Plain configuration (plan §5.6's stop rule), in one session: what one
        /// note-sample costs with parts of it taken away, against the oscillator alone through Burst.
        /// </summary>
        [Test, Explicit, Category("P5Cost")]
        public void PlainProfile()
        {
            Setup Variant(Action<Setup> change)
            {
                Setup s = PlainSetup();
                change?.Invoke(s);
                return s;
            }
            var rows = new List<(string, Setup, List<SynthEvent>)>
            {
                ("Plain", Variant(null), EightHeld()),
                ("filters off", Variant(s => { s[W.Filter1Type] = 0; s[W.Filter2Type] = 0; }), EightHeld()),
                ("one oscillator, filters off", Variant(s => { s[W.Filter1Type] = 0; s[W.Filter2Type] = 0; s[W.Osc2Level] = 0; s[W.Osc3Level] = 0; }), EightHeld()),
                ("no oscillator, filters on", Variant(s => { s[W.Osc1Level] = 0; s[W.Osc2Level] = 0; s[W.Osc3Level] = 0; }), EightHeld()),
                ("no oscillator, filters off", Variant(s => { s[W.Osc1Level] = 0; s[W.Osc2Level] = 0; s[W.Osc3Level] = 0; s[W.Filter1Type] = 0; s[W.Filter2Type] = 0; }), EightHeld()),
                ("Plain, every note at 72", Variant(null), EightHeld().Select(e => { e.value0 = 72f; return e; }).ToList()),
            };
            var lines = new List<string>();
            foreach (var (name, setup, events) in rows)
            {
                double perSecond = SecondsPerSecond(setup, events);
                double engine = EngineSecondsPerSecond(setup, events);
                lines.Add(Inv($"{name}: {perSecond * 1e9 / Sr / 8:F1} ns per note-sample, {1 / perSecond:F1} times real time; the render calls alone {engine * 1e9 / Sr / 8:F1} ns, {1 / engine:F1} times"));
            }
            Debug.Log("P5M6 Plain profile (eight notes held, offline, Editor):\n" + string.Join("\n", lines));
        }

        /// <summary>
        /// Plan §5.6's Plain budget, 25 times real time, timed on the render calls alone (best of
        /// three, 10 s). M6 missed it after one session of optimisation (20 to 25 times between runs;
        /// the profile is <see cref="PlainProfile"/>): by the stop rule the figure is reported against
        /// the budget, and the test fails only below 15 times, as a guard against a regression.
        /// </summary>
        [Test, Category("P5M6"), Category("P5Cost")]
        public void PlainCostAgainstRealTime()
        {
            double perSecond = EngineSecondsPerSecond(PlainSetup(), EightHeld(), 10);
            double realTime = 1 / perSecond;
            double blockUs = perSecond * 1e6 * 256 / Sr;
            Debug.Log(Inv($"P5M6 cost: Plain, eight notes held, offline, Editor, render calls alone: {blockUs:F1} us per 256-frame block, {perSecond * 1e9 / Sr / 8:F1} ns per note-sample, {realTime:F1} times real time (budget 25: {(realTime >= 25 ? "met" : "missed")})"));
            Assert.That(realTime, Is.GreaterThan(15));
        }
    }
}
