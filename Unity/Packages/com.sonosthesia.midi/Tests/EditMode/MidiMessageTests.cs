using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Sonosthesia.Testing;

namespace Sonosthesia.Midi.Tests
{
    public sealed class MidiMessageTests
    {
        [Test]
        public void AMessageIsTwoWordsAndEightBytes()
        {
            Assert.That(Marshal.SizeOf<MidiMessage>(), Is.EqualTo(8));
            Assert.That(Marshal.SizeOf<TimedMidiMessage>(), Is.EqualTo(16));
        }

        [Test]
        public void ANoteOnIsUmpTypeTwoWithItsFieldsInPlace()
        {
            MidiMessage message = MidiMessage.NoteOn(channel: 2, key: 60, velocity: 100, group: 1);
            // 2 (type) 1 (group) 9 2 (status, channel) 3C (key) 64 (velocity)
            Assert.That(message.Word0, Is.EqualTo(0x21923C64u));
            Assert.That(message.MessageType, Is.EqualTo(2));
            Assert.That(message.Group, Is.EqualTo(1));
            Assert.That(message.Channel, Is.EqualTo(2));
            Assert.That(message.Key, Is.EqualTo(60));
            Assert.That(message.Velocity, Is.EqualTo(100));
            Assert.That(message.Kind, Is.EqualTo(MidiMessageKind.NoteOn));
            Assert.That(message.IsNoteStart, Is.True);
            Assert.That(message.WordCount, Is.EqualTo(1));
        }

        [Test]
        public void ANoteOnOfVelocityZeroEndsANote()
        {
            MidiMessage message = MidiMessage.NoteOn(0, 60, 0);
            Assert.That(message.IsNoteStart, Is.False);
            Assert.That(message.IsNoteEnd, Is.True);
            Assert.That(MidiMessage.NoteOff(0, 60).IsNoteEnd, Is.True);
        }

        [Test]
        public void EachFactoryGivesItsKind()
        {
            Assert.That(MidiMessage.NoteOff(0, 1).Kind, Is.EqualTo(MidiMessageKind.NoteOff));
            Assert.That(MidiMessage.PolyPressure(0, 1, 2).Kind, Is.EqualTo(MidiMessageKind.PolyPressure));
            Assert.That(MidiMessage.ControlChange(0, 1, 2).Kind, Is.EqualTo(MidiMessageKind.ControlChange));
            Assert.That(MidiMessage.ProgramChange(0, 1).Kind, Is.EqualTo(MidiMessageKind.ProgramChange));
            Assert.That(MidiMessage.ChannelPressureMessage(0, 1).Kind, Is.EqualTo(MidiMessageKind.ChannelPressure));
            Assert.That(MidiMessage.PitchBendMessage(0, 1).Kind, Is.EqualTo(MidiMessageKind.PitchBend));
            Assert.That(MidiMessage.TimingClock().Kind, Is.EqualTo(MidiMessageKind.SystemRealTime));
            Assert.That(MidiMessage.SongPositionMessage(3).Kind, Is.EqualTo(MidiMessageKind.SystemCommon));
            Assert.That(MidiMessage.SysEx(MidiSysExPart.Complete, new byte[] { 1 }).Kind, Is.EqualTo(MidiMessageKind.SysEx));
            Assert.That(new MidiMessage(0x40903C00u, 0xFFFF0000u).Kind, Is.EqualTo(MidiMessageKind.Midi2ChannelVoice));
            Assert.That(new MidiMessage(0x00000000u).Kind, Is.EqualTo(MidiMessageKind.Utility));
            Assert.That(new MidiMessage(0x50000000u).Kind, Is.EqualTo(MidiMessageKind.Other));
        }

        [Test]
        public void PitchBendKeepsFourteenBits()
        {
            foreach (int value in new[] { 0, 1, 127, 128, 8191, 8192, 8193, 16383 })
                Assert.That(MidiMessage.PitchBendMessage(5, value).PitchBend, Is.EqualTo(value));
            Assert.That(MidiMessage.PitchBendMessage(0, 99999).PitchBend, Is.EqualTo(16383));
            Assert.That(MidiMessage.SongPositionMessage(1000).SongPosition, Is.EqualTo(1000));
        }

        [Test]
        public void DataBytesAreMaskedToSevenBits()
        {
            MidiMessage message = MidiMessage.ControlChange(17, 200, 255);
            Assert.That(message.Channel, Is.EqualTo(1));
            Assert.That(message.Controller, Is.EqualTo(200 & 0x7F));
            Assert.That(message.Value, Is.EqualTo(0x7F));
        }

