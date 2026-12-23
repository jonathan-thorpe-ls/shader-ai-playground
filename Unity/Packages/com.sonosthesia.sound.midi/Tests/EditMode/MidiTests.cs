// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Midi;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Midi.Tests
{
    public class MidiSynthMapperTests
    {
        sealed class FakeTarget : ISynthTarget
        {
            public readonly List<string> calls = new List<string>();
            int _next;

            public int NoteOn(float pitch, float velocity)
            {
                int id = ++_next;
                calls.Add(FormattableString.Invariant($"on {pitch} {velocity:F3} -> {id}"));
                return id;
            }

            public void NoteOff(int voiceId) => calls.Add($"off {voiceId}");
            public void AllNotesOff() => calls.Add("all off");
            public void SetPerformance(PerformanceControl control, float value) => calls.Add(FormattableString.Invariant($"{control} {value:F3}"));
        }

        static List<string> Map(params MidiMessage[] messages)
        {
            var target = new FakeTarget();
            var mapper = new MidiSynthMapper();
            foreach (var m in messages) mapper.Apply(m, target);
            return target.calls;
        }

        [Test]
        public void NotesKeepTheirIdentifierPerChannelAndKey()
        {
            Assert.That(Map(
                MidiMessage.NoteOn(0, 60, 127), MidiMessage.NoteOn(1, 60, 64), MidiMessage.NoteOff(0, 60),
                MidiMessage.NoteOff(1, 60), MidiMessage.NoteOff(1, 60)), Is.EqualTo(new[]
            {
                "on 60 1.000 -> 1", "on 60 0.504 -> 2", "off 1", "off 2",
            }));
        }

        /// <summary>Each port of an input that has several is a group: the same key on two of them is two notes.</summary>
        [Test]
        public void NotesKeepTheirIdentifierPerGroup()
        {
            Assert.That(Map(
                MidiMessage.NoteOn(0, 60, 127), MidiMessage.NoteOn(0, 60, 127, group: 1), MidiMessage.NoteOff(0, 60, group: 1),
                MidiMessage.NoteOn(0, 60, 0)), Is.EqualTo(new[]
            {
                "on 60 1.000 -> 1", "on 60 1.000 -> 2", "off 2", "off 1",
            }));
        }

        [Test]
        public void RepeatedNoteOnReleasesThePreviousVoice()
        {
            Assert.That(Map(MidiMessage.NoteOn(0, 60, 100), MidiMessage.NoteOn(0, 60, 100), MidiMessage.NoteOff(0, 60)),
                Is.EqualTo(new[] { "on 60 0.787 -> 1", "off 1", "on 60 0.787 -> 2", "off 2" }));
        }

        [Test]
        public void PitchBendReachesBothEndsAndTheCentre()
        {
            Assert.That(Map(MidiMessage.PitchBendMessage(0, 16383), MidiMessage.PitchBendMessage(0, 0), MidiMessage.PitchBendMessage(0, 8192)),
                Is.EqualTo(new[] { "Bend 1.000", "Bend -1.000", "Bend 0.000" }));
        }

        [Test]
        public void ControllersMapToParameters()
        {
            Assert.That(Map(
                MidiMessage.ControlChange(0, 1, 127), MidiMessage.ControlChange(0, 74, 0), MidiMessage.ControlChange(0, 74, 127),
                MidiMessage.ControlChange(0, 7, 127), MidiMessage.ControlChange(0, 7, 0), MidiMessage.ControlChange(0, 10, 50)),
                Is.EqualTo(new[]
                {
                    "ModWheel 1.000", "Brightness 20.000", "Brightness 20000.000",
                    "GainDb -12.000", "GainDb -96.000",
                }));
        }

        [Test]
        public void AllNotesOffForgetsHeldNotes()
        {
            Assert.That(Map(MidiMessage.NoteOn(0, 60, 127), MidiMessage.ControlChange(0, 123, 0), MidiMessage.NoteOff(0, 60)),
                Is.EqualTo(new[] { "on 60 1.000 -> 1", "all off" }));
        }

        [Test]
        public void ReleaseHeldSendsOnlyTheHeldNotes()
        {
            var target = new FakeTarget();
            var mapper = new MidiSynthMapper();
            mapper.Apply(MidiMessage.NoteOn(0, 60, 127), target);
            mapper.Apply(MidiMessage.NoteOn(0, 64, 127), target);
            mapper.Apply(MidiMessage.NoteOff(0, 60), target);
            mapper.ReleaseHeld(target);
            mapper.ReleaseHeld(target);
            Assert.That(target.calls, Is.EqualTo(new[] { "on 60 1.000 -> 1", "on 64 1.000 -> 2", "off 1", "off 2" }));
        }

        [Test]
        public void CutoffMapIsExponential()
        {
            float mid = MidiSynthMapper.CutoffFromController(127 / 2);
            Assert.That(mid, Is.EqualTo(20f * System.Math.Pow(1000, 63 / 127.0)).Within(0.01));
        }
    }

    /// <summary>What phase 3 (plan §5.4, M8) asks of the MIDI thread path that needs no device.</summary>
    public class MidiThreadPathTests
    {
        sealed class CountingTarget : ISynthTarget
        {
            public int notes, offs, parameters, allOff;
            int _next;
            public int NoteOn(float pitch, float velocity) { notes++; return ++_next; }
            public void NoteOff(int voiceId) => offs++;
            public void AllNotesOff() => allOff++;
            public void SetPerformance(PerformanceControl control, float value) => parameters++;
        }

        sealed class MapperSink : IMidiMessageSink
        {
            public readonly MidiSynthMapper mapper = new MidiSynthMapper();
            public ISynthTarget target;
            public void Write(in MidiMessage message) => mapper.Apply(in message, target);
        }

        // Notes on two channels with running status, pitch bend, CC 1, 7, 74, 123, a real-time byte and a short SysEx.
        static readonly byte[] Stream =
        {
            0x90, 60, 100, 64, 90, 0x91, 67, 80, 0x80, 60, 0, 0x90, 64, 0, 0x81, 67, 0,
            0xE0, 0x00, 0x50, 0xB0, 1, 64, 7, 100, 74, 30, 0xF8, 0xF0, 0x7E, 0x7F, 0xF7,
            0x90, 72, 100, 0xB0, 123, 0,
        };

        /// <summary>The parser and the mapper run on the MIDI thread for every message: no allocation.</summary>
        [Test] // M8
        public void ParserAndMapperAllocateNothingPerMessage()
        {
            var parser = new MidiByteParser();
            var target = new CountingTarget();
            var sink = new MapperSink { target = target };
            void Feed()
            {
                for (int round = 0; round < 100; round++)
                    parser.Parse(Stream, sink);
            }
            Feed(); // warm up: first calls may JIT
            Assert.That(Feed, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
            Assert.That(target.notes, Is.EqualTo(800), "four notes per stream, fed twice");
            Assert.That(target.allOff, Is.EqualTo(200));
        }
    }
}
