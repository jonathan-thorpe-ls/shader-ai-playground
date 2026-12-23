using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;

namespace Sonosthesia.Midi.Tests
{
    public sealed class MidiNoteEncoderTests
    {
        private static MidiNoteEncoder Mpe(int members = 15, bool configuration = false, float range = 48f)
        {
            MidiNoteEncoderSettings settings = MidiNoteEncoderSettings.Mpe;
            settings.zoneMembers = members;
            settings.sendConfiguration = configuration;
            settings.memberBendRange = range;
            return new MidiNoteEncoder(settings);
        }

        [Test]
        public void APlainNoteIsExpressionThenNoteOnThenNoteOff()
        {
            MidiNoteEncoder encoder = new(MidiNoteEncoderSettings.Plain);
            RecordingMidiOutput output = new();
            int handle = encoder.Begin(new MidiNoteValues(60f, 1f), 10, output);
            encoder.End(handle, 0.5f, 20, output);
            Assert.That(output.Messages.ToArray().Select(m => m.Message), Is.EqualTo(new[]
            {
                MidiMessage.PitchBendMessage(0, 8192),
                MidiMessage.ControlChange(0, 74, 0),
                MidiMessage.NoteOn(0, 60, 127),
                MidiMessage.NoteOff(0, 60, 64),
            }));
            Assert.That(output.Messages.ToArray().Select(m => m.Time), Is.EqualTo(new long[] { 10, 10, 10, 20 }));
            Assert.That(encoder.ActiveCount, Is.Zero);
        }

        [Test]
        public void ThePitchsFractionBecomesBend()
        {
            MidiNoteEncoder encoder = new(MidiNoteEncoderSettings.Plain);
            RecordingMidiOutput output = new();
            int handle = encoder.Begin(new MidiNoteValues(60.4f, 0.5f), 0, output);
            Assert.That(encoder.KeyOf(handle), Is.EqualTo(60));
            MidiMessage bend = output.OfKind(MidiMessageKind.PitchBend).Single();
            Assert.That(MidiValues.BendToUnit(bend.PitchBend) * 2f, Is.EqualTo(0.4f).Within(0.001f));

            handle = encoder.Begin(new MidiNoteValues(61.6f, 0.5f), 0, output);
            Assert.That(encoder.KeyOf(handle), Is.EqualTo(62), "The key is the nearest.");
        }

        [Test]
        public void PlainPressureIsPolyphonicAndFollowsTheNoteOn()
        {
            MidiNoteEncoder encoder = new(MidiNoteEncoderSettings.Plain);
            RecordingMidiOutput output = new();
            int handle = encoder.Begin(new MidiNoteValues(60f, 0.5f, pressure: 0.5f), 0, output);
            MidiMessage[] sent = output.Messages.ToArray().Select(m => m.Message).ToArray();
            int noteOn = Array.FindIndex(sent, m => m.Kind == MidiMessageKind.NoteOn);
            int pressure = Array.FindIndex(sent, m => m.Kind == MidiMessageKind.PolyPressure);
            Assert.That(pressure, Is.GreaterThan(noteOn));
            Assert.That(sent[pressure].Data2, Is.EqualTo(64));
            encoder.Change(handle, new MidiNoteValues(60f, 0.5f, pressure: 0.5f), 1, output);
            Assert.That(output.Count, Is.EqualTo(sent.Length), "Nothing changed, nothing sent.");
        }

        [Test]
        public void AChangeIsSentOnlyWhenItMovesAStep()
        {
            MidiNoteEncoder encoder = Mpe();
            RecordingMidiOutput output = new();
            int handle = encoder.Begin(new MidiNoteValues(60f, 0.8f, slide: 0.5f), 0, output);
            int before = output.Count;
            encoder.Change(handle, new MidiNoteValues(60f, 0.8f, slide: 0.501f), 1, output);
            Assert.That(output.Count, Is.EqualTo(before), "Less than a step of seven bits.");
            encoder.Change(handle, new MidiNoteValues(60f, 0.8f, slide: 0.52f, bend: 0.001f), 1, output);
            Assert.That(output.Count, Is.EqualTo(before + 1), "The slide moved a step; the bend did not (48 / 8192 is 0.006).");
            encoder.Change(handle, new MidiNoteValues(60f, 0.8f, slide: 0.52f, bend: 0.01f), 1, output);
            Assert.That(output[output.Count - 1].Message.Kind, Is.EqualTo(MidiMessageKind.PitchBend));
        }

