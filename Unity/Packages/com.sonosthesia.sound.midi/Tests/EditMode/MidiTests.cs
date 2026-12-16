// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Midi.Tests
{
    public class MidiParserTests
    {
        static List<string> Parse(params int[] bytes)
        {
            var parser = new MidiParser();
            var result = new List<string>();
            foreach (int b in bytes)
                if (parser.Feed((byte)b, out MidiMessage m)) result.Add(m.ToString());
            return result;
        }

        static IEnumerable<TestCaseData> Cases()
        {
            yield return new TestCaseData(new[] { 0x90, 60, 100 }, new[] { "NoteOn ch0 60 100" }).SetName("NoteOn");
            yield return new TestCaseData(new[] { 0x80, 60, 64 }, new[] { "NoteOff ch0 60 64" }).SetName("NoteOff");
            yield return new TestCaseData(new[] { 0x93, 60, 0 }, new[] { "NoteOff ch3 60 0" }).SetName("NoteOnVelocityZeroIsNoteOff");
            yield return new TestCaseData(new[] { 0x90, 60, 100, 64, 90, 60, 0 },
                new[] { "NoteOn ch0 60 100", "NoteOn ch0 64 90", "NoteOff ch0 60 0" }).SetName("RunningStatus");
            yield return new TestCaseData(new[] { 0x91, 60, 100, 0x92, 48, 80, 0x81, 60, 0, 0x82, 48, 0 },
                new[] { "NoteOn ch1 60 100", "NoteOn ch2 48 80", "NoteOff ch1 60 0", "NoteOff ch2 48 0" }).SetName("InterleavedChannels");
            yield return new TestCaseData(new[] { 0x90, 60, 0xF8, 100, 62, 0xFE, 90 },
                new[] { "NoteOn ch0 60 100", "NoteOn ch0 62 90" }).SetName("RealTimeBytesKeepRunningStatus");
            yield return new TestCaseData(new[] { 0xE0, 0x00, 0x40, 0xE0, 0x00, 0x00, 0xE5, 0x7F, 0x7F },
                new[] { "PitchBend ch0 0", "PitchBend ch0 -8192", "PitchBend ch5 8191" }).SetName("PitchBend");
            yield return new TestCaseData(new[] { 0xB0, 1, 64, 74, 127, 0xBF, 123, 0 },
                new[] { "ControlChange ch0 1 64", "ControlChange ch0 74 127", "ControlChange ch15 123 0" }).SetName("ControlChangeWithRunningStatus");
            yield return new TestCaseData(new[] { 0xC0, 5, 0xD0, 30, 0x90, 60, 100 }, new[] { "NoteOn ch0 60 100" }).SetName("ProgramChangeAndPressureSkipped");
            yield return new TestCaseData(new[] { 0x90, 60, 100, 0xF0, 0x7E, 0x01, 0x02, 0xF7, 62, 90, 0x90, 64, 80 },
                new[] { "NoteOn ch0 60 100", "NoteOn ch0 64 80" }).SetName("SysExCancelsRunningStatus");
            yield return new TestCaseData(new[] { 60, 100, 0x90, 60, 100 }, new[] { "NoteOn ch0 60 100" }).SetName("DataWithoutStatusIgnored");
            yield return new TestCaseData(new[] { 0x90, 60, 0x80, 60, 0 }, new[] { "NoteOff ch0 60 0" }).SetName("IncompleteMessageDropped");
        }

        [TestCaseSource(nameof(Cases))]
        public void ParsesByteSequences(int[] bytes, string[] expected)
        {
            Assert.That(Parse(bytes), Is.EqualTo(expected));
        }
    }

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
            public void SetParameter(SubtractiveParam parameter, float value) => calls.Add(FormattableString.Invariant($"{parameter} {value:F3}"));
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

        [Test]
        public void RepeatedNoteOnReleasesThePreviousVoice()
        {
            Assert.That(Map(MidiMessage.NoteOn(0, 60, 100), MidiMessage.NoteOn(0, 60, 100), MidiMessage.NoteOff(0, 60)),
                Is.EqualTo(new[] { "on 60 0.787 -> 1", "off 1", "on 60 0.787 -> 2", "off 2" }));
        }

        [Test]
        public void PitchBendUsesTheRange()
        {
            Assert.That(Map(MidiMessage.PitchBend(0, 8191), MidiMessage.PitchBend(0, -8192), MidiMessage.PitchBend(0, 0)),
                Is.EqualTo(new[] { "PitchBendSemitones 2.000", "PitchBendSemitones -2.000", "PitchBendSemitones 0.000" }));
        }

        [Test]
        public void ControllersMapToParameters()
        {
            Assert.That(Map(
                MidiMessage.ControlChange(0, 1, 127), MidiMessage.ControlChange(0, 74, 0), MidiMessage.ControlChange(0, 74, 127),
                MidiMessage.ControlChange(0, 7, 127), MidiMessage.ControlChange(0, 7, 0), MidiMessage.ControlChange(0, 10, 50)),
                Is.EqualTo(new[]
                {
                    "ModWheel 1.000", "CutoffHz 20.000", "CutoffHz 20000.000",
                    "MasterGainDb -12.000", "MasterGainDb -96.000",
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
            public void SetParameter(SubtractiveParam parameter, float value) => parameters++;
        }

        // Notes on two channels with running status, pitch bend, CC 1, 7, 74, 123, a real-time byte and a short SysEx.
        static readonly byte[] Stream =
        {
            0x90, 60, 100, 64, 90, 0x91, 67, 80, 0x80, 60, 0, 0x90, 64, 0, 0x81, 67, 0,
            0xE0, 0x00, 0x50, 0xB0, 1, 64, 7, 100, 74, 30, 0xF8, 0xF0, 0x7E, 0x7F, 0xF7,
            0x90, 72, 100, 0xB0, 123, 0,
        };

        /// <summary>The parser and the mapper run on the MIDI thread for every message: no allocation.</summary>
        [Test, Category("M8")]
        public void ParserAndMapperAllocateNothingPerMessage()
        {
            var parser = new MidiParser();
            var mapper = new MidiSynthMapper();
            var target = new CountingTarget();
            void Feed()
            {
                for (int round = 0; round < 100; round++)
                    for (int i = 0; i < Stream.Length; i++)
                        if (parser.Feed(Stream[i], out MidiMessage m)) mapper.Apply(m, target);
            }
            Feed(); // warm up: first calls may JIT
            Assert.That(Feed, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
            Assert.That(target.notes, Is.EqualTo(800), "four notes per stream, fed twice");
            Assert.That(target.allOff, Is.EqualTo(200));
        }

        /// <summary>
        /// The cost of reading RtMidi's port list, which the component does every two seconds on the
        /// main thread (the plan keeps it there if it costs under 1 ms). Measured, not a budget.
        /// </summary>
        [Test, Category("M8")]
        public void RtMidiPortListCost()
        {
            RtMidiPortSource source;
            try { source = new RtMidiPortSource(); }
            catch (Exception e) { Assert.Ignore("RtMidi unavailable: " + e.Message); return; }
            var names = new List<string>();
            var times = new List<double>();
            using (source)
            {
                for (int i = 0; i < 51; i++)
                {
                    long start = System.Diagnostics.Stopwatch.GetTimestamp();
                    source.ListPorts(names);
                    times.Add((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                }
            }
            times.RemoveAt(0);
            times.Sort();
            UnityEngine.Debug.Log(FormattableString.Invariant(
                $"M8 RtMidi port list: {names.Count} port(s); median {times[times.Count / 2]:F3} ms, largest {times[times.Count - 1]:F3} ms over {times.Count} reads"));
            Assert.That(times[times.Count / 2], Is.LessThan(50.0));
        }
    }
}
