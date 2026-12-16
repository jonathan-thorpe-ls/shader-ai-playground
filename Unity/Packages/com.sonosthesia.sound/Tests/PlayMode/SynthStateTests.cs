// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4, M5 to M7).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary><see cref="SynthState"/> on a live synthesizer (phase 4 plan §5.4, M5). Run with the machine unlocked.</summary>
    public unsafe class SynthStateTests
    {
        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        static (GameObject listener, SubtractiveSynthGenerator synth, SynthState state) Create()
        {
            SynthState state = null;
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.initialPatch.Set(SubtractiveParam.Osc1Shape, (float)OscillatorShape.Sine);
                s.initialPatch.Set(SubtractiveParam.CutoffHz, 20000f);
                s.initialPatch.Set(SubtractiveParam.AmpRelease, 0.1f);
                state = s.gameObject.AddComponent<SynthState>();
            });
            return (listener, synth, state);
        }

        /// <summary>
        /// A note's fields appear within two frames of the frame in which the engine had rendered its
        /// start (the estimated engine frame a host block past its start frame), and its peak falls to
        /// 0 once its release is over.
        /// </summary>
        [UnityTest, Category("P4M5")]
        public IEnumerator ShowsALiveNoteWithinTwoFramesAndItsPeakFallsAfterRelease()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, state) = Create();
            yield return LiveSynth.WaitRealtime(0.3f);

            long start = synth.FrameAfter(0);
            int id = synth.NoteOnAt(57f, 0.7f, start);
            int frame = 0, rendered = -1, visible = -1;
            VoiceState first = default;
            while (frame < 600 && (rendered < 0 || visible < 0))
            {
                yield return null;
                frame++;
                if (rendered < 0 && state.EngineFrame >= start + 256) rendered = frame;
                if (visible < 0 && state.TryGetVoice(id, out first)) visible = frame;
            }
            yield return LiveSynth.WaitRealtime(0.4f);
            state.TryGetVoice(id, out VoiceState sustained);
            synth.NoteOff(id);
            yield return LiveSynth.WaitRealtime(0.5f);
            bool stillThere = state.TryGetVoice(id, out _);
            float largestPeak = 0f;
            for (int f = 0; f < 10; f++)
            {
                yield return null;
                foreach (VoiceState v in state.Voices) largestPeak = Math.Max(largestPeak, v.outputPeak);
            }
            int snapshots = state.Snapshots;
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P4 M5 state: start frame {start}, rendered at frame {rendered}, visible at {visible}; sustained: pitch {sustained.pitch:F3} sounding {sustained.soundingPitch:F3} cutoff {sustained.cutoffHz:F1} pan {sustained.pan:F3} velocity {sustained.velocity:F3} level {sustained.level:F4} peak {sustained.outputPeak:F4} start {sustained.startFrame}; after release: present {stillThere}, largest peak {largestPeak}; snapshots {snapshots}"));
            Assert.That(visible, Is.GreaterThan(0), "the note was shown");
            Assert.That(rendered, Is.GreaterThan(0), "the engine frame passed the note's start");
            Assert.That(visible, Is.LessThanOrEqualTo(rendered + 2), "shown within two frames of its start being rendered");
            Assert.That(first.startFrame, Is.EqualTo(start));
            Assert.That(sustained.voiceId, Is.EqualTo(id));
            Assert.That(sustained.pitch, Is.EqualTo(57f).Within(1e-4f));
            Assert.That(sustained.soundingPitch, Is.EqualTo(57f).Within(1e-4f));
            Assert.That(sustained.cutoffHz, Is.EqualTo(20000f).Within(1f));
            Assert.That(sustained.pan, Is.EqualTo(0f));
            Assert.That(sustained.velocity, Is.EqualTo(0.7f));
            Assert.That(sustained.startFrame, Is.EqualTo(start));
            Assert.That(sustained.level, Is.EqualTo(0.56f).Within(1e-3f), "sustain 0.8 at velocity 0.7");
            Assert.That(sustained.outputPeak, Is.EqualTo(0.56f).Within(0.01f), "a sine at the level's amplitude");
            Assert.That(stillThere, Is.False, "the note ended 0.5 s after a 0.1 s release");
            Assert.That(largestPeak, Is.EqualTo(0f), "no slot has a peak after the release");
        }

        /// <summary>
        /// The voice events <see cref="SynthState"/> raises over the sequence (6 s, direct path) equal,
        /// in order and none lost, those of the recorded events rendered offline with the instance's
        /// initial values, over the frames both cover (phase 4, M6).
        /// </summary>
        [UnityTest, Category("P4M6")]
        public IEnumerator VoiceEventsLiveEqualOffline()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            SynthState state = null;
            var (listener, synth, sequence) = LiveSynth.Create(true, s =>
            {
                s.recordEvents = true;
                state = s.gameObject.AddComponent<SynthState>();
            });
            var live = new List<VoiceEvent>();
            void Add(VoiceEvent e) => live.Add(e);
            state.VoiceStarted += Add;
            state.VoiceReleased += Add;
            state.VoiceEnded += Add;
            state.VoiceStolen += Add;
            yield return LiveSynth.WaitRealtime(6f);

            long covered = state.BlockFrame;
            long lost = state.EventsLost;
            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            var events = new List<SynthEvent>(synth.RecordedEvents);
            int sampleRate = query.sampleRate;
            long late = query.latest.eventsLate, dropped = query.latest.voiceEventsDropped;
            sequence.enabled = false;
            // The offline render needs the instance's initial values, so it is made before the component goes.
            List<VoiceEvent> offline = OfflineVoiceEvents(synth, events, (int)covered, sampleRate);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            // The live list may already hold events of the block after the one read last; compare what both cover.
            long limit = covered - 256;
            List<string> a = live.Where(e => e.frame < limit).Select(e => e.ToString()).ToList();
            List<string> b = offline.Where(e => e.frame < limit).Select(e => e.ToString()).ToList();
            int first = Enumerable.Range(0, Math.Min(a.Count, b.Count)).FirstOrDefault(i => a[i] != b[i]);
            Debug.Log(Inv($"P4 M6 live events: {live.Count} raised ({a.Count} before frame {limit}), offline {b.Count}; kinds {string.Join(", ", live.GroupBy(e => e.kind).Select(g => g.Key + " " + g.Count()))}; lost {lost}, engine dropped {dropped}, late {late}; first events: {string.Join(" | ", a.Take(4))}"));
            Assert.That(late, Is.Zero, "late events would make live differ from offline");
            Assert.That(lost, Is.Zero, "events lost");
            Assert.That(dropped, Is.Zero, "events dropped by the engine");
            Assert.That(a.Count, Is.GreaterThan(20));
            Assert.That(a, Is.EqualTo(b), a.Count > first && b.Count > first ? $"first difference at {first}: live {a[first]}, offline {b[first]}" : "lengths differ");
        }

        /// <summary>
        /// Band energies live (phase 4, M7): not measured while <see cref="SynthState.bands"/> is off
        /// (the block number stays), measured while on (it advances, a 1 kHz sine puts the fifth band
        /// on top), and stopped again; the block cost with and without the meter, from the capture.
        /// </summary>
        [UnityTest, Category("P4M7")]
        public IEnumerator BandsOnlyWhileAskedAndA1kHzSineTopsTheFifthBand()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            SynthState state = null;
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.initialPatch.Set(SubtractiveParam.Osc1Shape, (float)OscillatorShape.Sine);
                s.initialPatch.Set(SubtractiveParam.CutoffHz, 20000f);
                s.captureBlocks = 4096;
                state = s.gameObject.AddComponent<SynthState>();
            });
            var values = new float[BandEnergyMeter.Bands];
            yield return LiveSynth.WaitRealtime(0.3f);
            synth.NoteOn(69f + 12f * Mathf.Log(1000f / 440f, 2f), 1f);
            yield return LiveSynth.WaitRealtime(1.5f);
            bool measuredWhileOff = synth.ReadBands(values, out long offBlock);
            int offCount = state.Bands.Count;
            long switchOn = synth.EstimatedEngineFrame;

            state.bands = true;
            yield return LiveSynth.WaitRealtime(0.5f);
            long firstOnBlock = state.BandsBlock;
            yield return LiveSynth.WaitRealtime(1.5f);
            long lastOnBlock = state.BandsBlock;
            var bands = new float[BandEnergyMeter.Bands];
            for (int b = 0; b < bands.Length; b++) bands[b] = state.Bands[b];
            var db = new float[BandEnergyMeter.Bands];
            for (int b = 0; b < db.Length; b++) db[b] = state.BandDb(b);
            long switchOff = synth.EstimatedEngineFrame;
            int requestsOn = synth.BandRequests;

            state.bands = false;
            yield return LiveSynth.WaitRealtime(0.3f);
            synth.ReadBands(values, out long stoppedA);
            yield return LiveSynth.WaitRealtime(0.5f);
            synth.ReadBands(values, out long stoppedB);
            int requestsOff = synth.BandRequests;
            int emptyAfter = state.Bands.Count;
            Assert.That(synth.TryQuery(out SynthQuery query), Is.True);
            SynthBlockRecord[] blocks = LiveSynth.ReadBlocks(query);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            int lead = query.sampleRate; // a second after each switch for the request to arrive
            List<double> Durations(Func<SynthBlockRecord, bool> select) =>
                blocks.Where(select).Select(r => LiveSynth.TicksToMicroseconds(r.endTicks - r.startTicks)).OrderBy(x => x).ToList();
            List<double> off = Durations(r => r.engineFrame < switchOn && r.engineFrame > switchOn - 2L * lead);
            List<double> on = Durations(r => r.engineFrame > switchOn + lead / 2 && r.engineFrame < switchOff);
            double blockMicros = query.bufferFrameCount * 1e6 / query.sampleRate;
            string Row(List<double> d) => d.Count == 0 ? "none" : Inv($"{d.Count} blocks, median {LiveSynth.Percentile(d, 50):F1} us, p99 {LiveSynth.Percentile(d, 99):F1} us");
            int top = Array.IndexOf(db, db.Max());
            Debug.Log(Inv($"P4 M7 bands live: off: measured {measuredWhileOff} block {offBlock}, {offCount} values; on: blocks {firstOnBlock} to {lastOnBlock}, dB {string.Join(" ", db.Select(x => x.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)))}, top band {top}; off again: block {stoppedA} then {stoppedB}, {emptyAfter} values; requests {requestsOn} then {requestsOff}; block cost off {Row(off)}, on {Row(on)}, a block is {blockMicros:F0} us"));
            Assert.That(measuredWhileOff, Is.False, "nothing measured before it was asked");
            Assert.That(offBlock, Is.EqualTo(-1L));
            Assert.That(offCount, Is.Zero);
            Assert.That(firstOnBlock, Is.GreaterThanOrEqualTo(0L));
            Assert.That(lastOnBlock, Is.GreaterThan(firstOnBlock + 100), "the block number advances while asked");
            Assert.That(top, Is.EqualTo(4), "the 1 kHz band is on top");
            // Sustain 0.8 under the default master gain of -12 dB.
            float amplitude = 0.8f * Mathf.Pow(10f, -12f / 20f);
            Assert.That(db[4], Is.EqualTo(10f * Mathf.Log10(amplitude * amplitude / 2f)).Within(1.0f), "a sine at the sustain level 0.8, master -12 dB");
            Assert.That(requestsOn, Is.EqualTo(1));
            Assert.That(requestsOff, Is.Zero);
            Assert.That(stoppedB, Is.EqualTo(stoppedA), "the block number stops once released");
            Assert.That(emptyAfter, Is.Zero);
        }

        /// <summary>The voice events of the recorded events rendered offline with the instance's initial values and seed.</summary>
        static List<VoiceEvent> OfflineVoiceEvents(SubtractiveSynthGenerator synth, List<SynthEvent> events, int frames, int sampleRate)
        {
            var list = new List<VoiceEvent>();
            SubtractiveSynth* o = SubtractiveSynth.Create(sampleRate, synth.seed);
            o->limiterOn = true;
            try
            {
                for (int p = 0; p < SubtractiveParameters.Count; p++) o->Initialise((SubtractiveParam)p, synth.InitialValues[p]);
                var l = new float[frames];
                var r = new float[frames];
                fixed (float* pl = l)
                fixed (float* pr = r)
                    OfflineRenderer.RenderStereo(o, events.Where(e => e.time < frames).ToList(), pl, pr, frames, 256, list);
            }
            finally { SubtractiveSynth.Destroy(o); }
            return list;
        }

        /// <summary>
        /// <see cref="SynthState.Refresh"/> (its <c>Update</c>) and the reads allocate nothing: 100 frames
        /// with a note sounding, then bursts of 1000 refreshes and reads in one frame. The counter counts
        /// every thread, and the Editor allocates on its own now and then; one small object per call
        /// would show 24 KB in a burst. The smallest of three bursts.
        /// </summary>
        [UnityTest, Category("P4M5")]
        public IEnumerator UpdateAllocatesNothing()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, state) = Create();
            yield return LiveSynth.WaitRealtime(0.3f);
            int id = synth.NoteOn(60f, 1f);
            yield return LiveSynth.WaitRealtime(0.1f);

            var perFrame = new List<long>();
            double sink = 0;
            for (int f = 0; f < 100; f++)
            {
                using (ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1))
                {
                    long before = recorder.CurrentValue;
                    state.Refresh();
                    if (state.TryGetVoice(id, out VoiceState v)) sink += state.SecondsSince(v.startFrame) + state.Voices[0].level;
                    perFrame.Add(recorder.CurrentValue - before);
                }
                yield return null;
            }
            long burst = long.MaxValue;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                using (ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1))
                {
                    long before = recorder.CurrentValue;
                    for (int i = 0; i < 1000; i++)
                    {
                        state.Refresh();
                        if (state.TryGetVoice(id, out VoiceState v)) sink += state.SecondsSince(v.startFrame);
                    }
                    burst = Math.Min(burst, recorder.CurrentValue - before);
                }
                yield return null;
            }
            bool shown = state.TryGetVoice(id, out _);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            long total = 0, allocating = 0;
            foreach (long b in perFrame) { total += b; if (b > 0) allocating++; }
            Debug.Log(Inv($"P4 M5 allocation: 100 frames {total} bytes ({allocating} frames with any), burst of 1000 refreshes {burst} bytes, sink {sink:F1}"));
            Assert.That(shown, Is.True);
            Assert.That(burst, Is.LessThan(1000), $"{burst} bytes for 1000 refreshes in one frame");
        }
    }
}
