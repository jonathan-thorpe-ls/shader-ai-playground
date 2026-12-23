using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Testing;

namespace Sonosthesia.Midi.Tests
{
    /// <summary>
    /// The measurements of plan M8, explicit (category <c>MidiPerformance</c>): the cost of a
    /// message through the parser and the decoder, and of a change through the encoder, at the
    /// rates a dense MPE instrument gives: fifteen notes, each moving its bend, pressure and
    /// slide 250 times a second, about 11,000 messages a second. Reports in
    /// <c>Temp/MidiPerformance</c>; the budgets are loose, to catch a regression of ten times.
    /// </summary>
    [Explicit, Category(MidiProbe.Category)]
    public sealed class MidiPerformanceTests
    {
        private const int Notes = 15;

        /// <summary>One second of the dense instrument as messages: notes on members 2 to 16, then 250 rounds of three expressions each.</summary>
        private static TimedMidiMessage[] DenseSecond()
        {
            List<TimedMidiMessage> messages = new();
            for (int n = 0; n < Notes; n++)
                messages.Add(new TimedMidiMessage(0, MidiMessage.NoteOn(1 + n, 48 + n * 2, 100)));
            for (int round = 0; round < 250; round++)
            {
                long time = round * 4000L;
                for (int n = 0; n < Notes; n++)
                {
                    float phase = (round + n * 7) / 250f;
                    messages.Add(new TimedMidiMessage(time, MidiMessage.PitchBendMessage(1 + n, 8192 + (int)(Math.Sin(phase * 6.28) * 2000))));
                    messages.Add(new TimedMidiMessage(time, MidiMessage.ChannelPressureMessage(1 + n, (int)(64 + Math.Sin(phase * 3.14) * 60))));
                    messages.Add(new TimedMidiMessage(time, MidiMessage.ControlChange(1 + n, 74, (int)(64 + Math.Cos(phase * 6.28) * 60))));
                }
            }
            return messages.ToArray();
        }

        private sealed class NullSink : IMidiMessageSink
        {
            public int Count;
            public void Write(in MidiMessage message) => Count++;
        }

        [Test]
        public void ParsingCostPerMessage()
        {
            TimedMidiMessage[] second = DenseSecond();
            List<byte> stream = new();
            Span<byte> buffer = stackalloc byte[MidiBytes.MaximumLength];
            foreach (TimedMidiMessage message in second)
            {
                int length = MidiBytes.Write(message.Message, buffer);
                for (int i = 0; i < length; i++) stream.Add(buffer[i]);
            }
            byte[] bytes = stream.ToArray();
            MidiByteParser parser = new();
            NullSink sink = new();
            double perSecond = MidiProbe.MedianMicroseconds(() => parser.Parse(bytes, sink), 20);
            double perMessage = perSecond / second.Length;
            long allocated = AllocationProbe.SteadyAllocation(() => parser.Parse(bytes, sink));
            MidiProbe.Report($"parse: {perMessage:0.000} µs per message, {perSecond:0} µs for one second of {second.Length} messages ({bytes.Length} bytes); {allocated} bytes allocated");
            Assert.That(allocated, Is.Zero);
            Assert.That(perMessage, Is.LessThan(1.0), "a budget of 1 µs a message");
        }

        [Test]
        public void DecodingCostPerMessageAtMpeRates()
        {
            TimedMidiMessage[] second = DenseSecond();
            MidiNoteDecoder decoder = new(MidiNoteDecoderSettings.Mpe);
            CountingNoteListener listener = new();
            void Decode()
            {
                decoder.Interrupt(0, listener);
                foreach (TimedMidiMessage message in second) decoder.Process(message, listener);
            }
            double perSecond = MidiProbe.MedianMicroseconds(Decode, 20);
            double perMessage = perSecond / second.Length;
            long allocated = AllocationProbe.SteadyAllocation(Decode);
            MidiProbe.Report($"decode MPE: {perMessage:0.000} µs per message, {perSecond:0} µs for one second of {second.Length} messages " +
                             $"({perSecond / 1e6 * 100:0.00} % of one core); {allocated} bytes allocated");
            Assert.That(allocated, Is.Zero);
            Assert.That(perMessage, Is.LessThan(2.0), "a budget of 2 µs a message");
        }

        [Test]
        public void EncodingCostPerChangeAtMpeRates()
        {
            MidiNoteEncoder encoder = new(MidiNoteEncoderSettings.Mpe);
            RecordingMidiOutput output = new("Recording", new ManualMidiClock(), 1 << 16);
            int[] handles = new int[Notes];
            for (int n = 0; n < Notes; n++)
                handles[n] = encoder.Begin(new MidiNoteValues(48 + n * 2, 0.8f), 0, output);
            int round = 0;
            void Changes()
            {
                output.Clear();
                for (int r = 0; r < 250; r++, round++)
                    for (int n = 0; n < Notes; n++)
                    {
                        float phase = (round + n * 7) / 250f;
                        encoder.Change(handles[n], new MidiNoteValues(48 + n * 2 + (float)Math.Sin(phase * 6.28) * 0.5f, 0.8f, 0f,
                            0.5f + 0.4f * (float)Math.Sin(phase * 3.14), 0.5f + 0.4f * (float)Math.Cos(phase * 6.28)), round * 4000L, output);
                    }
            }
            const int changes = 250 * Notes;
            double perSecond = MidiProbe.MedianMicroseconds(Changes, 10);
            double perChange = perSecond / changes;
            long allocated = AllocationProbe.SteadyAllocation(Changes);
            MidiProbe.Report($"encode MPE: {perChange:0.000} µs per change of three expressions, {perSecond:0} µs for one second of {changes} changes " +
                             $"({output.Count} messages sent in the last); {allocated} bytes allocated");
            Assert.That(allocated, Is.Zero);
            Assert.That(perChange, Is.LessThan(3.0), "a budget of 3 µs a change");
        }
    }
}
