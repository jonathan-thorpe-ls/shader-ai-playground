using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;

namespace Sonosthesia.Midi.Tests
{
    public sealed class MidiNoteDecoderTests
    {
        private const float Tolerance = 0.002f;

        private static void Play(MidiNoteDecoder decoder, IMidiNoteListener listener, IEnumerable<TimedMidiMessage> messages)
        {
            foreach (TimedMidiMessage message in messages)
                decoder.Process(message, listener);
        }

        private static TimedMidiMessage At(long time, MidiMessage message) => new(time, message);

        [Test]
        public void APlainKeyboardGivesTheNotesItPlayed()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            Play(decoder, listener, MidiSequences.Parse(MidiSequences.PlainKeyboard));

            Assert.That(listener.Begins.Select(n => n.Key), Is.EqualTo(new[] { 60, 64, 67, 60 }));
            Assert.That(listener.Begins.Select(n => n.Id), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            Assert.That(listener.Begins[0].Velocity, Is.EqualTo(100 / 127f).Within(1e-6));
            Assert.That(listener.Begins[0].BeginTime, Is.EqualTo(0));
            // Ends: 400 ends the first C (the oldest), 450 the second, 500 the E (note-on 0), 600 the G.
            Assert.That(listener.Ends.Select(e => e.note.Id), Is.EqualTo(new[] { 1, 4, 2, 3 }));
            Assert.That(listener.Ends.All(e => e.reason == MidiNoteEndReason.Released), Is.True);
            Assert.That(listener.Ends[0].note.ReleaseVelocity, Is.EqualTo(0x40 / 127f).Within(1e-6));
            Assert.That(listener.Ends[0].note.Time, Is.EqualTo(400_000));
            Assert.That(decoder.Count, Is.Zero);
            Assert.That(decoder.UnmatchedEnds, Is.Zero);
        }

        [Test]
        public void ThePlainChannelsBendMovesEveryNoteOnIt()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            Play(decoder, listener, MidiSequences.Parse(MidiSequences.PlainKeyboard).Where(m => m.Time <= 150_000));
            // E0 00 50: 0x50 << 7 = 10240: (10240 - 8192) / 8191 * 2 semitones.
            float expected = (10240 - 8192) / 8191f * 2f;
            Assert.That(decoder.Notes.ToArray().Select(n => n.Bend), Is.All.EqualTo(expected).Within(1e-5));
            Assert.That(listener.Changes.Count, Is.EqualTo(3));
            Assert.That(decoder.Notes[0].Pitch, Is.EqualTo(60 + expected).Within(1e-5));
        }

