// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>The display monitor of the host (phase 2 plan §7.4, M6).</summary>
    public class SynthMonitorTests
    {
        /// <summary>Frequency from the rising zero crossings of a steady tone (linear interpolation between samples).</summary>
        static double ZeroCrossingFrequency(float[] s, int count, int sampleRate)
        {
            double first = -1, last = -1;
            int crossings = 0;
            for (int i = 1; i < count; i++)
            {
                if (!(s[i - 1] < 0f && s[i] >= 0f)) continue;
                double at = i - 1 + s[i - 1] / (s[i - 1] - (double)s[i]);
                if (first < 0) first = at;
                last = at;
                crossings++;
            }
            return crossings < 2 ? 0 : (crossings - 1) * (double)sampleRate / (last - first);
        }

        [UnityTest]
        public IEnumerator MonitorShowsALiveNote()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.initialPatch.Set(SubtractiveParam.Osc1Shape, (float)OscillatorShape.Sine);
                s.initialPatch.Set(SubtractiveParam.CutoffHz, 20000f);
            });
            yield return LiveSynth.WaitRealtime(0.3f);

            int id = synth.NoteOn(57f, 1f); // 220 Hz
            yield return LiveSynth.WaitRealtime(0.6f);
            var ring = new float[SynthMonitor.RingLength];
            int copied = synth.ReadScope(ring, out long written);
            int sampleRate = synth.SampleRate;
            var slots = new VoiceState[SubtractiveSynth.MaxVoices];
            int slotCount = synth.ReadVoices(slots);
            SynthReport report = synth.LatestReport;
            bool blockPeakFound = synth.TryMonitorBlockPeak(report.blockCounter, out float blockPeak);
            long cursor = 0;
            bool peaksRead = synth.ReadPeaks(ref cursor, out float left, out float right, out long clamped);
            long cursorAfterFirstRead = cursor;

            synth.NoteOff(id);
            yield return LiveSynth.WaitRealtime(0.1f);
            var released = new VoiceState[SubtractiveSynth.MaxVoices];
            synth.ReadVoices(released);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            double frequency = ZeroCrossingFrequency(ring, copied, sampleRate);
            int slot = Array.FindIndex(slots, v => v.voiceId == id);
            VoiceState shown = slot >= 0 ? slots[slot] : default;
            Debug.Log(FormattableString.Invariant(
                $"M6 monitor: {copied} samples of {written} written, {frequency:F2} Hz; slot {slot}: stage {shown.stage}, level {shown.level:F3}, pitch {shown.pitch:F2}; block {report.blockCounter} peak report {report.peak:F4} monitor {blockPeak:F4}; peaks since start {left:F4} {right:F4}, clamped {clamped}"));

            Assert.That(copied, Is.EqualTo(SynthMonitor.RingLength));
            Assert.That(written, Is.GreaterThan(copied));
            Assert.That(frequency, Is.EqualTo(220.0).Within(0.5), "the ring holds the note's frequency");
            Assert.That(slotCount, Is.EqualTo(SubtractiveSynth.MaxVoices));
            Assert.That(slot, Is.GreaterThanOrEqualTo(0), "a slot shows the note's identifier");
            Assert.That(slots[slot].stage, Is.EqualTo(EnvelopeStage.Sustain));
            Assert.That(slots[slot].flags, Is.EqualTo(VoiceFlags.Active));
            Assert.That(slots[slot].level, Is.EqualTo(0.8f).Within(1e-3f), "default sustain 0.8 at velocity 1");
            Assert.That(slots[slot].pitch, Is.EqualTo(57f).Within(1e-4f));
            Assert.That(Array.FindAll(slots, v => v.voiceId >= 0), Has.Length.EqualTo(1), "only one slot is in use");
            Assert.That(blockPeakFound, Is.True);
            Assert.That(blockPeak, Is.EqualTo(report.peak), "the monitor's block peak is the report's");
            Assert.That(peaksRead, Is.True);
            Assert.That(left, Is.EqualTo(right), "mono output: both channels alike");
            Assert.That(left, Is.GreaterThanOrEqualTo(report.peak));
            Assert.That(cursorAfterFirstRead, Is.GreaterThan(report.blockCounter));
            Assert.That(clamped, Is.Zero);
            int releasedSlot = Array.FindIndex(released, v => v.voiceId == id);
            Assert.That(releasedSlot, Is.EqualTo(slot));
            Assert.That(released[slot].stage, Is.EqualTo(EnvelopeStage.Release));
            Assert.That(released[slot].flags, Is.EqualTo(VoiceFlags.Active | VoiceFlags.Released));
        }

        [UnityTest]
        public IEnumerator MonitorReadsAreSafeWithoutAnInstance()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, _) = LiveSynth.Create(false, s => s.playOnEnable = false);
            var ring = new float[64];
            var slots = new VoiceState[SubtractiveSynth.MaxVoices];
            var results = new System.Collections.Generic.List<string>();

            void Read(string when)
            {
                long cursor = 5;
                int copied = synth.ReadScope(ring, out long written);
                bool peaks = synth.ReadPeaks(ref cursor, out float l, out float r, out long c);
                int voices = synth.ReadVoices(slots);
                results.Add(FormattableString.Invariant($"{when}: {copied} {written} {peaks} {cursor} {l} {r} {c} {voices} {synth.TryMonitorBlockPeak(0, out _)}"));
            }

            Read("before Play");
            synth.Source.generator = synth;
            synth.Source.Play();
            yield return LiveSynth.WaitRealtime(0.3f);
            int playingCopied = synth.ReadScope(ring, out _);
            synth.Source.Stop();
            synth.Source.generator = null;
            yield return LiveSynth.WaitRealtime(0.2f);
            Read("after Stop");
            int nullCopied = synth.ReadScope(null, out _);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Assert.That(playingCopied, Is.EqualTo(64), "with an instance the ring is read");
            Assert.That(results, Is.EqualTo(new[]
            {
                "before Play: 0 -1 False 5 0 0 0 0 False",
                "after Stop: 0 -1 False 5 0 0 0 0 False",
            }));
            Assert.That(nullCopied, Is.Zero);
        }

        [UnityTest]
        public IEnumerator MonitoredSequenceAllocatesNothingOnTheAudioThread()
        {
            // The monitor is written in every block; the phase 1 allocation check over a short run.
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var result = new SynthHostTests.SequenceRunResult();
            yield return SynthHostTests.SequenceRun(12f, "M6 monitored", result);
            yield return new ExitPlayMode();
            Assert.That(result.failure, Is.Null);
            Assert.That(result.profilerFramesWithSynth, Is.GreaterThan(0), "the synth's Process was not found in the Profiler data");
            Assert.That(result.allocationsOnSynthThread, Is.EqualTo(0), "managed allocation on the synth's audio thread");
            Assert.That(result.report.eventsDropped, Is.EqualTo(0));
            Assert.That(result.report.clampedSamples, Is.EqualTo(0));
            Assert.That(result.report.nonFiniteResets, Is.EqualTo(0));
            Assert.That(result.gaps, Is.EqualTo(0));
            // Late events are logged, not asserted: the Profiler collection this method runs on the
            // main thread every 2 s (over 200 ms headless) delays the sequence's sends from that
            // thread. Timing is asserted by LiveSequenceEqualsOfflineRender, which runs no Profiler.
        }
    }
}
