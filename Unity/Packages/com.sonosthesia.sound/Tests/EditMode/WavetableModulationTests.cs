// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.7, M8).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Scripting.LifecycleManagement;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using D = Sonosthesia.Sound.Engine.WavetableDestination;
using S = Sonosthesia.Sound.Engine.WavetableSource;
using Setup = Sonosthesia.Sound.Tests.WavetableSynthTests.Setup;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The wavetable synthesizer's modulation (phase 5 plan §5.7, M8): sources, the sixteen routes
    /// with their scales, the destinations and their units, per-voice offsets, expressions, the
    /// modulators free and per note, the published position, and Z7 to Z10.
    /// </summary>
    [NoAutoStaticsCleanup]
    public unsafe class WavetableModulationTests
    {
        const int Sr = 48000;
        const int Block = WavetableSynth.ControlBlockFrames;

        WavetableTestBank _bank;

        /// <summary>Bank slots: 0 Basics, 1 Vowels, 2 Harmonic Sweep.</summary>
        [OneTimeSetUp]
        public void BuildTables()
        {
            _bank = new WavetableTestBank("Basics", "Vowels", "Harmonic Sweep");
            ZipperMeasure.WavetableBank = _bank.Bank;
        }

        [OneTimeTearDown]
        public void FreeTables()
        {
            ZipperMeasure.WavetableBank = null;
            _bank?.Dispose();
        }

        /// <summary>One synthesizer rendered in stages, to read its voices between them. Event times are absolute.</summary>
        sealed class Rig : IDisposable
        {
            public readonly WavetableSynth* s;
            readonly WavetableDescriptor* _slots;
            readonly float[] _l = new float[Sr], _r = new float[Sr];

            public Rig(WavetableDescriptor[] tables, Setup setup)
            {
                _slots = (WavetableDescriptor*)UnsafeUtility.Malloc(sizeof(WavetableDescriptor) * WavetableParameters.TableSlots, 16, Allocator.Persistent);
                UnsafeUtility.MemClear(_slots, sizeof(WavetableDescriptor) * WavetableParameters.TableSlots);
                for (int t = 0; t < tables.Length; t++) _slots[t] = tables[t];
                s = WavetableSynth.Create(Sr);
                s->SetBank(_slots);
                s->Initialise(W.MasterGainDb, 0f);
                if (setup != null) foreach (var kv in setup) s->Initialise(kv.Key, kv.Value);
            }

            /// <summary>Renders until the synthesizer's frame is <paramref name="frame"/>, the events due on the way included.</summary>
            public void To(long frame, params SynthEvent[] events)
            {
                var pending = events.OrderBy(e => e.time).ToList();
                while (s->Frame < frame)
                {
                    int n = (int)Math.Min(_l.Length, frame - s->Frame);
                    long end = s->Frame + n;
                    var due = pending.Where(e => e.time < end).ToList();
                    pending.RemoveAll(e => e.time < end);
                    fixed (float* l = _l)
                    fixed (float* r = _r)
                        OfflineRenderer.RenderStereo(s, due, l, r, n, 256);
                }
                Assert.That(pending, Is.Empty, "every event was due before the frame");
            }

            public int SlotOf(int id)
            {
                for (int v = 0; v < WavetableSynth.SlotCount; v++) if (s->Voice(v).Id == id) return v;
                Assert.Fail("no voice sounds note " + id);
                return -1;
            }

            public WavetableVoice Voice(int id) => s->Voice(SlotOf(id));
            public VoiceState State(int id) => s->VoiceStateAt(SlotOf(id));

            public void Dispose()
            {
                WavetableSynth.Destroy(s);
                UnsafeUtility.Free(_slots, Allocator.Persistent);
            }
        }

        Rig Make(Setup setup) => new Rig(_bank.Bank, setup);

        internal static Setup Route(int r, S source, D destination, float amount, S scale = S.None, Setup s = null)
        {
            s ??= new Setup();
            s[WavetableParameters.RouteSource(r)] = (int)source;
            s[WavetableParameters.RouteScale(r)] = (int)scale;
            s[WavetableParameters.RouteDestination(r)] = (int)destination;
            s[WavetableParameters.RouteAmount(r)] = amount;
            return s;
        }

        internal static Setup With(Setup s, params (W p, float v)[] values)
        {
            foreach (var (p, v) in values) s[p] = v;
            return s;
        }

        public static IEnumerable<D> Destinations() => Enum.GetValues(typeof(D)).Cast<D>().Where(d => d != D.None);

        // ------------------------------------------------------------------ units

        /// <summary>
        /// Every destination: a route of amount 0.5 from a source at 1 (macro 1) is half the
        /// destination's unit (plan §5.7's table), and no other destination moves.
        /// </summary>
        [Test] // Phase 5, M8
        public void EachDestinationTakesItsUnit([ValueSource(nameof(Destinations))] D destination)
        {
            Setup setup = With(Route(0, S.Macro1, destination, 0.5f), (W.Macro1, 1f));
            using var rig = Make(setup);
            rig.To(2048, SynthEvent.NoteOn(0, 1, 60f, 0.8f));
            WavetableVoice v = rig.Voice(1);
            Assert.That(v.Modulation(destination), Is.EqualTo(0.5f * WavetableModulation.Unit(destination)), destination.ToString());
            foreach (D other in Destinations())
                if (other != destination) Assert.That(v.Modulation(other), Is.EqualTo(0f), other + " stays still");
        }

        [Test] // Phase 5, M8
        public void TheUnitsAreThePlans()
        {
            Assert.That(WavetableModulation.Unit(D.Pitch), Is.EqualTo(24f));
            Assert.That(WavetableModulation.Unit(D.ModOscPitch), Is.EqualTo(24f));
            Assert.That(WavetableModulation.Unit(D.Cutoff), Is.EqualTo(8f));
            Assert.That(WavetableModulation.Unit(D.Filter2Cutoff), Is.EqualTo(8f));
            Assert.That(WavetableModulation.Unit(D.Modulator3Rate), Is.EqualTo(4f));
            Assert.That(WavetableModulation.Unit(D.UnisonDetune), Is.EqualTo(50f));
            foreach (D d in new[] { D.Position, D.Osc2Warp, D.Osc3Level, D.NoiseColour, D.RingAmount, D.FilterMix, D.Level, D.Pan, D.Insert2Amount })
                Assert.That(WavetableModulation.Unit(d), Is.EqualTo(1f), d.ToString());
        }

        /// <summary>The published state carries what was modulated: pitch, filter 1's cutoff, level, pan and position.</summary>
        [Test] // Phase 5, M8
        public void TheStateShowsTheModulation()
        {
            var setup = With(new Setup(), (W.Macro1, 1f), (W.Filter1Cutoff, 1000f), (W.Osc1Position, 0.2f));
            Route(0, S.Macro1, D.Pitch, 0.25f, s: setup);           // +6 semitones
            Route(1, S.Macro1, D.Cutoff, 0.125f, s: setup);         // +1 octave on both
            Route(2, S.Macro1, D.Filter1Cutoff, 0.125f, s: setup);  // +1 octave on filter 1
            Route(3, S.Macro1, D.Pan, 0.5f, s: setup);
            Route(4, S.Macro1, D.Position, 0.25f, s: setup);
            Route(5, S.Macro1, D.Osc1Position, 0.25f, s: setup);
            Route(6, S.Macro1, D.Level, -0.5f, s: setup);
            using var rig = Make(setup);
            using var plain = Make(With(new Setup(), (W.Filter1Cutoff, 1000f), (W.Osc1Position, 0.2f)));
            rig.To(24000, SynthEvent.NoteOn(0, 1, 60f, 0.8f));
            plain.To(24000, SynthEvent.NoteOn(0, 1, 60f, 0.8f));
            VoiceState s = rig.State(1), p = plain.State(1);
            Assert.That(s.soundingPitch, Is.EqualTo(66f));
            Assert.That(s.pitch, Is.EqualTo(60f), "the note's own pitch is unchanged");
            Assert.That(s.cutoffHz, Is.EqualTo(4000f).Within(1e-2f));
            Assert.That(s.pan, Is.EqualTo(0.5f));
            Assert.That(s.position, Is.EqualTo(0.7f).Within(1e-6f));
            Assert.That(p.position, Is.EqualTo(0.2f), "unmodulated: the parameter");
            Assert.That(s.level, Is.EqualTo(0.5f * p.level).Within(1e-6f));
            Debug.Log(Inv($"P5M8 state: pitch {s.soundingPitch}, cutoff {s.cutoffHz:F1} Hz, pan {s.pan}, position {s.position:F3}, level {s.level:F4} against {p.level:F4}"));
        }

        static float[] Left(WavetableDescriptor[] bank, Setup setup, float pitch, int frames = 9600) =>
            WavetableSynthTests.Run(bank, setup, new[] { SynthEvent.NoteOn(0, 1, pitch, 0.8f) }, frames).left;

        /// <summary>A pitch route of half a unit is the note an octave up, sample for sample.</summary>
        [Test] // Phase 5, M8
        public void APitchRouteIsTheNoteMoved()
        {
            float[] routed = Left(_bank.Bank, With(Route(0, S.Macro1, D.Pitch, 0.5f), (W.Macro1, 1f)), 60f);
            float[] moved = Left(_bank.Bank, new Setup(), 72f);
            Assert.That(routed, Is.EqualTo(moved));
        }

        /// <summary>The cutoff, level and position routes sound as the parameters moved by the same amount.</summary>
        [Test] // Phase 5, M8
        public void RoutesSoundAsTheParametersMoved()
        {
            void Same(Setup routed, Setup moved, string what, float tolerance)
            {
                float[] a = Left(_bank.Bank, routed, 48f), b = Left(_bank.Bank, moved, 48f);
                double worst = 0;
                for (int i = 0; i < a.Length; i++) worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
                Debug.Log(Inv($"P5M8 {what}: largest difference {worst:E2}"));
                Assert.That(worst, Is.LessThanOrEqualTo(tolerance), what);
            }
            Same(With(Route(0, S.Macro1, D.Filter1Cutoff, 0.125f), (W.Macro1, 1f), (W.Filter1Cutoff, 1000f), (W.Filter1Resonance, 0.5f)),
                With(new Setup(), (W.Filter1Cutoff, 2000f), (W.Filter1Resonance, 0.5f)), "filter 1 an octave up", 1e-4f);
            Same(With(Route(0, S.Macro1, D.Level, -0.5f), (W.Macro1, 1f)), With(new Setup(), (W.AmpLevel, 0.5f)), "level halved", 1e-6f);
            Same(With(Route(0, S.Macro1, D.Osc1Position, 0.25f), (W.Macro1, 1f), (W.Osc1Position, 0.2f)),
                With(new Setup(), (W.Osc1Position, 0.45f)), "position", 1e-5f);
            Same(With(Route(0, S.Macro1, D.Osc1Warp, 0.5f), (W.Macro1, 1f), (W.Osc1Warp, (int)WarpMode.Bend)),
                With(new Setup(), (W.Osc1Warp, (int)WarpMode.Bend), (W.Osc1WarpAmount, 0.5f)), "warp", 1e-6f);
            Same(With(Route(0, S.Macro1, D.Osc1Level, -0.75f), (W.Macro1, 1f)), With(new Setup(), (W.Osc1Level, 0.25f)), "oscillator level", 1e-6f);
        }

        // ------------------------------------------------------------------ routes, offsets, clamps

        [Test] // Phase 5, M8
        public void ARouteAndAnOffsetAdd()
        {
            using var rig = Make(With(Route(0, S.Macro1, D.Pitch, 0.25f), (W.Macro1, 1f)));
            rig.To(2048, SynthEvent.NoteOn(0, 1, 60f, 0.8f), WavetableEvents.Voice(0, 1, D.Pitch, 3f, 0));
            Assert.That(rig.Voice(1).Offset(D.Pitch), Is.EqualTo(3f));
            Assert.That(rig.Voice(1).Modulation(D.Pitch), Is.EqualTo(9f));
            Assert.That(rig.State(1).soundingPitch, Is.EqualTo(69f));
        }

        /// <summary>A route scaled by a second source: the macro's value multiplies it; none scales by 1.</summary>
        [Test] // Phase 5, M8
        public void ARouteIsScaledByItsSecondSource()
        {
            foreach (var (scale, macro2, expected) in new[] { (S.Macro2, 0.5f, 6f), (S.None, 0.5f, 12f), (S.Macro2, 0f, 0f), (S.Macro2, 1f, 12f) })
            {
                using var rig = Make(With(Route(0, S.Macro1, D.Pitch, 0.5f, scale), (W.Macro1, 1f), (W.Macro2, macro2)));
                rig.To(1024, SynthEvent.NoteOn(0, 1, 60f, 0.8f));
                Assert.That(rig.Voice(1).Modulation(D.Pitch), Is.EqualTo(expected), Inv($"scale {scale} at {macro2}"));
            }
        }

        /// <summary>Two routes to one destination add; sixteen routes at once all count.</summary>
        [Test] // Phase 5, M8
        public void RoutesToOneDestinationAdd()
        {
            var setup = With(new Setup(), (W.Macro1, 1f));
            for (int r = 0; r < WavetableParameters.Routes; r++) Route(r, S.Macro1, D.Pitch, 1f / 64f, s: setup);
            using var rig = Make(setup);
            rig.To(1024, SynthEvent.NoteOn(0, 1, 60f, 0.8f));
            Assert.That(rig.Voice(1).Modulation(D.Pitch), Is.EqualTo(6f).Within(1e-5f));
        }

        /// <summary>Offsets are clamped to their limits when sent; the sum is clamped to the parameter's range where it acts.</summary>
        [Test] // Phase 5, M8
        public void ClampsHoldAtBothEnds()
        {
            using (var rig = Make(null))
            {
                rig.To(1024, SynthEvent.NoteOn(0, 1, 60f, 0.8f),
                    WavetableEvents.Voice(0, 1, D.Pitch, 500f, 0), WavetableEvents.Voice(0, 1, D.Cutoff, -50f, 0),
                    WavetableEvents.Voice(0, 1, D.Level, -9f, 0), WavetableEvents.Voice(0, 1, D.Osc2Pitch, 60f, 0),
                    WavetableEvents.Voice(0, 1, D.UnisonDetune, 90f, 0), WavetableEvents.Voice(0, 1, D.Modulator1Rate, -20f, 0));
                WavetableVoice v = rig.Voice(1);
                Assert.That(v.Offset(D.Pitch), Is.EqualTo(96f));
                Assert.That(v.Offset(D.Cutoff), Is.EqualTo(-10f));
                Assert.That(v.Offset(D.Level), Is.EqualTo(-1f));
                Assert.That(v.Offset(D.Osc2Pitch), Is.EqualTo(48f));
                Assert.That(v.Offset(D.UnisonDetune), Is.EqualTo(50f));
                Assert.That(v.Offset(D.Modulator1Rate), Is.EqualTo(-8f));
                VoiceState s = rig.State(1);
                Assert.That(s.cutoffHz, Is.EqualTo(20f), "cutoff floor");
                Assert.That(s.level, Is.EqualTo(0f), "level 1 + m, not below 0");
                Assert.That(float.IsFinite(s.soundingPitch));
            }
            foreach (var (amount, cutoff, position, pan) in new[] { (1f, 20000f, 1f, 1f), (-1f, 20f, 0f, -1f) })
            {
                var setup = With(new Setup(), (W.Macro1, 1f), (W.Filter1Cutoff, 1000f), (W.Osc1Position, 0.66f));
                Route(0, S.Macro1, D.Cutoff, amount, s: setup);
                Route(1, S.Macro1, D.Position, amount, s: setup);
                Route(2, S.Macro1, D.Pan, 2f * amount, s: setup);
                using var rig = Make(setup);
                rig.To(4096, SynthEvent.NoteOn(0, 1, 60f, 0.8f));
                VoiceState s = rig.State(1);
                Assert.That(s.cutoffHz, Is.EqualTo(cutoff), "cutoff at amount " + amount);
                Assert.That(s.position, Is.EqualTo(position), "position at amount " + amount);
                Assert.That(s.pan, Is.EqualTo(pan), "pan at amount " + amount);
            }
        }

        /// <summary>Phase 4's rules for offsets: kept through the release, zero for the next note, unknown notes counted.</summary>
        [Test] // Phase 5, M8
        public void OffsetsFollowTheNote()
        {
            using var rig = Make(null);
            rig.To(6400, SynthEvent.NoteOn(0, 1, 60f, 0.8f), SynthEvent.NoteOff(4800, 1),
                WavetableEvents.Voice(6000, 1, D.Pitch, 5f, 0));
            Assert.That((rig.State(1).flags & VoiceFlags.Released) != 0, "released");
            Assert.That(rig.Voice(1).Modulation(D.Pitch), Is.EqualTo(5f), "sent in the release, in force");
            Assert.That(rig.s->VoiceEventsUnmatched, Is.EqualTo(0));

            // A ramped offset reaches its value over the ramp, rounded up to whole blocks.
            rig.To(6400 + 10 * Block, WavetableEvents.Voice(6400, 1, D.Pitch, 7f, 4 * Block));
            Assert.That(rig.Voice(1).Offset(D.Pitch), Is.EqualTo(7f));

            rig.To(40000, SynthEvent.NoteOn(30000, 2, 64f, 0.8f), WavetableEvents.Voice(30000, 99, D.Pitch, 1f, 0));
            Assert.That(rig.Voice(2).Offset(D.Pitch), Is.EqualTo(0f), "the next note starts with none");
            Assert.That(rig.Voice(2).HasOffsets, Is.False);
            Assert.That(rig.s->VoiceEventsUnmatched, Is.EqualTo(1), "the unknown note is counted");
        }

        /// <summary>A note waiting for a stolen slot keeps the offsets and expressions sent to it, in force from its start.</summary>
        [Test] // Phase 5, M8
        public void AWaitingNoteKeepsItsOffsets()
        {
            using var rig = Make(With(Route(0, S.NoteY, D.Cutoff, 0.125f), (W.GlideSeconds, 0f)));
            var events = new List<SynthEvent>();
            for (int n = 0; n < 10; n++) events.Add(SynthEvent.NoteOn(n, n + 1, 50 + n, 0.8f));
            events.Add(WavetableEvents.Voice(9, 10, D.Pitch, 7f, 0));
            events.Add(SynthEvent.Expression(9, 10, NoteExpression.Y, 1f));
            rig.To(64, events.ToArray());
            int waiting = -1;
            for (int v = 0; v < WavetableSynth.SlotCount; v++) if (rig.s->Voice(v).PendingId == 10) waiting = v;
            Assert.That(waiting, Is.GreaterThanOrEqualTo(0), "note 10 waits for a stolen slot");
            Assert.That(rig.s->VoiceEventsUnmatched, Is.EqualTo(0), "matched while waiting");
            rig.To(4800);
            WavetableVoice v10 = rig.Voice(10);
            Assert.That(v10.Offset(D.Pitch), Is.EqualTo(7f));
            Assert.That(v10.Modulation(D.Pitch), Is.EqualTo(7f));
            Assert.That(v10.Expression(NoteExpression.Y), Is.EqualTo(1f), "the expression reached its target");
            Assert.That(v10.Modulation(D.Cutoff), Is.EqualTo(1f).Within(1e-6f));
        }

        // ------------------------------------------------------------------ sources

        [Test] // Phase 5, M8
        public void TheNoteSourcesHaveTheirValues()
        {
            float Pitch(S source, float pitch, float velocity, float amount = 1f)
            {
                using var rig = Make(Route(0, source, D.Pitch, amount));
                rig.To(1024, SynthEvent.NoteOn(0, 1, pitch, velocity));
                return rig.Voice(1).Modulation(D.Pitch);
            }
            Assert.That(Pitch(S.Velocity, 60f, 0.5f), Is.EqualTo(12f), "velocity 0.5");
            Assert.That(Pitch(S.Key, 72f, 0.8f), Is.EqualTo(24f * 0.2f).Within(1e-5f), "key (72 - 60) / 60");
            Assert.That(Pitch(S.Key, 30f, 0.8f), Is.EqualTo(24f * -0.5f).Within(1e-5f), "key (30 - 60) / 60");
            Assert.That(Pitch(S.None, 60f, 0.8f), Is.EqualTo(0f), "a route from none does nothing");

            // Random: fixed for the note, in -1..1, different between notes, the same in another render.
            float[] Randoms()
            {
                using var rig = Make(Route(0, S.Random, D.Pitch, 1f / 24f));
                var events = Enumerable.Range(0, 6).Select(n => SynthEvent.NoteOn(n * 64, n + 1, 60f, 0.8f)).ToArray();
                rig.To(1024, events);
                float first = rig.Voice(1).Modulation(D.Pitch);
                rig.To(4096);
                Assert.That(rig.Voice(1).Modulation(D.Pitch), Is.EqualTo(first), "fixed for the note");
                return Enumerable.Range(1, 6).Select(id => rig.Voice(id).Modulation(D.Pitch)).ToArray();
            }
            float[] a = Randoms(), b = Randoms();
            Assert.That(a, Is.EqualTo(b), "deterministic");
            Assert.That(a.Distinct().Count(), Is.EqualTo(a.Length), "different between notes");
            Assert.That(a.All(x => x >= -1f && x <= 1f));
            Debug.Log("P5M8 random values: " + string.Join(", ", a.Select(x => x.ToString("F3", System.Globalization.CultureInfo.InvariantCulture))));
        }

        [Test] // Phase 5, M8
        public void EnvelopesOneToThreeFollowTheNote()
        {
            var setup = new Setup();
            Route(0, S.Envelope1, D.Pitch, 0.5f, s: setup);
            Route(1, S.Envelope3, D.Cutoff, 0.25f, s: setup);
            using var rig = Make(setup);
            rig.To(24000, SynthEvent.NoteOn(0, 1, 60f, 0.8f));
            // The default envelope holds 0.8 at its sustain.
            Assert.That(rig.Voice(1).Modulation(D.Pitch), Is.EqualTo(0.5f * 24f * 0.8f).Within(1e-5f));
            Assert.That(rig.Voice(1).Modulation(D.Cutoff), Is.EqualTo(0.25f * 8f * 0.8f).Within(1e-5f));
            rig.To(24000 + 9000, SynthEvent.NoteOff(24000, 1));
            float late = rig.Voice(1).Modulation(D.Pitch);
            Assert.That(late, Is.LessThan(1f).And.GreaterThanOrEqualTo(0f), "released with the note");
        }

        [Test] // Phase 5, M8
        public void ExpressionsGlideToTheirValues()
        {
            using var rig = Make(Route(0, S.NoteX, D.Pitch, 0.5f));
            rig.To(64, SynthEvent.NoteOn(0, 1, 60f, 0.8f), SynthEvent.Expression(0, 1, NoteExpression.X, 1f));
            float early = rig.Voice(1).Modulation(D.Pitch);
            rig.To(4800);
            Assert.That(early, Is.GreaterThan(0f).And.LessThan(6f), "on its way after 64 frames");
            Assert.That(rig.Voice(1).Modulation(D.Pitch), Is.EqualTo(12f), "there after 100 ms (a 20 ms glide)");
        }

        [Test] // Phase 5, M8
        public void TheModWheelAndTheMacrosAreShared()
        {
            var setup = With(new Setup(), (W.ModWheel, 0.5f), (W.Macro8, 0.25f));
            Route(0, S.ModWheel, D.Pitch, 1f, s: setup);
            Route(15, S.Macro8, D.Pitch, 1f, s: setup);
            using var rig = Make(setup);
            rig.To(2048, SynthEvent.NoteOn(0, 1, 60f, 0.8f), SynthEvent.NoteOn(512, 2, 67f, 0.3f));
            Assert.That(rig.Voice(1).Modulation(D.Pitch), Is.EqualTo(18f));
            Assert.That(rig.Voice(2).Modulation(D.Pitch), Is.EqualTo(18f));
            rig.To(8192, WavetableEvents.Set(2048, W.ModWheel, 0f));
            Assert.That(rig.Voice(1).Modulation(D.Pitch), Is.EqualTo(6f), "the wheel moved for every note");
        }

        // ------------------------------------------------------------------ modulators

        internal static Setup Lfo(int k, ModulatorTrigger trigger, float hz, D destination, float amount, Setup s = null)
        {
            s ??= new Setup();
            var b = WavetableParameters.ModulatorBase(k);
            s[b] = (int)ModulatorKind.Lfo;
            s[b + 1] = (int)LfoShape.Sine;
            s[b + 2] = hz;
            s[b + 5] = (int)trigger;
            return Route(k, S.Modulator1 + k, destination, amount, s: s);
        }

        /// <summary>A free modulator has one phase for every note; a note-triggered one restarts with each note.</summary>
        [Test] // Phase 5, M8
        public void AFreeModulatorIsSharedAndANoteModulatorIsNot()
        {
            foreach (ModulatorTrigger trigger in new[] { ModulatorTrigger.Free, ModulatorTrigger.Note })
            {
                using var rig = Make(Lfo(0, trigger, 1f, D.Pitch, 0.5f));
                rig.To(30016, SynthEvent.NoteOn(0, 1, 60f, 0.8f), SynthEvent.NoteOn(12000, 2, 64f, 0.8f));
                float a = rig.Voice(1).Modulation(D.Pitch), b = rig.Voice(2).Modulation(D.Pitch);
                Debug.Log(Inv($"P5M8 modulator {trigger}: note 1 {a:F3}, note 2 {b:F3} semitones"));
                if (trigger == ModulatorTrigger.Free) Assert.That(b, Is.EqualTo(a), "free: one phase");
                else Assert.That(Math.Abs(a - b), Is.GreaterThan(1f), "note: a quarter cycle apart");
            }
        }

        /// <summary>The modulation of one destination, read once a control block for <paramref name="frames"/> frames.</summary>
        static float[] Track(Rig rig, int id, D destination, int frames)
        {
            var track = new float[frames / Block];
            for (int i = 0; i < track.Length; i++)
            {
                rig.To(rig.s->Frame + Block);
                track[i] = rig.Voice(id).Modulation(destination);
            }
            return track;
        }

        static int SignChanges(float[] x)
        {
            int changes = 0;
            float last = 0f;
            foreach (float v in x)
            {
                if (v == 0f) continue;
                if (last != 0f && Math.Sign(v) != Math.Sign(last)) changes++;
                last = v;
            }
            return changes;
        }

        /// <summary>A modulator's rate route: a unit is 4 octaves, so 0.25 doubles a 1 Hz LFO, free or per note.</summary>
        [Test] // Phase 5, M8
        public void AModulatorsRateCanBeModulated()
        {
            foreach (ModulatorTrigger trigger in new[] { ModulatorTrigger.Free, ModulatorTrigger.Note })
            {
                foreach (var (amount, expected) in new[] { (0f, 8), (0.25f, 16) })
                {
                    Setup setup = With(Lfo(0, trigger, 1f, D.Pitch, 0.5f), (W.Macro1, 1f));
                    Route(1, S.Macro1, D.Modulator1Rate, amount, s: setup);
                    using var rig = Make(setup);
                    rig.To(Block, SynthEvent.NoteOn(0, 1, 60f, 0.8f));
                    int changes = SignChanges(Track(rig, 1, D.Pitch, 4 * Sr));
                    Debug.Log(Inv($"P5M8 rate route {amount} ({trigger}): {changes} sign changes in 4 s"));
                    Assert.That(changes, Is.InRange(expected - 1, expected + 1), Inv($"{trigger}, amount {amount}"));
                }
            }
        }

        /// <summary>A synced step sequence follows <c>Tempo</c>, also when it moves: a quarter at 120 is two steps a second, at 240 four.</summary>
        [Test] // Phase 5, M8
        public void ASyncedModulatorFollowsTheTempo()
        {
            var setup = new Setup();
            var b = WavetableParameters.ModulatorBase(0);
            setup[b] = (int)ModulatorKind.Steps;
            setup[b + 3] = 1f;
            setup[b + 4] = (int)SyncDivision.Quarter;
            setup[b + 5] = (int)ModulatorTrigger.Note;
            setup[b + 6] = 2f;
            setup[b + WavetableParameters.ModulatorHeader] = 1f;
            setup[b + WavetableParameters.ModulatorHeader + 1] = -1f;
            setup[W.Tempo] = 120f;
            Route(0, S.Modulator1, D.Pitch, 0.5f, s: setup);
            using var rig = Make(setup);
            rig.To(Block, SynthEvent.NoteOn(0, 1, 60f, 0.8f));
            int at120 = SignChanges(Track(rig, 1, D.Pitch, 4 * Sr));
            rig.To(rig.s->Frame + Block, WavetableEvents.Set(rig.s->Frame, W.Tempo, 240f));
            int at240 = SignChanges(Track(rig, 1, D.Pitch, 4 * Sr));
            Debug.Log(Inv($"P5M8 synced steps: {at120} changes in 4 s at 120, {at240} at 240"));
            Assert.That(at120, Is.InRange(7, 9));
            Assert.That(at240, Is.InRange(15, 17));
        }

        /// <summary>
        /// What a display reads (phase 7, item 31): the published state carries the four envelopes'
        /// levels and the step each modulator plays, a free one's from the engine and a
        /// note-triggered one's from the note; -1 for an LFO and for a slot that is free.
        /// </summary>
        [Test]
        public void TheVoiceStateCarriesEnvelopesAndSteps()
        {
            var setup = new Setup();
            for (int m = 0; m < 2; m++)
            {
                var b = WavetableParameters.ModulatorBase(m);
                setup[b] = (int)ModulatorKind.Steps;
                setup[b + 2] = 4f;
                setup[b + 5] = (int)(m == 0 ? ModulatorTrigger.Note : ModulatorTrigger.Free);
                setup[b + 6] = 8f;
            }
            using var rig = Make(setup);
            // Half a step past the note's third step; the free modulator started a second earlier.
            rig.To(Sr + Sr * 5 / 8, SynthEvent.NoteOn(Sr, 1, 60f, 0.8f));
            VoiceState state = rig.State(1);
            WavetableVoice voice = rig.Voice(1);
            for (int e = 0; e < WavetableParameters.Envelopes; e++)
                Assert.That(state.envelopes[e], Is.EqualTo(voice.EnvelopeOf(e).Value), "envelope " + e);
            Assert.That(state.envelopes[3], Is.GreaterThan(0f), "the amplitude envelope sounds");
            Assert.That(state.steps[0], Is.EqualTo(2), "from the note's start");
            Assert.That(state.steps[1], Is.EqualTo(6), "from the engine's start");
            Assert.That(state.steps[2], Is.EqualTo(-1), "an LFO");
            for (int v = 0; v < WavetableSynth.SlotCount; v++)
                if (rig.s->VoiceStateAt(v).voiceId < 0)
                    Assert.That(math.all(rig.s->VoiceStateAt(v).steps == -1) && math.all(rig.s->VoiceStateAt(v).envelopes == 0f), "free slot " + v);
        }

        // ------------------------------------------------------------------ the bound, the default path

        /// <summary>A destination no route reaches and no offset moves has no modulation: the instrument there is as it was.</summary>
        [Test] // Phase 5, M8
        public void UnroutedDestinationsStayStill()
        {
            using var rig = Make(WavetableSynthTests.SequenceSetup());
            rig.To(Sr, WavetableSynthTests.Sequence(Sr).Where(e => e.kind != SynthEventKind.VoiceParameter && e.kind != SynthEventKind.NoteExpression).ToArray());
            for (int v = 0; v < WavetableSynth.SlotCount; v++)
                foreach (D d in Destinations())
                    if (rig.s->Voice(v).IsActive && !RoutedIn(WavetableSynthTests.SequenceSetup(), d))
                        Assert.That(rig.s->Voice(v).Modulation(d), Is.EqualTo(0f), d + " in slot " + v);
        }

        static bool RoutedIn(Setup s, D d)
        {
            for (int r = 0; r < WavetableParameters.Routes; r++)
                if (s.TryGetValue(WavetableParameters.RouteDestination(r), out float v) && (int)v == (int)d) return true;
            return false;
        }

        /// <summary>Every destination at its extremes by route and offset together stays finite and bounded under the limiter.</summary>
        [Test] // Phase 5, M8
        public void EveryDestinationAtItsExtremesIsBounded([Values(-1f, 1f)] float sign)
        {
            var setup = With(new Setup(), (W.Macro1, 1f), (W.Osc2Level, 0.5f), (W.Osc3Level, 0.5f), (W.NoiseLevel, 0.2f),
                (W.Filter1Type, (int)WavetableFilterType.LowPass24), (W.Filter2Type, (int)WavetableFilterType.Comb), (W.UnisonVoices, 2));
            var events = new List<SynthEvent> { SynthEvent.NoteOn(0, 1, 60f, 1f), SynthEvent.NoteOn(100, 2, 36f, 1f) };
            int r = 0;
            // At -1 the levels would silence the note and prove nothing: they are left out there.
            // Envelope 4's peak factor (sound phase 6) is added to Level, and silences the note as Level does.
            var silencing = new[] { D.Level, D.Osc1Level, D.Osc2Level, D.Osc3Level, D.NoiseLevel, D.Env4Peak };
            foreach (D d in Destinations())
            {
                if (sign < 0 && silencing.Contains(d)) continue;
                if (r < WavetableParameters.Routes) Route(r++, S.Macro1, d, sign, s: setup);
                WavetableModulation.OffsetLimits(d, out float min, out float max);
                events.Add(WavetableEvents.Voice(1, 1, d, sign > 0 ? max : min, 0));
                events.Add(WavetableEvents.Voice(101, 2, d, sign > 0 ? max : min, 0));
            }
            var (left, right) = OfflineRenderer.RenderWavetable(events, Sr, _bank.Bank, 256, Sr, limiter: true, setup: p =>
            {
                var s = (WavetableSynth*)p;
                foreach (var kv in setup) s->Initialise(kv.Key, kv.Value);
            });
            float peak = left.Concat(right).Max(Math.Abs);
            Debug.Log(Inv($"P5M8 every destination at {sign}: peak {peak:F3} with the limiter"));
            Assert.That(left.All(float.IsFinite) && right.All(float.IsFinite));
            Assert.That(peak, Is.LessThanOrEqualTo(1f));
            Assert.That(peak, Is.GreaterThan(0.01f), "the notes sound");
        }

        // ------------------------------------------------------------------ Z7 to Z10

        public static readonly ZipperSignal[] WavetableSignals = { ZipperSignal.Z7Position, ZipperSignal.Z8FilterCutoff, ZipperSignal.Z9OscLevel, ZipperSignal.Z10Warp };

        /// <summary>
        /// Plan §5.7's smoothness: Z7 to Z10 through the note's own offset, every 800 frames and on
        /// the recorded jitter, within 1 dB of the floor (with jitter 1.5 dB, or at most -60 dB added:
        /// corrected at M8), and phase 4's absolute and sideband targets.
        /// </summary>
        [Test] // Phase 5, M8
        public void OffsetStreams([ValueSource(nameof(WavetableSignals))] ZipperSignal signal)
        {
            var results = new List<(ZipperResult r, bool jittered)>();
            foreach (var (name, sends) in ZipperTests.Schedules())
            {
                ZipperResult r = ZipperMeasure.Measure(signal, ZipperMeasure.WavetableOffset(signal), sends, name, withFloor: true);
                Debug.Log("P5M8 zipper: " + r);
                results.Add((r, name != "every 800 frames"));
            }
            foreach (var (r, jittered) in results)
            {
                Assert.That(double.IsNaN(r.residualDb) || double.IsNaN(r.floorResidualDb), Is.False, "measured: " + r);
                // Plan §5.7 as corrected at M8: within 1 dB of the floor every 800 frames; with jitter,
                // within 1.5 dB or adding at most -60 dB of the reference's energy (the ramps that
                // early sends cut short add about the same error whatever the floor).
                double added = AddedDb(r.residualDb, r.floorResidualDb);
                Debug.Log(Inv($"P5M8 zipper: {r.signal} {r.schedule}: {r.residualDb - r.floorResidualDb:F1} dB above the floor, adding {added:F1} dB"));
                if (jittered) Assert.That(r.residualDb <= r.floorResidualDb + 1.5 || added <= -60.0, "plan §5.7: " + r);
                else Assert.That(r.residualDb, Is.LessThanOrEqualTo(r.floorResidualDb + 1.0), "plan §5.7: " + r);
                if (r.floorResidualDb <= -41.0) Assert.That(r.residualDb, Is.LessThanOrEqualTo(jittered ? ZipperTargets.ResidualJittered : ZipperTargets.Residual), "residual: " + r);
                if (double.IsNaN(r.sidebandsDb)) continue;
                Assert.That(r.sidebandsDb, Is.LessThanOrEqualTo(ZipperTargets.Sidebands), "sidebands: " + r);
                Assert.That(r.sidebandsDb, Is.LessThanOrEqualTo(r.floorSidebandsDb + (jittered ? 1.5 : 1.0)), "sidebands against the floor: " + r);
                Assert.That(r.spreadDb, Is.LessThanOrEqualTo(r.floorSpreadDb + 1.5), "20-500 Hz against the floor: " + r);
            }
        }

        /// <summary>The energy a residual adds to its floor's, relative to the reference, in dB (-200 when none).</summary>
        static double AddedDb(double residualDb, double floorDb)
        {
            double added = Math.Pow(10, residualDb / 10) - Math.Pow(10, floorDb / 10);
            return added <= 0 ? -200 : 10 * Math.Log10(added);
        }

        // ------------------------------------------------------------------ cost

        /// <summary>Sixteen routes in use, on eight notes of the Plain configuration, against Plain alone (explicit; run unlocked).</summary>
        [Test, Explicit, Category("SoundPerformance")] // Phase 5, M8
        public void SixteenRoutesCost()
        {
            Setup plain = WavetableSynthTests.PlainSetup();
            Setup routed = WavetableSynthTests.PlainSetup();
            With(routed, (W.Macro1, 0.5f), (W.Macro2, 0.3f), (W.ModWheel, 0.2f));
            Lfo(0, ModulatorTrigger.Note, 3f, D.Position, 0.1f, routed);
            Lfo(1, ModulatorTrigger.Free, 0.7f, D.Filter1Cutoff, 0.1f, routed);
            Lfo(2, ModulatorTrigger.Note, 5f, D.Pitch, 0.01f, routed);
            Lfo(3, ModulatorTrigger.Free, 0.2f, D.Pan, 0.3f, routed);
            var sources = new[] { S.Envelope1, S.Envelope2, S.Envelope3, S.Velocity, S.Key, S.Random, S.NoteX, S.NoteY, S.ModWheel, S.Macro1, S.Macro2, S.Modulator1 };
            var destinations = new[] { D.Osc2Position, D.Filter2Cutoff, D.Osc3Level, D.Level, D.Osc1Warp, D.Osc2Pitch, D.FilterMix, D.Filter1Resonance, D.NoiseLevel, D.Cutoff, D.Osc3Position, D.Modulator3Rate };
            for (int r = 4; r < WavetableParameters.Routes; r++)
                Route(r, sources[r - 4], destinations[r - 4], 0.05f, r % 3 == 0 ? S.Macro2 : S.None, routed);
            List<SynthEvent> notes = WavetableSynthTests.EightHeld();
            double a = WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, plain, notes);
            double b = WavetableSynthTests.EngineSecondsPerSecond(_bank.Bank, routed, notes);
            double ns(double x) => x * 1e9 / (8.0 * Sr);
            Debug.Log(Inv($"P5M8 cost: Plain {ns(a):F1} ns per note-sample ({1 / a:F1}x real time), with sixteen routes {ns(b):F1} ({1 / b:F1}x); the routes add {ns(b) - ns(a):F1} ns"));
            Assert.That(b, Is.GreaterThan(0));
        }
    }
}
