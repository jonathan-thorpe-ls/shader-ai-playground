using System;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Midi.Tests;

namespace Sonosthesia.Midi.Channels.Tests
{
    /// <summary>
    /// The bridge's measurement of plan M8, explicit (category <c>MidiPerformance</c>): the cost
    /// of a frame at 60 frames a second when a dense MPE instrument plays through the note source,
    /// the hub and the note output into a recording output: fifteen notes held, each moving its
    /// bend, pressure and slide 250 times a second, about 190 messages a frame.
    /// </summary>
    [Explicit, Category(MidiProbe.Category)]
    public sealed class MidiBridgePerformanceTests
    {
        [Test]
        public void ThroughCostPerFrameAtMpeRates()
        {
            const int notes = 15, seconds = 2, rate = 250;
            using BridgeRig rig = new(MidiNoteDecoderSettings.Mpe, MidiNoteEncoderSettings.Mpe);
            for (int n = 0; n < notes; n++)
                rig.Input.Add(0, MidiMessage.NoteOn(1 + n, 48 + n * 2, 100));
            int messages = notes;
            for (int round = 0; round < seconds * rate; round++)
            {
                long time = round * (MidiTime.PerSecond / rate);
                for (int n = 0; n < notes; n++)
                {
                    float phase = (round + n * 7) / (float)rate;
                    rig.Input.Add(time, MidiMessage.PitchBendMessage(1 + n, 8192 + (int)(Math.Sin(phase * 6.28) * 2000)));
                    rig.Input.Add(time, MidiMessage.ChannelPressureMessage(1 + n, (int)(64 + Math.Sin(phase * 3.14) * 60)));
                    rig.Input.Add(time, MidiMessage.ControlChange(1 + n, 74, (int)(64 + Math.Cos(phase * 6.28) * 60)));
                    messages += 3;
                }
            }

            // Warm-up: the first second (the tables have grown, the notes are live).
            rig.RunTo(1.0);
            Assert.That(rig.Channel().LiveCount, Is.EqualTo(notes));
            long gathered = rig.InputHost.Gathered;
            int sentBefore = rig.Recording.Count;
            Stopwatch watch = Stopwatch.StartNew();
            int frames = 0;
            double time0 = rig.Time;
            while (rig.Time < time0 + 1.0 - 1e-9)
            {
                rig.Frame(rig.Time + 1.0 / 60.0);
                frames++;
            }
            double total = watch.Elapsed.TotalMilliseconds * 1000.0;
            long read = rig.InputHost.Gathered - gathered;
            int sent = rig.Recording.Count - sentBefore;
            MidiProbe.Report($"bridge MPE through: {total / frames:0.0} µs per frame ({frames} frames, {read / (double)frames:0} messages in " +
                             $"and {sent / (double)frames:0} out a frame, {notes} notes), {total / read:0.00} µs per message in");
            Assert.That(read, Is.GreaterThan(10_000));
            Assert.That(total / frames, Is.LessThan(2000.0), "a budget of 2 ms a frame");
        }
    }
}
