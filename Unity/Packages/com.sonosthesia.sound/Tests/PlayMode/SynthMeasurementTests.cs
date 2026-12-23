// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>POC 1 measurements (plan M12) that need the live host.</summary>
    public class SynthMeasurementTests
    {
        /// <summary>M4 method: stamps sent once per frame at 60 fps, delay to the start of the next block after arrival.</summary>
        [UnityTest, Category("SoundLive"), Timeout(600000)] // M12
        public IEnumerator MessageToAudioDelay()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(true, s => s.captureDelays = 600);
            yield return LiveSynth.WaitRealtime(1f);
            for (int i = 0; i < 500; i++)
            {
                synth.SendStamp();
                yield return null;
            }
            yield return LiveSynth.WaitRealtime(0.5f);
            bool queried = synth.TryQuery(out SynthQuery q);
            long[] delays = queried ? LiveSynth.ReadDelays(q) : Array.Empty<long>();
            int buffer = q.bufferFrameCount;
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Assert.That(queried, Is.True, "no instance");
            var ms = delays.Select(d => LiveSynth.TicksToMicroseconds(d) / 1000.0).ToList();
            Debug.Log($"M12 message-to-audio delay, synth playing the sequence, buffer {buffer}: {ms.Count} stamps, " +
                      $"min {ms.Min():F2} median {LiveSynth.Percentile(ms, 50):F2} p95 {LiveSynth.Percentile(ms, 95):F2} " +
                      $"p99 {LiveSynth.Percentile(ms, 99):F2} max {ms.Max():F2} ms");
            Assert.That(ms.Count, Is.EqualTo(500));
        }

        /// <summary>
        /// Notes sent from the main thread with no frame (scheduled at the estimated engine frame plus
        /// <c>latencyFrames</c>), one note-on and one note-off per frame at 60 fps: the arrival margin
        /// (event frame minus engine frame when the event arrived) and the late count.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(600000)] // M12
        public IEnumerator LiveNoteMargin()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.captureMargins = 2000;
                s.initialPatch.Set(SubtractiveParam.MasterGainDb, -30f);
            });
            yield return LiveSynth.WaitRealtime(1f);
            int previous = -1;
            for (int i = 0; i < 500; i++)
            {
                if (previous >= 0) synth.NoteOff(previous);
                previous = synth.NoteOn(48 + i % 24, 0.5f);
                yield return null;
            }
            if (previous >= 0) synth.NoteOff(previous);
            yield return LiveSynth.WaitRealtime(0.5f);
            bool queried = synth.TryQuery(out SynthQuery q);
            long[] margins = queried ? LiveSynth.ReadMargins(q) : Array.Empty<long>();
            SynthReport r = q.latest;
            int latency = synth.latencyFrames;
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Assert.That(queried, Is.True, "no instance");
            var m = margins.Select(v => (double)v).ToList();
            Debug.Log($"M12 live note margin, latency {latency} frames: {m.Count} events, min {m.Min()} median {LiveSynth.Percentile(m, 50)} " +
                      $"p1 {LiveSynth.Percentile(m, 1)} max {m.Max()} frames; late {r.eventsLate}, dropped {r.eventsDropped}");
            Assert.That(m.Count, Is.EqualTo(1000));
        }

        /// <summary>Live block duration with 1, 4 and 8 held voices (saw, two oscillators and noise, SVF then ladder).</summary>
        [UnityTest, Category("SoundLive"), Timeout(600000)] // M12
        public IEnumerator LiveBlockDuration()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var lines = new List<string>();
            var failures = new List<string>();
            foreach (SynthFilterType filter in new[] { SynthFilterType.SvfLowPass, SynthFilterType.LadderLowPass })
            {
                foreach (int voices in new[] { 0, 1, 4, 8 })
                {
                    var (listener, synth, _) = LiveSynth.Create(false, s =>
                    {
                        s.captureBlocks = 4096;
                        s.initialPatch.Set(SubtractiveParam.Osc2Level, 0.7f);
                        s.initialPatch.Set(SubtractiveParam.Osc2Shape, (float)Sonosthesia.Sound.Dsp.OscillatorShape.Pulse);
                        s.initialPatch.Set(SubtractiveParam.NoiseLevel, 0.1f);
                        s.initialPatch.Set(SubtractiveParam.FilterType, (float)filter);
                        s.initialPatch.Set(SubtractiveParam.Resonance, 0.5f);
                        s.initialPatch.Set(SubtractiveParam.AmpSustain, 1f);
                        s.initialPatch.Set(SubtractiveParam.MasterGainDb, -30f);
                    });
                    yield return LiveSynth.WaitRealtime(0.3f);
                    for (int v = 0; v < voices; v++) synth.NoteOn(48 + 4 * v, 0.8f);
                    yield return LiveSynth.WaitRealtime(0.5f);
                    int skip = synth.TryQuery(out SynthQuery before) ? LiveSynth.ReadBlocks(before).Length : 0;
                    yield return LiveSynth.WaitRealtime(5f);
                    if (!synth.TryQuery(out SynthQuery q))
                    {
                        failures.Add($"{filter} {voices} voices: no instance");
                        LiveSynth.Destroy(listener, synth);
                        continue;
                    }
                    SynthBlockRecord[] blocks = LiveSynth.ReadBlocks(q).Skip(skip).ToArray();
                    LiveSynth.Destroy(listener, synth);
                    yield return null;
                    var us = blocks.Select(b => LiveSynth.TicksToMicroseconds(b.endTicks - b.startTicks)).ToList();
                    int active = blocks.Length > 0 ? blocks[blocks.Length - 1].voicesActive : -1;
                    double blockUs = q.bufferFrameCount * 1e6 / q.sampleRate;
                    double median = LiveSynth.Percentile(us, 50);
                    lines.Add($"{filter} {voices} voices ({active} active): median {median:F1} us ({100 * median / blockUs:F2} % of the block), " +
                              $"p99 {LiveSynth.Percentile(us, 99):F1}, max {us.Max():F1} us over {us.Count} blocks");
                    if (active != voices) failures.Add($"{filter} {voices} voices: {active} active");
                }
            }
            yield return new ExitPlayMode();
            Debug.Log("M12 live block duration, buffer 256 (5333 us per block): " + string.Join("; ", lines));
            Assert.That(failures, Is.Empty);
        }

        [UnityTest, Explicit, Category("SoundLong"), Timeout(2400000 * 2)] // M12
        public IEnumerator ThirtyMinuteSequenceRun()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var result = new SynthHostTests.SequenceRunResult();
            yield return SynthHostTests.SequenceRun(1800f, "M12 thirty-minute", result);
            yield return new ExitPlayMode();
            result.AssertClean();
        }
    }
}
