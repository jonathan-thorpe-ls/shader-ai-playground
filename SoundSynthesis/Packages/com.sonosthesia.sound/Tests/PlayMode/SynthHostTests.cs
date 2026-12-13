// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>Live tests of the Unity host (plan M10).</summary>
    public unsafe class SynthHostTests
    {
        /// <summary>Renders the recorded events offline with the instance's initial values, through the safety stage's clamp.</summary>
        public static float[] RenderOffline(SubtractiveSynthGenerator synth, IReadOnlyList<SynthEvent> events, int frames, int sampleRate)
        {
            SubtractiveSynth* offline = SubtractiveSynth.Create(sampleRate, synth.seed);
            try
            {
                for (int p = 0; p < SubtractiveParameters.Count; p++) offline->Initialise((SubtractiveParam)p, synth.InitialValues[p]);
                var output = new float[frames];
                fixed (float* o = output) OfflineRenderer.Render(offline, events, o, frames, 256);
                for (int i = 0; i < frames; i++) output[i] = Math.Max(-1f, Math.Min(1f, output[i]));
                return output;
            }
            finally { SubtractiveSynth.Destroy(offline); }
        }

        [UnityTest]
        public IEnumerator LiveSequenceEqualsOfflineRender()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, sequence) = LiveSynth.Create(true, s =>
            {
                s.captureFrames = 48000 * 7;
                s.captureBlocks = 4096;
                s.captureMargins = 4096;
                s.recordEvents = true;
            });
            yield return LiveSynth.WaitRealtime(6f);

            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            float[] live = LiveSynth.ReadSamples(query);
            long[] margins = LiveSynth.ReadMargins(query);
            SynthBlockRecord[] blocks = LiveSynth.ReadBlocks(query);
            var events = new List<SynthEvent>(synth.RecordedEvents);
            long firstLoop = sequence.FirstLoopFrame;
            int latency = synth.latencyFrames;
            int sampleRate = query.sampleRate;
            float[] offline = null;
            sequence.enabled = false;
            // The offline render needs the instance's initial values, so render before destroying the component.
            offline = RenderOffline(synth, events.Where(e => e.time < live.Length).ToList(), live.Length, sampleRate);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            int first = -1;
            double largest = 0;
            for (int i = 0; i < live.Length; i++)
            {
                double d = Math.Abs(live[i] - offline[i]);
                if (d > 0 && first < 0) first = i;
                largest = Math.Max(largest, d);
            }
            var clampedAt = Enumerable.Range(0, live.Length).Where(i => Math.Abs(live[i]) >= 1f).ToList();
            if (clampedAt.Count > 0)
                Debug.Log($"M10 samples at full scale: {clampedAt.Count}, frames {string.Join(",", clampedAt.Take(40))}; " +
                          $"sequence started at {firstLoop}");
            var sorted = margins.Select(m => (double)m).ToList();
            Debug.Log($"M10 live against offline: {live.Length} frames, {events.Count} events, {blocks.Length} blocks of {query.bufferFrameCount}, " +
                      $"first loop at engine frame {firstLoop}, latency {latency} frames; arrival margin (event time minus engine frame on arrival) " +
                      $"min {sorted.Min()} median {LiveSynth.Percentile(sorted, 50)} max {sorted.Max()} frames; late {query.latest.eventsLate}; " +
                      $"peak {query.latest.peak:F3}, clamps {query.latest.clampedSamples}; first difference at frame {first}, largest {largest:E3}");
            Assert.That(query.latest.eventsLate, Is.EqualTo(0), "events arrived after their time");
            Assert.That(events.Count, Is.GreaterThan(20));
            Assert.That(SignalAnalysis.Rms(live), Is.GreaterThan(0.01));
            Assert.That(first, Is.EqualTo(-1), $"live differs from offline from frame {first}");
        }

        /// <summary>Both channels of the recorded events rendered offline with the instance's initial values, clamped as the safety stage does.</summary>
        public static (float[] left, float[] right) RenderOfflineStereo(SubtractiveSynthGenerator synth, IReadOnlyList<SynthEvent> events, int frames, int sampleRate)
        {
            SubtractiveSynth* offline = SubtractiveSynth.Create(sampleRate, synth.seed);
            try
            {
                for (int p = 0; p < SubtractiveParameters.Count; p++) offline->Initialise((SubtractiveParam)p, synth.InitialValues[p]);
                var left = new float[frames];
                var right = new float[frames];
                fixed (float* l = left)
                fixed (float* r = right)
                    OfflineRenderer.RenderStereo(offline, events, l, r, frames, 256);
                for (int i = 0; i < frames; i++)
                {
                    left[i] = Math.Max(-1f, Math.Min(1f, left[i]));
                    right[i] = Math.Max(-1f, Math.Min(1f, right[i]));
                }
                return (left, right);
            }
            finally { SubtractiveSynth.Destroy(offline); }
        }

        static int FirstDifference(float[] live, float[] offline)
        {
            for (int i = 0; i < live.Length; i++)
                if (live[i] != offline[i]) return i;
            return -1;
        }

        [UnityTest]
        public IEnumerator LiveSequenceWithEffectsEqualsOfflineRenderOnBothChannels()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, sequence) = LiveSynth.Create(true, s =>
            {
                s.captureFrames = 48000 * 7;
                s.captureBlocks = 4096;
                s.captureMargins = 4096;
                s.recordEvents = true;
                s.initialPatch.Set(SubtractiveParam.ChorusOn, 1f);
                s.initialPatch.Set(SubtractiveParam.ChorusDepth, 0.8f);
                s.initialPatch.Set(SubtractiveParam.DelayOn, 1f);
                s.initialPatch.Set(SubtractiveParam.DelayTimeSeconds, 0.23f);
                s.initialPatch.Set(SubtractiveParam.DelayFeedback, 0.5f);
                s.initialPatch.Set(SubtractiveParam.ReverbOn, 1f);
                s.initialPatch.Set(SubtractiveParam.ReverbMix, 0.35f);
            });
            yield return LiveSynth.WaitRealtime(6f);

            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(synth.RecordedEvents);
            int sampleRate = query.sampleRate;
            long late = query.latest.eventsLate;
            sequence.enabled = false;
            var (left, right) = RenderOfflineStereo(synth, events.Where(e => e.time < liveLeft.Length).ToList(), liveLeft.Length, sampleRate);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            Debug.Log($"M11 live against offline with chorus, delay and reverb on: {liveLeft.Length} frames, {events.Count} events, late {late}; " +
                      $"first difference left {firstLeft}, right {firstRight}");
            Assert.That(late, Is.EqualTo(0), "events arrived after their time");
            Assert.That(SignalAnalysis.Rms(liveLeft), Is.GreaterThan(0.01));
            Assert.That(FirstDifference(liveLeft, liveRight), Is.Not.EqualTo(-1), "the effects make the channels differ");
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
        }

        [UnityTest]
        public IEnumerator LiveSequenceWithModulationAndExpressionsEqualsOfflineRenderOnBothChannels()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, sequence) = LiveSynth.Create(true, s =>
            {
                s.captureFrames = 48000 * 7;
                s.captureBlocks = 4096;
                s.captureMargins = 4096;
                s.recordEvents = true;
                void Slot(int slot, ModSource source, ModDestination destination, float amount)
                {
                    s.initialPatch.Set(SubtractiveParameters.SlotSource(slot), (float)source);
                    s.initialPatch.Set(SubtractiveParameters.SlotDestination(slot), (float)destination);
                    s.initialPatch.Set(SubtractiveParameters.SlotAmount(slot), amount);
                }
                Slot(0, ModSource.NoteX, ModDestination.Pitch, 0.1f);
                Slot(1, ModSource.NoteY, ModDestination.Cutoff, 0.3f);
                Slot(2, ModSource.Lfo2, ModDestination.Pan, 0.8f);
                Slot(5, ModSource.Macro1, ModDestination.PulseWidth, 0.5f);
                s.initialPatch.Set(SubtractiveParam.Macro1, 0.4f);
                s.initialPatch.Set(SubtractiveParam.Lfo2RateHz, 3f);
            });
            // Every held note's expressions follow slow curves, sent once per frame as a touch drag would be.
            var held = new List<int>();
            synth.NoteStarted += (id, pitch, velocity) => held.Add(id);
            synth.NoteEnded += id => held.Remove(id);
            float start = Time.realtimeSinceStartup;
            int expressionsSent = 0;
            while (Time.realtimeSinceStartup - start < 6f)
            {
                float t = Time.realtimeSinceStartup - start;
                foreach (int id in held)
                {
                    synth.SetNoteExpression(id, NoteExpression.X, Mathf.Sin(t * 2.1f + id));
                    synth.SetNoteExpression(id, NoteExpression.Y, Mathf.Cos(t * 1.3f + id));
                    expressionsSent += 2;
                }
                if (t > 3f) synth.SetParameter(SubtractiveParam.Macro1, 0.9f);
                yield return null;
            }

            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(synth.RecordedEvents);
            int sampleRate = query.sampleRate;
            long late = query.latest.eventsLate;
            sequence.enabled = false;
            var (left, right) = RenderOfflineStereo(synth, events.Where(e => e.time < liveLeft.Length).ToList(), liveLeft.Length, sampleRate);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            int expressionEvents = events.Count(e => e.kind == SynthEventKind.NoteExpression && e.time < liveLeft.Length);
            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            Debug.Log($"M13 live against offline with four slots and note expressions: {liveLeft.Length} frames, {events.Count} events " +
                      $"({expressionEvents} expressions in the capture, {expressionsSent} sent), late {late}; first difference left {firstLeft}, right {firstRight}");
            Assert.That(late, Is.EqualTo(0), "events arrived after their time");
            Assert.That(expressionEvents, Is.GreaterThan(100));
            Assert.That(SignalAnalysis.Rms(liveLeft), Is.GreaterThan(0.01));
            Assert.That(FirstDifference(liveLeft, liveRight), Is.Not.EqualTo(-1), "LFO 2 on pan makes the channels differ");
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
        }

        [UnityTest]
        public IEnumerator ApiDoesNothingWithoutAnInstance()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, _) = LiveSynth.Create(false, s => s.playOnEnable = false);

            void AssertInert(string when)
            {
                Assert.DoesNotThrow(() =>
                {
                    Assert.That(synth.NoteOn(60, 1f), Is.EqualTo(-1), when);
                    Assert.That(synth.NoteOnAt(60, 1f, 1000), Is.EqualTo(-1), when);
                    synth.NoteOff(1);
                    synth.NoteOffAt(1, 1000);
                    synth.AllNotesOff();
                    synth.SetParameter(SubtractiveParam.CutoffHz, 500f);
                    synth.SetParameterAt(SubtractiveParam.CutoffHz, 500f, 1000);
                    Assert.That(synth.EstimatedEngineFrame, Is.EqualTo(-1), when);
                    Assert.That(synth.SampleRate, Is.EqualTo(-1), when);
                    Assert.That(synth.LatestReport.blockCounter, Is.EqualTo(0), when);
                    // Without an instance the target is the initial patch's value, which SetParameter wrote (phase 2 §7.2).
                    Assert.That(synth.initialPatch.TryGet(SubtractiveParam.CutoffHz, out float patchCutoff), Is.True, when);
                    Assert.That(synth.GetParameterTarget(SubtractiveParam.CutoffHz), Is.EqualTo(patchCutoff), when);
                    Assert.That(patchCutoff, Is.EqualTo(500f), when);
                    Assert.That(synth.SendStamp(), Is.False, when);
                }, when);
            }

            AssertInert("before Play");
            synth.Source.generator = synth;
            synth.Source.Play();
            yield return LiveSynth.WaitRealtime(0.5f);
            Assert.That(synth.EstimatedEngineFrame, Is.GreaterThan(0), "no instance while playing");
            Assert.That(synth.NoteOn(60, 0.5f), Is.GreaterThan(0));
            synth.Source.Stop();
            synth.Source.generator = null;
            yield return LiveSynth.WaitRealtime(0.2f);
            AssertInert("after Stop");
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();
        }

        [UnityTest, Explicit, Category("M10Long"), Timeout(2400000)]
        public IEnumerator FiveMinuteSequenceRun()
        {
            // EnterPlayMode and ExitPlayMode act only when the test's own enumerator yields them,
            // not from a nested enumerator: the run itself is a helper that stays in Play Mode.
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var result = new SequenceRunResult();
            yield return SequenceRun(300f, "M10 five-minute", result);
            yield return new ExitPlayMode();
            result.AssertClean();
        }

        /// <summary>What <see cref="SequenceRun"/> measured; asserted after leaving Play Mode.</summary>
        public sealed class SequenceRunResult
        {
            public string failure;
            public int profilerFramesWithSynth, gaps;
            public long allocationsOnSynthThread;
            public SynthReport report;

            /// <summary>No drops, clamps, resets, late events, dspTime gaps or audio-thread allocation.</summary>
            public void AssertClean()
            {
                Assert.That(failure, Is.Null);
                Assert.That(profilerFramesWithSynth, Is.GreaterThan(0), "the synth's Process was not found in the Profiler data");
                Assert.That(allocationsOnSynthThread, Is.EqualTo(0), "managed allocation on the synth's audio thread");
                Assert.That(report.eventsDropped, Is.EqualTo(0));
                Assert.That(report.eventsLate, Is.EqualTo(0));
                Assert.That(report.clampedSamples, Is.EqualTo(0));
                Assert.That(report.nonFiniteResets, Is.EqualTo(0));
                Assert.That(gaps, Is.EqualTo(0));
            }
        }

        /// <summary>Plays the default sequence for <paramref name="seconds"/>; call it in Play Mode.</summary>
        public static IEnumerator SequenceRun(float seconds, string label, SequenceRunResult result)
        {
            if (!Application.isPlaying)
            {
                result.failure = $"{label}: not in Play Mode";
                yield break;
            }
            Application.targetFrameRate = 60;
            int blocksExpected = (int)(seconds * 48000 / 256) + 2000;
            var (listener, synth, _) = LiveSynth.Create(true, s =>
            {
                s.captureBlocks = blocksExpected;
                s.captureMargins = (int)(seconds * 20) + 1000;
            });
            var counter = new AllocationCounter();
            counter.Start();
            float start = Time.realtimeSinceStartup;
            SynthReport lastSeen = default;
            int configChanges = 0;
            AudioSettings.AudioConfigurationChangeHandler onChange = _ => configChanges++;
            AudioSettings.OnAudioConfigurationChanged += onChange;
            // Main-thread stalls: the sequence schedules from the main thread, so a long frame can
            // send events whose frames have passed.
            double longestFrameMs = 0, longestCollectMs = 0;
            int framesOver100Ms = 0, mainFrames = 0;
            var collectWatch = new System.Diagnostics.Stopwatch();
            while (Time.realtimeSinceStartup - start < seconds)
            {
                float waitStart = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - waitStart < 2f)
                {
                    yield return null;
                    double ms = Time.unscaledDeltaTime * 1000.0;
                    mainFrames++;
                    if (ms > longestFrameMs) longestFrameMs = ms;
                    if (ms > 100) framesOver100Ms++;
                }
                collectWatch.Restart();
                counter.Collect();
                longestCollectMs = Math.Max(longestCollectMs, collectWatch.Elapsed.TotalMilliseconds);
                if (synth.TryQuery(out SynthQuery live))
                {
                    lastSeen = live.latest;
                    continue;
                }
                float lostAt = Time.realtimeSinceStartup - start;
                bool playing = synth.Source.isPlaying;
                AudioConfiguration config = AudioSettings.GetConfiguration();
                AudioSettings.OnAudioConfigurationChanged -= onChange;
                LiveSynth.Destroy(listener, synth);
                counter.Stop();
                result.failure = $"{label}: no instance at {lostAt:F0} s (checked every 2 s); source playing {playing}; audio configuration changes {configChanges}; " +
                            $"last report: block {lastSeen.blockCounter}, engine frame {lastSeen.engineFrame}, dspTime {lastSeen.dspTime}; " +
                            $"audio configuration now {config.sampleRate} Hz, buffer {config.dspBufferSize}; AudioSettings.dspTime {AudioSettings.dspTime:F1} s";
                Debug.Log(result.failure);
                yield break;
            }
            counter.Stop();
            AudioSettings.OnAudioConfigurationChanged -= onChange;

            bool queried = synth.TryQuery(out SynthQuery q);
            SynthBlockRecord[] blocks = queried ? LiveSynth.ReadBlocks(q) : null;
            long[] margins = queried ? LiveSynth.ReadMargins(q) : null;
            SynthReport r = q.latest;
            LiveSynth.Destroy(listener, synth);
            if (!queried)
            {
                result.failure = $"{label}: no instance at the end";
                yield break;
            }

            int gaps = LiveSynth.DspGaps(blocks);
            double wall = LiveSynth.TicksToMicroseconds(blocks[blocks.Length - 1].startTicks - blocks[0].startTicks) * 1e-6;
            double framesPerSecond = (blocks[blocks.Length - 1].engineFrame - blocks[0].engineFrame) / wall;
            var durations = blocks.Select(b => LiveSynth.TicksToMicroseconds(b.endTicks - b.startTicks)).ToList();
            var sortedMargins = margins.Select(m => (double)m).ToList();
            // Late events in arrival order: a cluster is a run of consecutive negative margins.
            int lateClusters = 0;
            for (int i = 0; i < margins.Length; i++)
                if (margins[i] < 0 && (i == 0 || margins[i - 1] >= 0)) lateClusters++;
            Debug.Log($"{label}: main thread: {mainFrames} frames, longest {longestFrameMs:F0} ms, {framesOver100Ms} over 100 ms, " +
                      $"longest Profiler collection {longestCollectMs:F0} ms; late events {margins.Count(m => m < 0)} in {lateClusters} clusters");
            Debug.Log($"{label}: {seconds} s, {blocks.Length} blocks, {framesPerSecond:F0} frames/s, dspTime gaps {gaps}, audio configuration changes {configChanges}; " +
                      $"dropped {r.eventsDropped}, late {r.eventsLate}, clamped {r.clampedSamples}, resets {r.nonFiniteResets}, peak {r.peak:F3} (last block); " +
                      $"margin min {sortedMargins.Min()} median {LiveSynth.Percentile(sortedMargins, 50)} frames over {margins.Length} events; " +
                      $"block duration median {LiveSynth.Percentile(durations, 50):F1} us, p99.9 {LiveSynth.Percentile(durations, 99.9):F1}, max {durations.Max():F1}; " +
                      $"GC.Alloc on the synth thread ({counter.SynthThread}) {counter.OnSynthThread}, other audio threads {counter.OnAudioThreads}, " +
                      $"elsewhere {counter.Elsewhere}, over {counter.Frames} Profiler frames ({counter.FramesWithSynth} with the synth)");
            result.profilerFramesWithSynth = counter.FramesWithSynth;
            result.allocationsOnSynthThread = counter.OnSynthThread;
            result.gaps = gaps;
            result.report = r;
        }
    }
}