        [Test]
        public void ASysExPacketHoldsSixBytesInTwoWords()
        {
            MidiMessage packet = MidiMessage.SysEx(MidiSysExPart.Start, new byte[] { 1, 2, 3, 4, 5, 6, 7 });
            Assert.That(packet.WordCount, Is.EqualTo(2));
            Assert.That(packet.SysExPart, Is.EqualTo(MidiSysExPart.Start));
            Assert.That(packet.SysExByteCount, Is.EqualTo(6));
            Assert.That(Enumerable.Range(0, 6).Select(packet.SysExByte), Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6 }));
        }

        [Test]
        public void WordCountsFollowTheUmpTable()
        {
            int[] expected = { 1, 1, 1, 2, 2, 4, 1, 1, 2, 2, 2, 3, 3, 4, 4, 4 };
            for (int type = 0; type < 16; type++)
                Assert.That(MidiMessage.WordCountOf(type), Is.EqualTo(expected[type]), $"type {type}");
        }

        [Test]
        public void TextNamesChannelsFromOne()
        {
            Assert.That(MidiMessage.NoteOn(0, 60, 100).ToString(), Is.EqualTo("NoteOn ch1 60 100"));
            Assert.That(MidiMessage.PitchBendMessage(15, 8192).ToString(), Is.EqualTo("PitchBend ch16 8192"));
        }

        [Test]
        public void BendConversionsReachBothEndsAndTheCentre()
        {
            Assert.That(MidiValues.BendToUnit(0), Is.EqualTo(-1f));
            Assert.That(MidiValues.BendToUnit(8192), Is.EqualTo(0f));
            Assert.That(MidiValues.BendToUnit(16383), Is.EqualTo(1f));
            for (int value = 0; value <= 16383; value += 7)
                Assert.That(MidiValues.UnitToBend(MidiValues.BendToUnit(value)), Is.EqualTo(value));
            Assert.That(MidiValues.UnitToBend(float.NaN), Is.EqualTo(8192));
            Assert.That(MidiValues.UnitToBend(5f), Is.EqualTo(16383));
        }
    }

    public sealed class MidiBytesTests
    {
        private static List<MidiMessage> Parse(params byte[] bytes)
        {
            ListSink sink = new();
            new MidiByteParser().Parse(bytes, sink);
            return sink.Messages;
        }

        [Test]
        public void RunningStatusIsUnderstood()
        {
            List<MidiMessage> messages = Parse(0x90, 60, 100, 64, 90, 67, 0);
            Assert.That(messages, Is.EqualTo(new[]
            {
                MidiMessage.NoteOn(0, 60, 100),
                MidiMessage.NoteOn(0, 64, 90),
                MidiMessage.NoteOn(0, 67, 0),
            }));
        }

        [Test]
        public void OneDataByteMessagesRunToo()
        {
            List<MidiMessage> messages = Parse(0xD3, 10, 20, 30, 0xC1, 5);
            Assert.That(messages, Is.EqualTo(new[]
            {
                MidiMessage.ChannelPressureMessage(3, 10),
                MidiMessage.ChannelPressureMessage(3, 20),
                MidiMessage.ChannelPressureMessage(3, 30),
                MidiMessage.ProgramChange(1, 5),
            }));
        }

        [Test]
        public void RealTimeBytesFallAnywhereWithoutBreakingAMessage()
        {
            List<MidiMessage> messages = Parse(0x90, 0xF8, 60, 0xFA, 100, 0xF8, 61, 101);
            Assert.That(messages, Is.EqualTo(new[]
            {
                MidiMessage.TimingClock(),
                MidiMessage.Start(),
                MidiMessage.NoteOn(0, 60, 100),
                MidiMessage.TimingClock(),
                MidiMessage.NoteOn(0, 61, 101),
            }));
        }

        [Test]
        public void SystemCommonClearsRunningStatus()
        {
            MidiByteParser parser = new();
            ListSink sink = new();
            parser.Parse(new byte[] { 0x90, 60, 100, 0xF2, 0x10, 0x01, 61, 100 }, sink);
            Assert.That(sink.Messages, Is.EqualTo(new[] { MidiMessage.NoteOn(0, 60, 100), MidiMessage.SongPositionMessage(0x10 | (1 << 7)) }));
            Assert.That(parser.Dropped, Is.EqualTo(2), "The data after a system common message has no status.");
        }

        [Test]
        public void DataWithNoStatusIsDroppedAndCounted()
        {
            MidiByteParser parser = new();
            parser.Parse(new byte[] { 60, 100, 0x80, 60, 0 }, new ListSink());
            Assert.That(parser.Dropped, Is.EqualTo(2));
            Assert.That(parser.Parsed, Is.EqualTo(1));
        }

        [TestCase(0)]
        [TestCase(3)]
        [TestCase(6)]
        [TestCase(7)]
        [TestCase(12)]
        [TestCase(13)]
        [TestCase(40)]
        public void SysExIsCutIntoPacketsOfSixAndRebuilt(int length)
        {
            byte[] data = Enumerable.Range(0, length).Select(i => (byte)(i + 1)).ToArray();
            List<byte> bytes = new() { 0xF0 };
            for (int i = 0; i < data.Length; i++)
            {
                bytes.Add(data[i]);
                if (i == 2) bytes.Add(0xF8); // a clock in the middle
            }
            bytes.Add(0xF7);
            List<MidiMessage> messages = Parse(bytes.ToArray());

            List<MidiMessage> packets = messages.Where(m => m.Kind == MidiMessageKind.SysEx).ToList();
            Assert.That(messages.Count(m => m.Kind == MidiMessageKind.SystemRealTime), Is.EqualTo(length > 2 ? 1 : 0));
            int expectedPackets = Math.Max(1, (length + 5) / 6);
            Assert.That(packets.Count, Is.EqualTo(expectedPackets));
            if (expectedPackets == 1)
                Assert.That(packets[0].SysExPart, Is.EqualTo(MidiSysExPart.Complete));
            else
            {
                Assert.That(packets[0].SysExPart, Is.EqualTo(MidiSysExPart.Start));
                Assert.That(packets[^1].SysExPart, Is.EqualTo(MidiSysExPart.End));
                for (int i = 1; i < packets.Count - 1; i++)
                    Assert.That(packets[i].SysExPart, Is.EqualTo(MidiSysExPart.Continue));
            }
            List<byte> rebuilt = new();
            foreach (MidiMessage packet in packets)
            {
                byte[] buffer = new byte[MidiBytes.MaximumLength];
                int written = MidiBytes.Write(packet, buffer);
                rebuilt.AddRange(buffer.Take(written));
            }
            Assert.That(rebuilt, Is.EqualTo(new byte[] { 0xF0 }.Concat(data).Concat(new byte[] { 0xF7 })));
        }

        [Test]
        public void AStatusInsideSysExEndsItAndStarts()
        {
            List<MidiMessage> messages = Parse(0xF0, 1, 2, 0x90, 60, 100);
            Assert.That(messages[0].Kind, Is.EqualTo(MidiMessageKind.SysEx));
            Assert.That(messages[0].SysExPart, Is.EqualTo(MidiSysExPart.Complete));
            Assert.That(messages[1], Is.EqualTo(MidiMessage.NoteOn(0, 60, 100)));
        }

        [Test]
        public void WritingNeverUsesRunningStatus()
        {
            MidiMessage[] messages =
            {
                MidiMessage.NoteOn(4, 60, 100), MidiMessage.NoteOn(4, 61, 100), MidiMessage.NoteOff(4, 60, 3),
                MidiMessage.PolyPressure(1, 2, 3), MidiMessage.ControlChange(9, 74, 64), MidiMessage.ProgramChange(2, 7),
                MidiMessage.ChannelPressureMessage(3, 99), MidiMessage.PitchBendMessage(15, 12345),
                MidiMessage.TimingClock(), MidiMessage.Stop(), MidiMessage.SongPositionMessage(777), MidiMessage.System(0xF6),
            };
            List<byte> bytes = new();
            byte[] buffer = new byte[MidiBytes.MaximumLength];
            foreach (MidiMessage message in messages)
            {
                int written = MidiBytes.Write(message, buffer);
                Assert.That(written, Is.GreaterThan(0), message.ToString());
                Assert.That(buffer[0], Is.GreaterThanOrEqualTo(0x80), "Every message begins with its status.");
                bytes.AddRange(buffer.Take(written));
            }
            Assert.That(Parse(bytes.ToArray()), Is.EqualTo(messages));
        }

        [Test]
        public void MessagesWithNoMidi1FormWriteNothing()
        {
            byte[] buffer = new byte[MidiBytes.MaximumLength];
            Assert.That(MidiBytes.Write(new MidiMessage(0x40903C00u, 0xFFFF0000u), buffer), Is.Zero);
            Assert.That(MidiBytes.Write(new MidiMessage(0x00000000u), buffer), Is.Zero);
            Assert.That(MidiBytes.Write(MidiMessage.NoteOn(0, 1, 2), new byte[2]), Is.Zero, "A buffer too small takes nothing.");
        }

        [Test]
        public void ParsingAllocatesNothing()
        {
            MidiByteParser parser = new();
            CountingSink sink = new();
            byte[] bytes = { 0x90, 60, 100, 64, 90, 0xF8, 0xE0, 0, 64, 0xF0, 1, 2, 3, 4, 5, 6, 7, 8, 0xF7, 0xB0, 74, 10 };
            Action parse = () =>
            {
                for (int i = 0; i < 100; i++) parser.Parse(bytes, sink);
            };
            parse();
            Assert.That(AllocationProbe.SteadyAllocation(parse), Is.Zero);
            Assert.That(sink.Count, Is.GreaterThan(0));
        }

        private sealed class CountingSink : IMidiMessageSink
        {
            public int Count;
            public void Write(in MidiMessage message) => Count++;
        }
    }

    public sealed class ScriptedInputAndRecordingOutputTests
    {
        [Test]
        public void AScriptedInputGivesEachMessageOnceItsTimeIsReached()
        {
            ScriptedMidiInput input = new();
            input.Add(2000, MidiMessage.NoteOff(0, 60));
            input.Add(1000, MidiMessage.NoteOn(0, 60, 100));
            input.Add(1000, MidiMessage.NoteOn(0, 64, 100));
            Span<TimedMidiMessage> buffer = new TimedMidiMessage[8];

            Assert.That(input.Read(buffer), Is.Zero);
            input.ManualClock.Now = 1000;
            Assert.That(input.Read(buffer), Is.EqualTo(2));
            Assert.That(buffer[0].Message.Key, Is.EqualTo(60), "Equal times keep the order they were added in.");
            Assert.That(buffer[1].Message.Key, Is.EqualTo(64));
            Assert.That(input.Read(buffer), Is.Zero, "What was read is not read again.");
            input.ManualClock.Advance(0.001);
            Assert.That(input.Read(buffer), Is.EqualTo(1));
            Assert.That(buffer[0].Time, Is.EqualTo(2000));
        }

        [Test]
        public void AScriptedInputFillsASmallBufferInTurns()
        {
            ScriptedMidiInput input = new();
            for (int i = 0; i < 10; i++) input.Add(0, MidiMessage.NoteOn(0, i, 1));
            Span<TimedMidiMessage> buffer = new TimedMidiMessage[4];
            Assert.That(input.Read(buffer), Is.EqualTo(4));
            Assert.That(input.Read(buffer), Is.EqualTo(4));
            Assert.That(input.Read(buffer), Is.EqualTo(2));
        }

        [Test]
        public void ARecordingOutputSilencesWhatItHasSounding()
        {
            RecordingMidiOutput output = new();
            output.Send(new TimedMidiMessage(0, MidiMessage.NoteOn(0, 60, 100)));
            output.Send(new TimedMidiMessage(0, MidiMessage.NoteOn(3, 61, 100)));
            output.Send(new TimedMidiMessage(0, MidiMessage.NoteOn(3, 62, 100)));
            output.Send(new TimedMidiMessage(0, MidiMessage.NoteOff(3, 62)));
            Assert.That(output.Sounding, Is.EqualTo(2));
            output.Silence();
            Assert.That(output.Sounding, Is.Zero);
            List<MidiMessage> offs = output.OfKind(MidiMessageKind.NoteOff);
            Assert.That(offs.Select(m => (m.Channel, m.Key)), Is.EquivalentTo(new[] { (3, 62), (0, 60), (3, 61) }));
            Assert.That(output.SilenceCount, Is.EqualTo(1));
        }

        [Test]
        public void SoundingNotesFollowAllNotesOff()
        {
            MidiSoundingNotes notes = new();
            notes.Track(MidiMessage.NoteOn(2, 1, 1));
            notes.Track(MidiMessage.NoteOn(2, 127, 1));
            notes.Track(MidiMessage.NoteOn(3, 5, 1));
            notes.Track(MidiMessage.ControlChange(2, 123, 0));
            Assert.That(notes.Count, Is.EqualTo(1));
            Assert.That(notes.IsSounding(3, 5), Is.True);
            Assert.That(notes.IsSounding(2, 127), Is.False);
        }
    }
}