        [Test]
        public void MpeGivesEachNoteAFreeMemberChannel()
        {
            MidiNoteEncoder encoder = Mpe();
            RecordingMidiOutput output = new();
            int[] handles = Enumerable.Range(0, 15).Select(i => encoder.Begin(new MidiNoteValues(60 + i, 0.8f), 0, output)).ToArray();
            Assert.That(handles.Select(encoder.ChannelOf), Is.EquivalentTo(Enumerable.Range(1, 15)));
            Assert.That(encoder.Shared, Is.Zero);
        }

        [Test]
        public void TheChannelWhoseNoteEndedLongestAgoIsTakenFirst()
        {
            MidiNoteEncoder encoder = Mpe(members: 3);
            RecordingMidiOutput output = new();
            int a = encoder.Begin(new MidiNoteValues(60, 1), 0, output);
            int b = encoder.Begin(new MidiNoteValues(61, 1), 0, output);
            int c = encoder.Begin(new MidiNoteValues(62, 1), 0, output);
            int channelA = encoder.ChannelOf(a), channelB = encoder.ChannelOf(b), channelC = encoder.ChannelOf(c);
            encoder.End(b, 0, 1, output);
            encoder.End(a, 0, 2, output);
            encoder.End(c, 0, 3, output);
            int d = encoder.Begin(new MidiNoteValues(63, 1), 4, output);
            int e = encoder.Begin(new MidiNoteValues(64, 1), 4, output);
            Assert.That(encoder.ChannelOf(d), Is.EqualTo(channelB), "B's note ended first.");
            Assert.That(encoder.ChannelOf(e), Is.EqualTo(channelA));
            Assert.That(channelC, Is.Not.EqualTo(channelA).And.Not.EqualTo(channelB));
        }

        [Test]
        public void BeyondTheMembersNotesShareAndAreCounted()
        {
            MidiNoteEncoder encoder = Mpe(members: 2);
            RecordingMidiOutput output = new();
            int[] handles = Enumerable.Range(0, 5).Select(i => encoder.Begin(new MidiNoteValues(60 + i, 1), 0, output)).ToArray();
            Assert.That(encoder.Shared, Is.EqualTo(3));
            Assert.That(handles.Select(encoder.ChannelOf).GroupBy(c => c).Select(g => g.Count()).OrderBy(n => n),
                Is.EqualTo(new[] { 2, 3 }), "Shared evenly, the fewest notes first.");
        }

        [Test]
        public void MpeExpressionIsSentOnTheNotesChannelBeforeItsNoteOn()
        {
            MidiNoteEncoder encoder = Mpe();
            RecordingMidiOutput output = new();
            encoder.Begin(new MidiNoteValues(60f, 0.8f, bend: 1f, pressure: 0.3f, slide: 0.6f), 0, output);
            MidiMessage[] sent = output.Messages.ToArray().Select(m => m.Message).ToArray();
            Assert.That(sent.Select(m => m.Kind), Is.EqualTo(new[]
            {
                MidiMessageKind.PitchBend, MidiMessageKind.ControlChange, MidiMessageKind.ChannelPressure, MidiMessageKind.NoteOn
            }));
            Assert.That(sent.Select(m => m.Channel).Distinct().Single(), Is.EqualTo(1));
        }

