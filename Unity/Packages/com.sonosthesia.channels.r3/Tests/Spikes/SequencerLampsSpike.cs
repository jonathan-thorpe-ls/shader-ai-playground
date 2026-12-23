using System;
using System.Collections.Generic;
using NUnit.Framework;
using R3;
using Sonosthesia.Channels.Tests;
using Sonosthesia.Testing;

namespace Sonosthesia.Channels.Reactive.Tests
{
    /// <summary>
    /// Plan M1 step 3: the scenario of Phase 1's scene <c>1 Sequencer Lamps</c> (ten overlapping
    /// notes in a loop of 4 s, each with a level written every frame) written twice, once
    /// against a hand-made <c>Observable&lt;Observable&lt;float&gt;&gt;</c> (the 1.x shape, on R3)
    /// and once against a channel, and measured with the profiler counter <i>GC Allocated In
    /// Frame</i>: bytes per stream (frames with a begin or an end) and per update (frames with
    /// values only). Kept as a record, as the bridge's spikes are.
    /// </summary>
    [Explicit, Category("ChannelsSpike")]
    public sealed class SequencerLampsSpike
    {
        private const double Frame = 1.0 / 60.0;
        private const double Loop = 4.0;

        /// <summary>The steps of scene 1 (start, length, level), as <c>ControlChannelsPhase1Builder.LampSteps</c> holds them.</summary>
        private static readonly (double start, double length, float level)[] Steps =
        {
            (0.00, 1.2, 0.9f), (0.25, 0.6, 0.6f), (0.50, 1.0, 0.8f), (1.00, 0.3, 1.0f), (1.25, 1.5, 0.5f),
            (2.00, 0.8, 0.7f), (2.10, 0.8, 0.7f), (2.20, 0.8, 0.7f), (3.00, 0.6, 1.0f), (3.30, 0.4, 0.4f),
        };

        /// <summary>The 1.x shape: an outer subject of inner subjects, one per note, ended by completion.</summary>
        private sealed class RxLamps
        {
            public readonly Subject<Observable<float>> Notes = new();
            private readonly Subject<float>[] _live = new Subject<float>[Steps.Length];

            /// <summary>Plays the frame that ends at <paramref name="time"/>; true if a note began or ended in it.</summary>
            public bool Tick(double previous, double time)
            {
                bool changed = false;
                for (int i = 0; i < Steps.Length; i++)
                {
                    double begin = Steps[i].start, end = Steps[i].start + Steps[i].length;
                    if (InFrame(begin, previous, time))
                    {
                        _live[i] = new Subject<float>();
                        Notes.OnNext(_live[i]);
                        changed = true;
                    }
                    if (_live[i] != null) _live[i].OnNext(Steps[i].level);
                    if (_live[i] != null && InFrame(end, previous, time))
                    {
                        _live[i].OnCompleted();
                        _live[i] = null;
                        changed = true;
                    }
                }
                return changed;
            }
        }

        /// <summary>The same notes on a channel: a writer, and a listener that reads the level of every strand in use after the step.</summary>
        private sealed class ChannelLamps : IChannelListener
        {
            public readonly ControlChannel Channel;
            private readonly ManualChannelClock _clock = new();
            private readonly ChannelWriter _writer;
            private readonly ChannelFieldHandle _level;
            private readonly StreamId[] _live = new StreamId[Steps.Length];
            public float Sum;

            public ChannelLamps()
            {
                ChannelSchema schema = ChannelSchema.Create("spike-lamps-" + Guid.NewGuid().ToString("N"),
                    ChannelFieldDefinition.Changing("level"));
                Channel = new ControlChannel("notes", schema, new ChannelSettings(16, 64), _clock);
                _writer = Channel.CreateWriter(this);
                _level = schema.GetHandle("level");
                Channel.AddListener(this);
            }

            public bool Tick(double previous, double time)
            {
                bool changed = false;
                _clock.Now = time;
                for (int i = 0; i < Steps.Length; i++)
                {
                    double begin = Steps[i].start, end = Steps[i].start + Steps[i].length;
                    if (InFrame(begin, previous, time))
                    {
                        _live[i] = _writer.Begin(begin - time);
                        changed = true;
                    }
                    if (_live[i].IsValid) _writer.Set(_live[i], _level, Steps[i].level);
                    if (_live[i].IsValid && InFrame(end, previous, time))
                    {
                        _writer.End(_live[i], StreamEndReason.Released, end - time);
                        _live[i] = StreamId.None;
                        changed = true;
                    }
                }
                Channel.Step(time);
                return changed;
            }

            public void OnCapacityChanged(ControlChannel channel, int capacity) { }
            public void OnBegin(ControlChannel channel, int strand) { }
            public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
            public void OnFree(ControlChannel channel, int strand) { }

