// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M7).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>Sends one note-on and one note-off, or one stamp, per frame from <c>Update</c> (phase 3, M6: a send from the test runner loses a frame).</summary>
    public sealed class FrameSender : MonoBehaviour
    {
        public SubtractiveSynthGenerator synth;
        public int notesLeft;
        public int stampsLeft;
        int _previous = -1;

        void Update()
        {
            if (synth == null) return;
            if (notesLeft > 0)
            {
                if (_previous >= 0) synth.NoteOff(_previous);
                _previous = synth.NoteOn(48 + notesLeft % 24, 0.5f);
                notesLeft--;
                if (notesLeft == 0 && _previous >= 0)
                {
                    synth.NoteOff(_previous);
                    _previous = -1;
                }
            }
            else if (stampsLeft > 0)
            {
                synth.SendStamp();
                stampsLeft--;
            }
        }

        public bool Done => notesLeft == 0 && stampsLeft == 0;
    }

    /// <summary>The direct path (phase 3 plan §5.4, M7): the shared clock, the rings, and their safety.</summary>
    public class DirectPathTests
    {
        /// <summary>Nearest-rank percentile of a histogram whose bin i stands for <paramref name="low"/> + i.</summary>
        public static double HistogramPercentile(int[] bins, int low, double p)
        {
            long total = bins.Sum(b => (long)b);
            if (total == 0) return double.NaN;
            long rank = Math.Max(1, (long)Math.Ceiling(p / 100.0 * total));
            long seen = 0;
            for (int i = 0; i < bins.Length; i++)
            {
                seen += bins[i];
                if (seen >= rank) return low + i;
            }
            return low + bins.Length - 1;
        }

        static (int min, int max) HistogramRange(int[] bins, int low)
        {
            int first = Array.FindIndex(bins, b => b > 0), last = Array.FindLastIndex(bins, b => b > 0);
            return first < 0 ? (0, 0) : (low + first, low + last);
        }

        /// <summary>
        /// The clock read from the main thread every frame and from a second thread every
        /// millisecond: how far a raw reading ever goes back, and the jitter of the mapping (the
        /// per-block change of its offset) against the audio thread's own block frames.
        /// </summary>
        static IEnumerator ClockRun(float seconds, string label)
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(true, s =>
            {
                s.inputPath = SynthInputPath.Direct;
                // This test is about the clock, not the margin (phase 7, M3).
                LiveSynth.WideMargin(s);
            });
            LiveSynth.LongestFrameMs = 0f;
            float lastFrame = 0f;
            yield return LiveSynth.WaitRealtime(1f);
            synth.ClearClockHistograms();

            long threadReads = 0, threadBack = 0, threadLargestBack = 0;
            bool stop = false;
            Exception threadError = null;
            var thread = new Thread(() =>
            {
                try
                {
                    long previous = long.MinValue;
                    while (!Volatile.Read(ref stop))
                    {
                        if (synth.TryReadClock(SynthArrival.Now, out long frame, out _, out _))
                        {
                            threadReads++;
                            if (frame < previous)
                            {
                                threadBack++;
                                threadLargestBack = Math.Max(threadLargestBack, previous - frame);
                            }
                            previous = frame;
                        }
                        Thread.Sleep(1);
                    }
                }
                catch (Exception e) { threadError = e; }
            }) { IsBackground = true, Name = "M7 clock reader" };
            thread.Start();

            long mainReads = 0, mainBack = 0, mainLargestBack = 0, mainPrevious = long.MinValue;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                lastFrame = Time.realtimeSinceStartup;
                yield return null;
                LiveSynth.LongestFrameMs = Mathf.Max(LiveSynth.LongestFrameMs, (Time.realtimeSinceStartup - lastFrame) * 1000f);
                if (!synth.TryReadClock(SynthArrival.Now, out long frame, out _, out _)) continue;
                mainReads++;
                if (frame < mainPrevious)
                {
                    mainBack++;
                    mainLargestBack = Math.Max(mainLargestBack, mainPrevious - frame);
                }
                mainPrevious = frame;
            }
            Volatile.Write(ref stop, true);
            thread.Join();

            var change = new int[SynthDirectLink.HistogramBins];
            var residual = new int[SynthDirectLink.HistogramBins];
            bool read = synth.TryReadClock(SynthArrival.Now, out _, out long blocks, out double largestRise, change, residual);
            long late = synth.LatestReport.eventsLate;
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Assert.That(threadError, Is.Null);
            Assert.That(read, Is.True, "no clock at the end");
            int c = SynthDirectLink.ChangeHistogramLow, r = SynthDirectLink.ResidualHistogramLow;
            var (changeMin, changeMax) = HistogramRange(change, c);
            var (residualMin, residualMax) = HistogramRange(residual, r);
            Debug.Log(Inv($"{label}: {seconds:F0} s, {blocks} blocks; raw readings: main thread {mainReads}, back {mainBack} (largest {mainLargestBack} frames); ") +
                      Inv($"second thread {threadReads}, back {threadBack} (largest {threadLargestBack}); offset change per block (frames) min {changeMin} ") +
                      Inv($"p50 {HistogramPercentile(change, c, 50)} p99 {HistogramPercentile(change, c, 99)} p99.9 {HistogramPercentile(change, c, 99.9)} max {changeMax}, largest rise {largestRise:F2}; ") +
                      Inv($"block frame minus the clock's prediction: min {residualMin} p1 {HistogramPercentile(residual, r, 1)} p50 {HistogramPercentile(residual, r, 50)} ") +
                      Inv($"p99 {HistogramPercentile(residual, r, 99)} max {residualMax}; sequence late {late}, longest frame {LiveSynth.LongestFrameMs:F0} ms"));
            Assert.That(blocks, Is.GreaterThan(seconds * 100));
            Assert.That(mainReads, Is.GreaterThan(seconds * 30));
            Assert.That(threadReads, Is.GreaterThan(seconds * 100));
            // The offset falls by at most 1000 ppm between blocks; a raw reading may round one frame back.
            Assert.That(Math.Max(mainLargestBack, threadLargestBack), Is.LessThanOrEqualTo(1), "the clock went back");
            Assert.That(late, Is.EqualTo(0), Inv($"late events; longest frame {LiveSynth.LongestFrameMs:F0} ms"));
        }

        [UnityTest, Category("SoundLive"), Timeout(300000)] // M7
        public IEnumerator ClockIsMonotonic() => ClockRun(20f, "M7 clock");

        [UnityTest, Explicit, Category("SoundLong"), Timeout(900000)] // M7
        public IEnumerator ClockOverFiveMinutes() => ClockRun(300f, "M7 clock, five minutes");

        /// <summary>
        /// Arrival margins of live notes and the send-to-apply delay of stamps, through the pipe
        /// and through the ring, in the same session and configuration, sent from <c>Update</c>.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(600000)] // M7
        public IEnumerator MarginsAndDelayOnBothPaths()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var lines = new List<string>();
            var late = new Dictionary<SynthInputPath, long>();
            foreach (SynthInputPath path in new[] { SynthInputPath.Pipe, SynthInputPath.Direct })
            {
                var (listener, synth, _) = LiveSynth.Create(false, s =>
                {
                    s.inputPath = path;
                    s.captureMargins = 1200;
                    s.captureDelays = 400;
                    s.initialPatch.Set(SubtractiveParam.MasterGainDb, -30f);
                });
                yield return LiveSynth.WaitRealtime(1f);
                var sender = synth.gameObject.AddComponent<FrameSender>();
                sender.synth = synth;
                sender.notesLeft = 500;
                sender.stampsLeft = 300;
                while (!sender.Done) yield return null;
                yield return LiveSynth.WaitRealtime(0.5f);
                bool queried = synth.TryQuery(out SynthQuery q);
                long[] margins = queried ? LiveSynth.ReadMargins(q) : Array.Empty<long>();
                long[] delays = queried ? LiveSynth.ReadDelays(q) : Array.Empty<long>();
                int scheduled = path == SynthInputPath.Pipe ? synth.latencyFrames : synth.directLatencyFrames;
                LiveSynth.Destroy(listener, synth);
                yield return null;
                Assert.That(queried, Is.True, $"{path}: no instance");
                var m = margins.Select(v => (double)v).ToList();
                var ms = delays.Select(d => LiveSynth.TicksToMicroseconds(d) / 1000.0).ToList();
                late[path] = q.latest.eventsLate;
                lines.Add(Inv($"{path} (scheduled {scheduled} frames ahead): {m.Count} events, margin min {m.Min()} p1 {LiveSynth.Percentile(m, 1)} median {LiveSynth.Percentile(m, 50)} max {m.Max()} frames, late {q.latest.eventsLate}; ") +
                          Inv($"{ms.Count} stamps, delay min {ms.Min():F2} median {LiveSynth.Percentile(ms, 50):F2} p95 {LiveSynth.Percentile(ms, 95):F2} p99 {LiveSynth.Percentile(ms, 99):F2} max {ms.Max():F2} ms"));
                Assert.That(m.Count, Is.EqualTo(1000), path.ToString());
                Assert.That(ms.Count, Is.EqualTo(300), path.ToString());
            }
            yield return new ExitPlayMode();
            Debug.Log("M7 pipe against ring, " + SynthHostTests.EditorDescription() + ": " + string.Join(" | ", lines));
            Assert.That(late[SynthInputPath.Direct], Is.EqualTo(0), "events on the ring were late");
        }

        /// <summary>
        /// A second thread writes to the thread ring at 1 kHz while the instance is disabled and
        /// enabled, reset by <c>AudioSettings.Reset</c>, stopped and started, and finally while
        /// Play Mode exits: no crash, every event accounted for, no allocation on the audio thread.
        /// </summary>
        const double MinGapAtFullMs = 500;

        static IEnumerator Churn(float seconds, string label)
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.inputPath = SynthInputPath.Direct;
                s.initialPatch.Set(SubtractiveParam.MasterGainDb, -40f);
                s.initialPatch.Set(SubtractiveParam.AmpRelease, 0.02f);
            });
            yield return LiveSynth.WaitRealtime(0.5f);
            SynthThreadInput input = synth.CreateThreadInput();
            Assert.That(input, Is.Not.Null);
            Assert.That(synth.CreateThreadInput(), Is.Null, "a second producer for the thread ring");

            long attempts = 0, accepted = 0;
            double longestGapMs = 0, shortestGapAtFullMs = double.MaxValue;
            bool stop = false;
            Exception threadError = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var watch = Stopwatch.StartNew();
                    double periodTicks = Stopwatch.Frequency / 1000.0;
                    long next = 0;
                    int held = -1, k = 0;
                    long drained = -1, lastDrain = 0, fullBefore = 0;
                    while (!Volatile.Read(ref stop))
                    {
                        while (watch.ElapsedTicks < next) Thread.SpinWait(50);
                        next += (long)periodTicks;
                        attempts++;
                        if (held < 0)
                        {
                            held = input.NoteOn(48 + k++ % 24, 0.5f);
                            if (held >= 0) accepted++;
                        }
                        else
                        {
                            if (input.NoteOff(held)) accepted++;
                            held = -1;
                        }
                        // The time since the audio thread last took anything from the ring (phase 7, M2).
                        SynthRingCounters now = input.Counters;
                        double gapMs = (watch.ElapsedTicks - lastDrain) * 1000.0 / Stopwatch.Frequency;
                        longestGapMs = Math.Max(longestGapMs, gapMs);
                        if (now.full > fullBefore)
                        {
                            fullBefore = now.full;
                            shortestGapAtFullMs = Math.Min(shortestGapAtFullMs, gapMs);
                        }
                        if (now.applied + now.stale != drained)
                        {
                            drained = now.applied + now.stale;
                            lastDrain = watch.ElapsedTicks;
                        }
                    }
                }
                catch (Exception e) { threadError = e; }
            }) { IsBackground = true, Name = "M7 producer" };

            var counter = new AllocationCounter();
            counter.Start();
            thread.Start();
            int disables = 0, resets = 0, restarts = 0;
            float start = Time.realtimeSinceStartup, lastCollect = start;
            for (int step = 0; Time.realtimeSinceStartup - start < seconds; step++)
            {
                switch (step % 3)
                {
                    case 0:
                        synth.enabled = false;
                        yield return null;
                        synth.enabled = true;
                        disables++;
                        break;
                    case 1:
                        AudioSettings.Reset(AudioSettings.GetConfiguration());
                        resets++;
                        break;
                    default:
                        synth.Source.Stop();
                        yield return null;
                        synth.Source.Play();
                        restarts++;
                        break;
                }
                yield return LiveSynth.WaitRealtime(1.2f);
                if (Time.realtimeSinceStartup - lastCollect > 2f)
                {
                    counter.Collect();
                    lastCollect = Time.realtimeSinceStartup;
                }
            }
            counter.Stop();
            // Play Mode exits while the thread still writes: the generator and the instance go,
            // and the producer's reference keeps the memory valid.
            yield return new ExitPlayMode();
            yield return LiveSynth.WaitRealtime(0.3f);
            Volatile.Write(ref stop, true);
            thread.Join();
            SynthRingCounters c = input.Counters;
            input.Dispose();

            long undrained = c.written - c.applied - c.stale;
            Debug.Log(Inv($"{label}: {seconds:F0} s at 1 kHz; {disables} disables, {resets} audio resets, {restarts} stops; ") +
                      Inv($"attempts {attempts}, accepted {accepted}; ring: written {c.written}, full {c.full}, no instance {c.noInstance}, ") +
                      Inv($"applied {c.applied}, stale (written for an instance that ended first) {c.stale}, left in the ring at the end {undrained}; ") +
                      Inv($"longest gap between drains {longestGapMs:F0} ms, shortest at a full ring {(c.full > 0 ? shortestGapAtFullMs : 0):F0} ms; ") +
                      Inv($"GC.Alloc on the synth thread ({counter.SynthThread}) {counter.OnSynthThread} over {counter.FramesWithSynth} Profiler frames with the synth"));
            Assert.That(threadError, Is.Null);
            Assert.That(c.written + c.full + c.noInstance, Is.EqualTo(attempts), "every attempt is counted once");
            // The ring holds a second of this producer's events. An audio reset may keep the audio thread
            // away longer, and then refusing an event is right; at any other time the ring is never full.
            if (c.full > 0) Assert.That(shortestGapAtFullMs, Is.GreaterThan(MinGapAtFullMs), "the ring was full although the audio thread was reading it");
            Assert.That(undrained, Is.InRange(0, SynthDirectLink.RingCapacity));
            Assert.That(c.applied, Is.GreaterThan(attempts / 2), "most events were applied");
            Assert.That(counter.FramesWithSynth, Is.GreaterThan(0));
            Assert.That(counter.OnSynthThread, Is.EqualTo(0), "managed allocation on the synth's audio thread");
        }

        [UnityTest, Category("SoundLive"), Timeout(300000)] // M7
        public IEnumerator ThreadProducerSurvivesInstanceChurn() => Churn(12f, "M7 churn");

        [UnityTest, Explicit, Category("SoundLong"), Timeout(900000)] // M7
        public IEnumerator ThreadProducerSurvivesTwoMinutesOfChurn() => Churn(120f, "M7 churn, two minutes");
    }
}
