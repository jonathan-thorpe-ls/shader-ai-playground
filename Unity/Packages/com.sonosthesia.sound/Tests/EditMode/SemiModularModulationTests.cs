// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8, M11).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using static System.FormattableString;
using Rig = Sonosthesia.Sound.Tests.SemiModularRig;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The semi-modular instrument's envelopes, routes and what a note can be sent (phase 8, M11).</summary>
    public sealed unsafe class SemiModularModulationTests
    {
        const int Sr = Rig.Sr;
        const int Block = EngineLimits.ControlBlockFrames;
        Rig.Sounds _sounds;

        [OneTimeSetUp]
        public void Load() => _sounds = new Rig.Sounds();

        [OneTimeTearDown]
        public void Unload() => _sounds?.Dispose();

        Rig New()
        {
            var rig = new Rig(_sounds);
            for (int k = 0; k < SemiModularParameters.Envelopes; k++) rig.Shape(k, Rig.Held());
            return rig;
        }

        /// <summary>An envelope's value at each control update of a note held for some seconds.</summary>
        static List<float> Follow(Rig rig, int envelope, double seconds, double heldFor = double.MaxValue)
        {
            var values = new List<float>();
            rig.On(0, 1, 60);
            if (heldFor < seconds) rig.Off((long)(heldFor * Sr), 1);
            for (int f = 0; f < seconds * Sr; f += Block)
            {
                rig.Render(Block, Block);
                int v = rig.Of(1);
                if (v < 0) break;
                values.Add(rig.synth->Voice(v).Envelope(envelope));
            }
            return values;
        }

        static float At(List<float> values, double seconds) => values[(int)Math.Round(seconds * Sr / Block) - 1];

        // ------------------------------------------------------------------ envelopes

        [Test]
        public void AnEnvelopeOfSixtyFourPointsPassesThroughEachOfThem()
        {
            var shape = new EnvelopeShape { count = 64, sustain = -1, loopStart = -1, loopEnd = -1 };
            for (int i = 0; i < 64; i++) shape.SetPoint(i, i == 0 ? 0 : 0.02f, (i * 37 % 64) / 63f);
            using var rig = New().Shape(3, shape);
            List<float> values = Follow(rig, 3, 1.3);
            for (int i = 1; i < 64; i++) Assert.That(At(values, 0.02 * i), Is.EqualTo(shape.level[i]).Within(1e-5), "point " + i);
            Assert.That(values.Last(), Is.EqualTo(shape.level[63]), "it stays at the last");
        }

        [Test]
        public void ASegmentMayLastTwoMinutesAndATimeCanBeInBeats()
        {
            using (var rig = New().Shape(3, Rig.Points(-1, (0, 0), (100f, 1f))))
                Assert.That(At(Follow(rig, 3, 2), 2), Is.EqualTo(0.02).Within(1e-4));
            EnvelopeShape beats = Rig.Points(-1, (0, 0), (2f, 1f), (2f, 0f));
            beats.beats = true;
            using (var rig = New().Shape(3, beats).Set(SemiModularParameters.Tempo, 240))
            {
                List<float> values = Follow(rig, 3, 1);
                Assert.That(At(values, 0.25), Is.EqualTo(0.5).Within(0.01));
                Assert.That(At(values, 0.5), Is.EqualTo(1).Within(1e-5), "two beats at 240 a minute");
                Assert.That(At(values, 1), Is.EqualTo(0).Within(1e-5));
            }
        }

        [Test]
        public void AnEnvelopeStartsAgainInTempoWhileTheNoteIsHeld()
        {
            EnvelopeShape shape = Rig.Points(-1, (0, 0), (0.01f, 1f), (0.05f, 0f));
            shape.retriggerBeats = 0.5f;
            using var rig = New().Shape(3, shape).Shape(0, Rig.Held(1f)).Set(SemiModularParameters.Tempo, 120);
            List<float> values = Follow(rig, 3, 1.9, 1.1);
            var peaks = Enumerable.Range(1, values.Count - 2).Where(i => values[i] > 0.99f && values[i] >= values[i - 1] && values[i] > values[i + 1])
                .Select(i => (i + 1) * Block / (double)Sr).ToList();
            Assert.That(peaks.Count, Is.EqualTo(5), string.Join(" ", peaks));
            for (int i = 0; i < 5; i++) Assert.That(peaks[i], Is.EqualTo(0.01 + 0.25 * i).Within(0.0015));
        }

        [Test]
        public void APointsTimeAndLevelFollowAMacro()
        {
            EnvelopeShape shape = Rig.Points(-1, (0, 0), (0.1f, 0.5f), (1f, 0.5f));
            shape.timeMacro[1] = 2;
            shape.timeAmount[1] = 0.5f;
            shape.levelMacro[1] = 3;
            shape.levelAmount[1] = 1f;
            using var rig = New().Shape(3, shape).Set(SemiModularParameters.Macro1 + 1, 1).Set(SemiModularParameters.Macro1 + 2, 0.25f);
            List<float> values = Follow(rig, 3, 1);
            // Half of four octaves: 0.1 s becomes 0.4 s. The level 0.5 becomes 0.75.
            Assert.That(At(values, 0.2), Is.EqualTo(0.375).Within(0.005));
            Assert.That(At(values, 0.4), Is.EqualTo(0.75).Within(1e-4));
        }

        [Test]
        public void AShapeSentWhileANoteSoundsIsFollowedWithoutAJump()
        {
            using var rig = New();
            rig.On(0, 1, 57);
            for (int i = 0; i < 40; i++) rig.SendShape(9600 + 480 * i, 0, Rig.Points(2, (0, 0), (0.01f, 1), (0.05f, i % 2 == 0 ? 0.5f : 1f), (0.02f, 0)));
            float[] y = rig.Render(Sr);
            Assert.That(rig.synth->ShapesTaken, Is.EqualTo(40), "one for each event, so that its writer knows which cells are free");
            // A sine at 220 Hz and full level moves by 0.029 a sample at most; the level itself reaches its new height within a control block.
            float step = 0;
            for (int i = 1; i < y.Length; i++) step = Math.Max(step, Math.Abs(y[i] - y[i - 1]));
            Assert.That(step, Is.LessThan(0.029f + 0.5f / Block + 0.002f));
        }

        [Test]
        public void AShapeOfBadNumbersIsMadeSafe()
        {
            var shape = new EnvelopeShape { count = 900, sustain = 70, loopStart = 5, loopEnd = 2, retriggerBeats = float.NaN };
            for (int i = 0; i < 64; i++) shape.SetPoint(i, i % 2 == 0 ? float.NaN : -5, float.PositiveInfinity, 40);
            using var rig = New();
            rig.SendShape(0, 0, shape);
            rig.Send(SemiModularEvents.Shape(0, 9, 0));
            rig.Send(SemiModularEvents.Shape(0, 1, 4000));
            rig.On(1, 1, 60);
            rig.Off(4800, 1);
            Assert.That(rig.Render(Sr).All(v => float.IsFinite(v) && Math.Abs(v) <= 1.01f), Is.True);
            Assert.That(rig.synth->ShapesTaken, Is.EqualTo(3));
        }

        // ------------------------------------------------------------------ routes

        /// <summary>Every source reaches a destination, with the value it should have.</summary>
        [Test]
        public void EverySourceIsRead()
        {
            using var rig = New();
            rig.Set(SemiModularParameters.ModWheel, 0.3f);
            for (int m = 0; m < 8; m++) rig.Set(SemiModularParameters.Macro1 + m, 0.1f * (m + 1));
            for (int k = 0; k < 4; k++)
            {
                // Steps, held: 0.2, 0.3, 0.4, 0.5; the last two started by the note.
                int p = SemiModularParameters.Modulator(k);
                rig.Set(p, 1).Set(p + 6, 1).Set(p + 8, 0.2f + 0.1f * k).Set(p + 5, k < 2 ? 0 : 1);
            }
            for (int k = 0; k < 8; k++) rig.Shape(k, Rig.Points(1, (0, 0), (0.001f, 1f - 0.1f * k), (0.01f, 0)));
            var expected = new Dictionary<SemiModularSource, float> { [SemiModularSource.Velocity] = 0.6f, [SemiModularSource.Key] = 0.2f, [SemiModularSource.NoteX] = -0.4f, [SemiModularSource.NoteY] = 0.7f, [SemiModularSource.ModWheel] = 0.3f };
            for (int k = 0; k < 8; k++) expected[SemiModularSource.Envelope1 + k] = 1f - 0.1f * k;
            for (int k = 0; k < 4; k++) expected[SemiModularSource.Modulator1 + k] = 0.2f + 0.1f * k;
            for (int m = 0; m < 8; m++) expected[SemiModularSource.Macro1 + m] = 0.1f * (m + 1);
            // Twenty-four routes at a time: every source to a movable cell of its own.
            var sources = Enum.GetValues(typeof(SemiModularSource)).Cast<SemiModularSource>().Where(s => expected.ContainsKey(s)).ToList();
            rig.On(0, 1, 72, 0.6f);
            rig.Send(SynthEvent.Expression(0, 1, NoteExpression.X, -0.4f));
            rig.Send(SynthEvent.Expression(0, 1, NoteExpression.Y, 0.7f));
            for (int first = 0; first < sources.Count; first += 1)
            {
                rig.Send(SemiModularEvents.Set(0, SemiModularParameters.Route(0), (float)sources[first]));
                rig.Send(SemiModularEvents.Set(0, SemiModularParameters.Route(0) + 2, (float)SemiModularDestination.PanA));
                rig.Send(SemiModularEvents.Set(0, SemiModularParameters.Route(0) + 3, 1));
                rig.Render(4800);
                Assert.That(rig.synth->Voice(rig.Of(1)).Modulation(SemiModularDestination.PanA), Is.EqualTo(expected[sources[first]]).Within(1e-3), sources[first].ToString());
            }
            Assert.That(expected.Count, Is.EqualTo(SemiModularParameters.SourceCount - 2), "all but none and the random value");
        }

        [Test]
        public void EveryDestinationMovesWhatItNames()
        {
            // Modules whose first cells all move, in every slot.
            var over = new List<string>();
            for (int d = 1; d < SemiModularParameters.VoiceDestinations; d++)
            {
                var to = (SemiModularDestination)d;
                using var rig = New();
                rig.Put("A", ModuleType.Double, ("Interval", 0f)).Put("B", ModuleType.Fm).Put("C", ModuleType.Cascade, ("Copies", 2f), ("Falloff", 12f));
                foreach (string slot in new[] { "A1", "A2", "B1", "B2", "C1", "C2", "N1", "N2" }) rig.Put(slot, ModuleType.Ladder);
                rig.Set(SemiModularParameters.Macro1, 0.25f).Route(SemiModularSource.Macro1, to, 1);
                rig.On(0, 1, 60);
                rig.Render(480);
                SemiModularVoice voice = rig.synth->Voice(rig.Of(1));
                SemiModularParameters.CellOf(d, out int s, out _);
                DestinationSpec spec = SemiModularParameters.Destination(d, s >= 0 ? rig.synth->Module(s) : ModuleType.Off);
                if (Math.Abs(voice.Modulation(to) - 0.25f * spec.unit) > 1e-4) over.Add(Invariant($"{to}: {voice.Modulation(to)} and not {0.25f * spec.unit}"));
                if (!SemiModularParameters.CellOf(d, out int slotOf, out int cell)) continue;
                float base_ = rig.synth->Value(SemiModularParameters.Cell(slotOf, cell)), expected = spec.Moved(base_, 0.25f * spec.unit);
                if (expected == base_ || Math.Abs(voice.Cell(slotOf, cell) - expected) > 1e-3f * Math.Abs(expected)) over.Add(Invariant($"{to}: the cell is {voice.Cell(slotOf, cell)}, from {base_}, and not {expected}"));
            }
            Assert.That(over, Is.Empty, string.Join("\n", over));
        }

        [Test]
        public void ARouteToAnOutputSlotTakesOnlyWhatTheNotesShare()
        {
            double Echo(SemiModularSource from, SemiModularSource scale = SemiModularSource.None)
            {
                using var rig = New();
                rig.Put("O1", ModuleType.Delay, ("Time", 0.1f), ("Feedback", 0f)).Set("O1", "Mix", 0).Set(SemiModularParameters.Macro1, 1);
                rig.Route(from, SemiModularDestination.O1Mix, 0.5f, scale);
                rig.On(0, 1, 60);
                rig.Off(2400, 1);
                return rig.Render(9600).Skip(4800).Max(v => (double)Math.Abs(v));
            }
            Assert.That(Echo(SemiModularSource.Macro1), Is.GreaterThan(0.2));
            Assert.That(Echo(SemiModularSource.Velocity), Is.Zero);
            Assert.That(Echo(SemiModularSource.Macro1, SemiModularSource.Velocity), Is.Zero);
        }

        [Test]
        public void ACellThatHoldsAChoiceIsNotMoved()
        {
            using var rig = New();
            rig.Put("A", ModuleType.Sample).Route(SemiModularSource.Velocity, SemiModularDestination.ACell3, 1);
            rig.On(0, 1, 60);
            rig.Send(SemiModularEvents.Voice(0, 1, SemiModularDestination.ACell3, 1, 0));
            rig.Send(SynthEvent.VoiceValue(0, 1, (int)SemiModularDestination.ACell3, 2, 0));
            rig.Render(4800);
            Assert.That(rig.synth->Voice(rig.Of(1)).Cell(0, 2), Is.Zero, "the sample it plays");
        }

        // ------------------------------------------------------------------ what one note is sent

        [Test]
        public void ANoteTakesOffsetsAndValuesOfItsOwn()
        {
            using var rig = New();
            rig.Put("A1", ModuleType.Filter, ("Cutoff", 1000f));
            rig.On(0, 1, 60);
            rig.On(0, 2, 64);
            rig.Render(480);
            SemiModularDestination cutoff = SemiModularDestination.A1Cell1;
            float Cut(int id) => rig.synth->Voice(rig.Of(id)).Cell(3, 0);
            rig.Send(SemiModularEvents.Voice(480, 1, cutoff, 1, 3200));
            rig.Render(1600);
            Assert.That(Cut(1), Is.EqualTo(1000 * Math.Sqrt(2)).Within(20), "half way along an octave");
            rig.Render(1920);
            Assert.That(Cut(1), Is.EqualTo(2000).Within(1));
            Assert.That(Cut(2), Is.EqualTo(1000).Within(1), "the other note keeps the patch's");
            rig.Send(SynthEvent.VoiceValue(0, 1, (int)cutoff, 300, 0));
            rig.Render(480);
            Assert.That(Cut(1), Is.EqualTo(600).Within(1), "an octave above its own value");
            rig.Send(SynthEvent.ClearVoiceValue(0, 1, (int)cutoff));
            rig.Send(SemiModularEvents.Voice(0, 1, cutoff, 0, 0));
            rig.Render(480);
            Assert.That(Cut(1), Is.EqualTo(1000).Within(1));
            rig.Send(SemiModularEvents.Voice(0, 99, cutoff, 0, 0));
            rig.Render(64);
            Assert.That(rig.synth->VoiceEventsUnmatched, Is.EqualTo(1));
        }

        [Test]
        public void WhatANoteWasSentForACellIsNotForTheNextModule()
        {
            using var rig = New();
            rig.Put("A1", ModuleType.Filter);
            rig.On(0, 1, 60);
            rig.Send(SemiModularEvents.Voice(0, 1, SemiModularDestination.A1Cell1, 3, 0));
            rig.Send(SynthEvent.VoiceValue(0, 1, (int)SemiModularDestination.A1Cell2, 1, 0));
            rig.Render(960);
            rig.Send(SemiModularEvents.Set(0, rig.Parameter("A1", "Type"), Rig.Index("A1", ModuleType.Ladder)));
            rig.Render(4800);
            SemiModularVoice voice = rig.synth->Voice(rig.Of(1));
            Assert.That(voice.ModuleIn(3), Is.EqualTo(ModuleType.Ladder));
            Assert.That(voice.Cell(3, 0), Is.EqualTo(ModuleCatalogue.Cell(ModuleType.Ladder, 0).defaultValue));
            Assert.That(voice.Cell(3, 1), Is.EqualTo(ModuleCatalogue.Cell(ModuleType.Ladder, 1).defaultValue));
        }

        [Test]
        public void ANotesPitchIsItsOwnValueItsOffsetAndTheBend()
        {
            using var rig = New();
            rig.On(0, 1, 60);
            rig.Send(SynthEvent.VoiceValue(0, 1, (int)SemiModularDestination.Pitch, 69, 0));
            rig.Send(SemiModularEvents.Voice(0, 1, SemiModularDestination.Pitch, -12, 0));
            rig.Set(SemiModularParameters.PitchBend, 0.5f).Set(SemiModularParameters.BendRange, 24);
            float[] y = rig.Render(Sr);
            Assert.That(ToneCheck.Amplitude(y, 440, 4800), Is.GreaterThan(0.97));
        }

        [Test]
        public void StageFactorsReachEveryEnvelopeOfTheNote()
        {
            foreach (int envelope in new[] { 0, 5 })
            {
                using var rig = New();
                for (int k = 0; k < 8; k++) rig.Shape(k, Rig.Points(1, (0, 0), (0.1f, 1f), (0.1f, 0)));
                rig.Send(SemiModularEvents.Voice(0, 1, SemiModularDestination.Peak, -0.5f, 0));
                rig.On(0, 1, 60);
                rig.Send(SemiModularEvents.Voice(0, 1, SemiModularDestination.Attack, 1, 0));
                rig.Send(SemiModularEvents.Voice(0, 1, SemiModularDestination.Release, -1, 0));
                rig.Send(SemiModularEvents.Voice(0, 1, SemiModularDestination.Peak, -0.5f, 0));
                rig.Off((long)(0.3 * Sr), 1);
                var values = new List<float>();
                for (int f = 0; f < 0.4 * Sr && (f == 0 || rig.Of(1) >= 0); f += Block)
                {
                    rig.Render(Block, Block);
                    if (rig.Of(1) >= 0) values.Add(rig.synth->Voice(rig.Of(1)).Envelope(envelope));
                }
                Assert.That(At(values, 0.1), Is.EqualTo(0.25).Within(0.01), "half way up an attack twice as long, at half its height");
                Assert.That(At(values, 0.2), Is.EqualTo(0.5).Within(0.01));
                Assert.That(At(values, 0.325), Is.EqualTo(0.25).Within(0.02), "half way down a release half as long");
            }
        }

        /// <summary>A note that waits for the slot of another keeps what it is sent meanwhile.</summary>
        [Test]
        public void ANoteThatWaitsKeepsWhatItIsSent()
        {
            using var rig = New();
            for (int i = 0; i < 9; i++) rig.On(0, i, 50 + i);
            rig.On(10, 20, 72);
            rig.Send(SemiModularEvents.Voice(20, 20, SemiModularDestination.PanA, 0.7f, 0));
            rig.Render(960);
            Assert.That(rig.synth->Voice(rig.Of(20)).Offset(SemiModularDestination.PanA), Is.EqualTo(0.7f));
        }
    }
}