            public void OnStepped(ControlChannel channel)
            {
                foreach (int strand in channel.ActiveStrands)
                    Sum += channel.View(strand).GetFloat(_level);
            }
        }

        private static bool InFrame(double t, double previous, double time)
        {
            double phase = t % Loop;
            double a = previous % Loop, b = time % Loop;
            return a <= b ? phase > a && phase <= b : phase > a || phase <= b;
        }

        private struct Tally
        {
            public long ChangeBytes, UpdateBytes;
            public int ChangeFrames, UpdateFrames, Begins;
        }

        private static Tally Measure(Func<double, double, bool> tick, Func<int> begins, double start, int frames)
        {
            Tally tally = default;
            int before = begins();
            for (int f = 0; f < frames; f++)
            {
                double previous = start + f * Frame, time = start + (f + 1) * Frame;
                bool changed = false;
                long bytes = AllocationProbe.AllocatedBytes(() => changed = tick(previous, time));
                if (changed)
                {
                    tally.ChangeBytes += bytes;
                    tally.ChangeFrames++;
                }
                else
                {
                    tally.UpdateBytes += bytes;
                    tally.UpdateFrames++;
                }
            }
            tally.Begins = begins() - before;
            return tally;
        }

        [Test]
        public void SequencerLamps_RxShapeAgainstAChannel()
        {
            // The Rx consumer: a lamp per inner observable, summing the levels it receives.
            RxLamps rx = new();
            int rxBegins = 0, rxLive = 0;
            float rxSum = 0f;
            using IDisposable subscription = rx.Notes.Subscribe(note =>
            {
                rxBegins++;
                rxLive++;
                note.Subscribe(level => rxSum += level, _ => rxLive--);
            });
            ChannelLamps channel = new();
            int channelBegins = 0;
            CountingBegins counter = new(() => channelBegins++);
            channel.Channel.AddListener(counter);

            const int warmUp = 480, measured = 960; // 2 loops of warm-up, 4 measured
            Measure(rx.Tick, () => rxBegins, 0.0, warmUp);
            Measure(channel.Tick, () => channelBegins, 0.0, warmUp);
            Tally rxTally = Measure(rx.Tick, () => rxBegins, warmUp * Frame, measured);
            Tally channelTally = Measure(channel.Tick, () => channelBegins, warmUp * Frame, measured);

            Assert.That(rxTally.Begins, Is.EqualTo(40), "ten notes per loop, four loops");
            Assert.That(channelTally.Begins, Is.EqualTo(40));

            // A late subscriber of the Rx shape does not see the notes in flight (the 1.x open point, Design §13).
            int lateRx = 0;
            using (rx.Notes.Subscribe(_ => lateRx++)) { }
            Assert.That(lateRx, Is.Zero, "a subject does not replay the streams in flight");

            double rxPerStream = rxTally.Begins > 0 ? (double)rxTally.ChangeBytes / rxTally.Begins : 0;
            double rxPerUpdateFrame = rxTally.UpdateFrames > 0 ? (double)rxTally.UpdateBytes / rxTally.UpdateFrames : 0;
            double channelPerStream = channelTally.Begins > 0 ? (double)channelTally.ChangeBytes / channelTally.Begins : 0;
            double channelPerUpdateFrame = channelTally.UpdateFrames > 0 ? (double)channelTally.UpdateBytes / channelTally.UpdateFrames : 0;
            ChannelsProbe.Report(
                $"R3 shape: {rxPerStream:0} B per stream (frames with a begin or an end, {rxTally.ChangeFrames} frames), " +
                $"{rxPerUpdateFrame:0.0} B per frame of updates only ({rxTally.UpdateFrames} frames); " +
                $"channel: {channelPerStream:0} B per stream, {channelPerUpdateFrame:0.0} B per frame of updates only; " +
                $"{rxTally.Begins} streams each; late subscriber of the R3 shape saw {lateRx} streams in flight");

            Assert.That(channelTally.ChangeBytes + channelTally.UpdateBytes, Is.Zero, "the channel allocates nothing in steady state");
            Assert.That(rxTally.ChangeBytes, Is.GreaterThan(0), "the R3 shape allocates per stream");
        }

        private sealed class CountingBegins : IChannelListener
        {
            private readonly Action _onBegin;
            public CountingBegins(Action onBegin) => _onBegin = onBegin;
            public void OnCapacityChanged(ControlChannel channel, int capacity) { }
            public void OnBegin(ControlChannel channel, int strand) => _onBegin();
            public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
            public void OnFree(ControlChannel channel, int strand) { }
            public void OnStepped(ControlChannel channel) { }
        }
    }
}