        [Test]
        public void ANoteBegunAfterABendTakesIt()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            Play(decoder, listener, MidiSequences.Parse(MidiSequences.PlainKeyboard).Where(m => m.Time <= 200_000));
            Assert.That(listener.Begins[3].Bend, Is.EqualTo((10240 - 8192) / 8191f * 2f).Within(1e-5));
        }

        [Test]
        public void PolyPressureReachesItsKeyAndChannelPressureTheChannel()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            Play(decoder, listener, MidiSequences.Parse(MidiSequences.PlainKeyboard).Where(m => m.Time <= 250_000));
            MidiNote[] notes = decoder.Notes.ToArray();
            Assert.That(notes.Where(n => n.Key == 60).Select(n => n.Pressure), Is.All.EqualTo(0x60 / 127f).Within(1e-6),
                "Both notes of the key take its polyphonic pressure.");
            Assert.That(notes.Where(n => n.Key != 60).Select(n => n.Pressure), Is.All.Zero);

            decoder.Process(At(300_000, MidiMessage.ChannelPressureMessage(0, 0x40)), listener);
            Assert.That(decoder.Notes.ToArray().Select(n => n.Pressure), Is.All.EqualTo(0x40 / 127f).Within(1e-6));
        }

        [Test]
        public void ControllersArePassedOnAndThePedalHoldsNothing()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            Play(decoder, listener, MidiSequences.Parse(MidiSequences.PlainKeyboard));
            Assert.That(listener.Controls, Is.EqualTo(new[] { (0, 1, 0x20), (0, 64, 0x7F), (0, 64, 0) }));
            Assert.That(listener.Ends.Count, Is.EqualTo(4), "Notes end at their note-off, pedal down or not (D7).");
        }

        [Test]
        public void SlideIsController74OfTheChannel()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            decoder.Process(At(0, MidiMessage.NoteOn(2, 60, 100)), listener);
            decoder.Process(At(1, MidiMessage.ControlChange(2, 74, 127)), listener);
            decoder.Process(At(2, MidiMessage.ControlChange(3, 74, 10)), listener);
            Assert.That(decoder.Notes[0].Slide, Is.EqualTo(1f));
            Assert.That(listener.Changes.Count, Is.EqualTo(1));
            Assert.That(listener.Events.Last(), Is.EqualTo("change 1 Slide"));
        }

        [Test]
        public void TheBendRangeFollowsRegisteredParameterZero()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            ScriptedMidiInput input = new();
            input.AddBytes(0, 0xB0, 101, 0, 100, 0, 6, 12, 38, 50, 101, 127, 100, 127);
            input.AddBytes(0, 0x90, 60, 100, 0xE0, 0x7F, 0x7F);
            input.ManualClock.Now = 1;
            Span<TimedMidiMessage> buffer = new TimedMidiMessage[32];
            int count = input.Read(buffer);
            for (int i = 0; i < count; i++) decoder.Process(buffer[i], listener);
            Assert.That(decoder.BendRangeOf(0), Is.EqualTo(12.5f).Within(1e-6));
            Assert.That(decoder.Notes[0].Bend, Is.EqualTo(12.5f).Within(1e-5));

            // Data entry with no parameter selected, or with an NRPN selected, changes nothing.
            decoder.Process(At(2, MidiMessage.ControlChange(0, 6, 3)), listener);
            decoder.Process(At(3, MidiMessage.ControlChange(0, 99, 0)), listener);
            decoder.Process(At(4, MidiMessage.ControlChange(0, 98, 0)), listener);
            decoder.Process(At(5, MidiMessage.ControlChange(0, 6, 3)), listener);
            Assert.That(decoder.BendRangeOf(0), Is.EqualTo(12.5f).Within(1e-6));
        }

        [Test]
        public void AllNotesOffEndsTheChannelsNotes()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            decoder.Process(At(0, MidiMessage.NoteOn(0, 60, 100)), listener);
            decoder.Process(At(0, MidiMessage.NoteOn(1, 61, 100)), listener);
            decoder.Process(At(1, MidiMessage.ControlChange(0, 123, 0)), listener);
            Assert.That(listener.Ends.Select(e => (e.note.Key, e.reason)), Is.EqualTo(new[] { (60, MidiNoteEndReason.AllNotesOff) }));
            Assert.That(decoder.Count, Is.EqualTo(1));
        }

        [Test]
        public void AnInterruptionEndsEveryNoteAndForgetsTheChannels()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            decoder.Process(At(0, MidiMessage.PitchBendMessage(0, 16383)), listener);
            decoder.Process(At(0, MidiMessage.NoteOn(0, 60, 100)), listener);
            decoder.Process(At(0, MidiMessage.NoteOn(0, 62, 100)), listener);
            decoder.Interrupt(5, listener);
            Assert.That(listener.Ends.Select(e => e.reason), Is.All.EqualTo(MidiNoteEndReason.Interrupted));
            Assert.That(listener.Ends.Select(e => e.note.Time), Is.All.EqualTo(5));
            decoder.Process(At(6, MidiMessage.NoteOn(0, 60, 100)), listener);
            Assert.That(decoder.Notes[0].Bend, Is.Zero, "The bend from before the interruption is forgotten.");
        }

        [Test]
        public void NotesBeyondTheMaximumAreDroppedAndCounted()
        {
            MidiNoteDecoderSettings settings = MidiNoteDecoderSettings.Plain;
            settings.maximumNotes = 4;
            MidiNoteDecoder decoder = new(settings);
            CountingNoteListener listener = new();
            for (int key = 0; key < 6; key++)
                decoder.Process(At(0, MidiMessage.NoteOn(0, key, 100)), listener);
            Assert.That(decoder.Count, Is.EqualTo(4));
            Assert.That(decoder.DroppedNotes, Is.EqualTo(2));
            decoder.Process(At(0, MidiMessage.NoteOff(0, 99)), listener);
            Assert.That(decoder.UnmatchedEnds, Is.EqualTo(1));
        }

        [Test]
        public void IdsAreNeverGivenTwice()
        {
            MidiNoteDecoder decoder = new();
            RecordingNoteListener listener = new();
            for (int i = 0; i < 50; i++)
            {
                decoder.Process(At(i, MidiMessage.NoteOn(0, 60, 100)), listener);
                decoder.Process(At(i, MidiMessage.NoteOff(0, 60)), listener);
            }
            Assert.That(listener.Begins.Select(n => n.Id).Distinct().Count(), Is.EqualTo(50));
        }

        [Test]
        public void DecodingAllocatesNothing()
        {
            List<TimedMidiMessage> plain = MidiSequences.Parse(MidiSequences.PlainKeyboard);
            List<TimedMidiMessage> mpe = MidiSequences.Parse(MidiSequences.MpeInstrument);
            TimedMidiMessage[] all = plain.Concat(mpe).ToArray();
            MidiNoteDecoder plainDecoder = new(MidiNoteDecoderSettings.Plain);
            MidiNoteDecoder mpeDecoder = new(MidiNoteDecoderSettings.Mpe);
            CountingNoteListener listener = new();
            Action decode = () =>
            {
                for (int round = 0; round < 50; round++)
                {
                    foreach (TimedMidiMessage message in all)
                    {
                        plainDecoder.Process(message, listener);
                        mpeDecoder.Process(message, listener);
                    }
                    plainDecoder.Interrupt(0, listener);
                    mpeDecoder.Interrupt(0, listener);
                }
            };
            decode();
            Assert.That(AllocationProbe.SteadyAllocation(decode), Is.Zero);
            Assert.That(listener.Begins, Is.GreaterThan(0));
        }

        // ------------------------------------------------------------------ MPE

        [Test]
        public void AnMpeInstrumentGivesEachNoteItsOwnExpression()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Mpe);
            RecordingNoteListener listener = new();
            List<TimedMidiMessage> sequence = MidiSequences.Parse(MidiSequences.MpeInstrument);
            Play(decoder, listener, sequence.Where(m => m.Time < 50_000));

            Assert.That(decoder.LowerZoneMembers, Is.EqualTo(15));
            MidiNote[] notes = decoder.Notes.ToArray();
            Assert.That(notes.Select(n => (n.Channel, n.Key)), Is.EqualTo(new[] { (1, 60), (2, 64), (4, 67) }));
            Assert.That(notes.Select(n => n.Role), Is.All.EqualTo(MpeChannelRole.LowerMember));

            // Note 1 bent up two semitones over the member range of 48, its pressure and slide its own.
            Assert.That(notes[0].Bend, Is.EqualTo(2f).Within(0.01f));
            Assert.That(notes[0].Pressure, Is.EqualTo(0x30 / 127f).Within(1e-6));
            Assert.That(notes[0].Slide, Is.EqualTo(0x70 / 127f).Within(1e-6));
            // Note 2 untouched by note 1's expression.
            Assert.That(notes[1].Bend, Is.Zero);
            Assert.That(notes[1].Pressure, Is.Zero);
            Assert.That(notes[1].Slide, Is.EqualTo(0x40 / 127f).Within(1e-6));
            Assert.That(notes[2].Slide, Is.EqualTo(0x10 / 127f).Within(1e-6));
            Assert.That(notes[2].Velocity, Is.EqualTo(0x70 / 127f).Within(1e-6));
        }

        [Test]
        public void TheMastersBendMovesEveryNoteOfTheZone()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Mpe);
            RecordingNoteListener listener = new();
            List<TimedMidiMessage> sequence = MidiSequences.Parse(MidiSequences.MpeInstrument);
            Play(decoder, listener, sequence.Where(m => m.Time <= 50_000));
            MidiNote[] notes = decoder.Notes.ToArray();
            Assert.That(notes[0].Bend, Is.EqualTo(2f - 1f).Within(0.01f), "Its own two semitones, less the master's one.");
            Assert.That(notes[1].Bend, Is.EqualTo(-1f).Within(Tolerance));
            Assert.That(notes[2].Bend, Is.EqualTo(-1f).Within(Tolerance));

            Play(decoder, listener, sequence.Where(m => m.Time > 50_000));
            Assert.That(decoder.Count, Is.Zero);
            Assert.That(listener.Ends.Select(e => e.note.ReleaseVelocity), Is.EqualTo(new[] { 0x30 / 127f, 0f, 1f }).Within(1e-6));
        }

        [Test]
        public void TheMpeRangesAreFortyEightAndTwoByDefault()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Mpe);
            Assert.That(decoder.BendRangeOf(0), Is.EqualTo(2f));
            for (int c = 1; c <= 15; c++)
            {
                Assert.That(decoder.RoleOf(c), Is.EqualTo(MpeChannelRole.LowerMember));
                Assert.That(decoder.BendRangeOf(c), Is.EqualTo(48f));
            }
        }

        [Test]
        public void ABendRangeSentOnAMemberSetsEveryMember()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Mpe);
            RecordingNoteListener listener = new();
            decoder.Process(At(0, MidiMessage.ControlChange(3, 101, 0)), listener);
            decoder.Process(At(0, MidiMessage.ControlChange(3, 100, 0)), listener);
            decoder.Process(At(0, MidiMessage.ControlChange(3, 6, 24)), listener);
            for (int c = 1; c <= 15; c++)
                Assert.That(decoder.BendRangeOf(c), Is.EqualTo(24f));
            Assert.That(decoder.BendRangeOf(0), Is.EqualTo(2f), "The master keeps its own.");
        }

        [Test]
        public void TheConfigurationMessageSetsTheZones()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Mpe);
            RecordingNoteListener listener = new();
            decoder.Process(At(0, MidiMessage.NoteOn(9, 60, 100)), listener);
            MidiPattern pattern = new MidiPattern().MpeConfiguration(0f, 0, 7).MpeConfiguration(0f, 15, 7);
            ScriptedMidiInput input = new();
            foreach (MidiPatternStep step in pattern.ToList()) input.AddBytes(1, step.bytes);
            input.ManualClock.Now = 1;
            Span<TimedMidiMessage> buffer = new TimedMidiMessage[64];
            int count = input.Read(buffer);
            for (int i = 0; i < count; i++) decoder.Process(buffer[i], listener);

            Assert.That(decoder.LowerZoneMembers, Is.EqualTo(7));
            Assert.That(decoder.UpperZoneMembers, Is.EqualTo(7));
            Assert.That(decoder.RoleOf(0), Is.EqualTo(MpeChannelRole.LowerMaster));
            Assert.That(decoder.RoleOf(7), Is.EqualTo(MpeChannelRole.LowerMember));
            Assert.That(decoder.RoleOf(8), Is.EqualTo(MpeChannelRole.UpperMember));
            Assert.That(decoder.RoleOf(15), Is.EqualTo(MpeChannelRole.UpperMaster));
            Assert.That(listener.Ends.Select(e => e.reason), Is.EqualTo(new[] { MidiNoteEndReason.Reconfigured }),
                "The note on channel 10 was on a member of the lower zone, now of the upper.");
        }

        [Test]
        public void AnUpperZoneTakesTheTopChannels()
        {
            MidiNoteDecoderSettings settings = MidiNoteDecoderSettings.Mpe;
            settings.lowerZoneMembers = 0;
            settings.upperZoneMembers = 3;
            MidiNoteDecoder decoder = new(settings);
            Assert.That(Enumerable.Range(0, 16).Select(decoder.RoleOf), Is.EqualTo(
                Enumerable.Repeat(MpeChannelRole.None, 12)
                    .Concat(Enumerable.Repeat(MpeChannelRole.UpperMember, 3))
                    .Append(MpeChannelRole.UpperMaster)));
            RecordingNoteListener listener = new();
            decoder.Process(At(0, MidiMessage.NoteOn(13, 60, 100)), listener);
            decoder.Process(At(0, MidiMessage.PitchBendMessage(15, 16383)), listener);
            Assert.That(decoder.Notes[0].Bend, Is.EqualTo(2f).Within(Tolerance));
        }

        [Test]
        public void AllNotesOffOnTheMasterEndsTheZone()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Mpe);
            RecordingNoteListener listener = new();
            decoder.Process(At(0, MidiMessage.NoteOn(1, 60, 100)), listener);
            decoder.Process(At(0, MidiMessage.NoteOn(2, 61, 100)), listener);
            decoder.Process(At(0, MidiMessage.NoteOn(0, 62, 100)), listener);
            decoder.Process(At(1, MidiMessage.ControlChange(0, 123, 0)), listener);
            Assert.That(decoder.Count, Is.Zero);
            Assert.That(listener.Ends.Select(e => e.reason), Is.All.EqualTo(MidiNoteEndReason.AllNotesOff));
        }

        [Test]
        public void APlainDecoderIgnoresTheConfigurationMessage()
        {
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Plain);
            RecordingNoteListener listener = new();
            foreach (MidiPatternStep step in new MidiPattern().MpeConfiguration(0f, 0, 15).ToList())
                foreach (MidiMessage message in ParseBytes(step.bytes))
                    decoder.Process(At(0, message), listener);
            Assert.That(decoder.RoleOf(1), Is.EqualTo(MpeChannelRole.None));
            Assert.That(decoder.BendRangeOf(1), Is.EqualTo(2f));
        }

        private static List<MidiMessage> ParseBytes(byte[] bytes)
        {
            ListSink sink = new();
            new MidiByteParser().Parse(bytes, sink);
            return sink.Messages;
        }
    }
}