        [Test]
        public void TheConfigurationIsSentBeforeTheFirstNote()
        {
            MidiNoteEncoder encoder = Mpe(members: 10, configuration: true, range: 24f);
            RecordingMidiOutput output = new();
            encoder.Begin(new MidiNoteValues(60f, 0.8f), 0, output);
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Mpe);
            foreach (TimedMidiMessage message in output.Messages.ToArray())
                decoder.Process(message, null);
            Assert.That(decoder.LowerZoneMembers, Is.EqualTo(10));
            Assert.That(decoder.BendRangeOf(1), Is.EqualTo(24f));
            Assert.That(decoder.BendRangeOf(10), Is.EqualTo(24f));
            Assert.That(encoder.ConfigurationSent, Is.True);

            int selections = output.OfKind(MidiMessageKind.ControlChange).Count(m => m.Controller == 101);
            encoder.Begin(new MidiNoteValues(61f, 0.8f), 0, output);
            Assert.That(output.OfKind(MidiMessageKind.ControlChange).Count(m => m.Controller == 101), Is.EqualTo(selections), "Once.");
        }

        [Test]
        public void EndAllEndsEveryNoteItStarted()
        {
            MidiNoteEncoder encoder = Mpe();
            RecordingMidiOutput output = new();
            for (int i = 0; i < 20; i++) encoder.Begin(new MidiNoteValues(40 + i, 1), 0, output);
            encoder.EndAll(5, output);
            Assert.That(encoder.ActiveCount, Is.Zero);
            Assert.That(output.Sounding, Is.Zero);
            Assert.That(output.OfKind(MidiMessageKind.NoteOff).Count, Is.EqualTo(20));
        }

        [Test]
        public void EncodedNotesDecodeToTheSameValues()
        {
            MidiNoteEncoder encoder = Mpe(configuration: true);
            RecordingMidiOutput output = new();
            MidiNoteValues[] values =
            {
                new(60.25f, 0.9f, bend: -3f, pressure: 0.4f, slide: 0.1f),
                new(64f, 0.5f, bend: 12f, pressure: 1f, slide: 0.9f),
                new(67.5f, 0.2f, bend: 0f, pressure: 0f, slide: 0.5f),
            };
            int[] handles = values.Select(v => encoder.Begin(v, 0, output)).ToArray();
            values[1].Bend = -7f;
            values[1].Pressure = 0.25f;
            encoder.Change(handles[1], values[1], 1, output);

            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Mpe);
            foreach (TimedMidiMessage message in output.Messages.ToArray())
                decoder.Process(message, null);
            MidiNote[] notes = decoder.Notes.ToArray();
            Assert.That(notes.Length, Is.EqualTo(3));
            for (int i = 0; i < 3; i++)
            {
                Assert.That(notes[i].Pitch, Is.EqualTo(values[i].Pitch + values[i].Bend).Within(0.01f), $"note {i}");
                Assert.That(notes[i].Pressure, Is.EqualTo(values[i].Pressure).Within(0.5f / 127f));
                Assert.That(notes[i].Slide, Is.EqualTo(values[i].Slide).Within(0.5f / 127f));
                Assert.That(notes[i].Velocity, Is.EqualTo(values[i].Velocity).Within(0.5f / 127f));
            }
        }

        [Test]
        public void EncodingAllocatesNothing()
        {
            MidiNoteEncoder encoder = Mpe(configuration: true);
            RecordingMidiOutput output = new(capacity: 1 << 16);
            int[] handles = new int[8];
            Action encode = () =>
            {
                output.Clear();
                for (int n = 0; n < handles.Length; n++)
                    handles[n] = encoder.Begin(new MidiNoteValues(48 + n, 0.7f, slide: 0.3f), 0, output);
                for (int step = 0; step < 50; step++)
                    for (int n = 0; n < handles.Length; n++)
                        encoder.Change(handles[n], new MidiNoteValues(48 + n, 0.7f, bend: step * 0.1f, pressure: step / 50f, slide: 0.3f), step, output);
                encoder.EndAll(100, output);
            };
            encode();
            Assert.That(AllocationProbe.SteadyAllocation(encode), Is.Zero);
        }
    }
}
