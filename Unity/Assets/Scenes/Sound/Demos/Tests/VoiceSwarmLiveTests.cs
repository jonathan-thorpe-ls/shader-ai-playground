// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan M4: the generator's streams, live).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.Unity;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Demos.Tests
{
    /// <summary>
    /// The generator's streams live (phase 4, M4): six swarm voices streamed from <c>Update</c>
    /// equal their offline render; ramps, global streams, allocation, and offsets across a reset.
    /// Run with the machine unlocked (plan §3, rule 5).
    /// </summary>
    public class VoiceSwarmLiveTests
    {
        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        /// <summary>Starts the six swarm voices at one <c>StreamFrame</c> and streams their four offsets every frame.</summary>
        public sealed class SwarmStreamer : MonoBehaviour
        {
            public SubtractiveSynthGenerator synth;
            public int[] ids;
            public long firstFrame = -1;
            public int sampleRate;
            public readonly List<long> streamFrames = new List<long>(1024);
            /// <summary>Frames where <c>StreamFrame</c> read at the end of the sends differed from the start.</summary>
            public int changedWithinFrame;
            /// <summary>Extra streams per frame (other destinations), for the allocation measure; 0 by default.</summary>
            public bool all64;

            void Update()
            {
                long frame = synth.StreamFrame;
                if (frame < 0) return;
                if (ids == null)
                {
                    sampleRate = synth.SampleRate;
                    firstFrame = frame;
                    ids = new int[VoiceSwarmTrajectory.Voices];
                    for (int v = 0; v < ids.Length; v++) ids[v] = synth.NoteOnAt(VoiceSwarmTrajectory.BaseNote(v), 0.8f, frame);
                }
                Send(frame);
                if (synth.StreamFrame != frame) changedWithinFrame++;
                streamFrames.Add(frame);
            }

            public void Send(long frame)
            {
                double t = (frame - firstFrame) / (double)sampleRate;
                for (int v = 0; v < ids.Length; v++)
                {
                    SwarmOffsets o = VoiceSwarmTrajectory.Offsets(v, t);
                    for (int k = 0; k < VoiceSwarmTrajectory.Destinations.Length; k++)
                        synth.StreamVoiceParameter(ids[v], VoiceSwarmTrajectory.Destinations[k], VoiceSwarmTrajectory.Value(o, k));
                    if (!all64) continue;
                    // Six more destinations per voice and four global streams: 64 calls a frame.
                    synth.StreamVoiceParameter(ids[v], ModDestination.Osc2Pitch, 0f);
                    synth.StreamVoiceParameter(ids[v], ModDestination.PulseWidth, 0f);
                    synth.StreamVoiceParameter(ids[v], ModDestination.Osc1Level, 0f);
                    synth.StreamVoiceParameter(ids[v], ModDestination.Osc2Level, 0f);
                    synth.StreamVoiceParameter(ids[v], ModDestination.NoiseLevel, 0f);
                    synth.StreamVoiceParameter(ids[v], ModDestination.Resonance, 0f);
                }
                if (!all64) return;
                synth.StreamParameter(SubtractiveParam.Macro1, 0.5f);
                synth.StreamParameter(SubtractiveParam.Macro2, 0.5f);
                synth.StreamParameter(SubtractiveParam.Macro3, 0.5f);
                synth.StreamParameter(SubtractiveParam.Macro4, 0.5f);
            }
        }

        static void SwarmPatch(SubtractiveSynthGenerator s)
        {
            s.initialPatch.Set(SubtractiveParam.AmpAttack, 0f);
            s.initialPatch.Set(SubtractiveParam.AmpSustain, 1f);
            s.initialPatch.Set(SubtractiveParam.AmpDecay, 0f);
            s.initialPatch.Set(SubtractiveParam.Osc1Shape, (float)Dsp.OscillatorShape.Saw);
            s.initialPatch.Set(SubtractiveParam.Osc2Shape, (float)Dsp.OscillatorShape.Pulse);
            s.initialPatch.Set(SubtractiveParam.Osc2Level, 0.4f);
            s.initialPatch.Set(SubtractiveParam.CutoffHz, 1500f);
            s.initialPatch.Set(SubtractiveParam.Resonance, 0.3f);
            s.initialPatch.Set(SubtractiveParam.MasterGainDb, -18f);
        }

        static int FirstDifference(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return i;
            return -1;
        }

        /// <summary>
        /// The first criterion live: six voices, four offsets each, streamed from <c>Update</c> for
        /// five seconds; the recorded events rendered offline equal the live capture on both
        /// channels; nothing late, dropped or refused; <c>StreamFrame</c> constant within a frame
        /// and never going back; each stream's ramps the differences of successive stream frames.
        /// Then 64 stream calls a frame for 100 frames allocate no managed memory.
        /// </summary>
        [UnityTest, Category("P4M4"), Timeout(300000)]
        public IEnumerator SixVoicesStreamedLiveEqualOffline()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.captureFrames = 48000 * 7;
                s.captureBlocks = 4096;
                s.recordEvents = true;
                // Streams are sent "now" (at StreamFrame), with the margin of any event sent now: a
                // windowed Editor made one frame late once in this test (24 events). This test is about
                // equality, not the margin, so it doubles the margin as phase 3's expression test does.
                s.latencyFrames *= 2;
                s.directLatencyFrames *= 2;
                SwarmPatch(s);
            });
            yield return LiveSynth.WaitRealtime(0.5f);
            var streamer = synth.gameObject.AddComponent<SwarmStreamer>();
            streamer.synth = synth;
            yield return LiveSynth.WaitRealtime(5f);
            streamer.enabled = false;
            yield return LiveSynth.WaitRealtime(0.2f);

            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(synth.RecordedEvents);
            int sampleRate = query.sampleRate;
            long late = query.latest.eventsLate, dropped = query.latest.eventsDropped, unmatched = query.latest.voiceEventsUnmatched;
            SynthRingCounters ring = synth.ReadRingCounters(SynthDirectLink.MainRing);
            long refused = ring.full + ring.noInstance + query.pipeRefusals;
            var (left, right) = SynthHostTests.RenderOfflineStereo(synth, events.Where(e => e.time < liveLeft.Length).ToList(), liveLeft.Length, sampleRate);

            // Allocation: 64 stream calls a frame, measured within each of 100 frames. The test's own
            // record of events (a growing list) is turned off: it is not part of the API.
            synth.recordEvents = false;
            streamer.all64 = true;
            for (int warm = 0; warm < 5; warm++)
            {
                streamer.Send(synth.StreamFrame);
                yield return null;
            }
            var perFrame = new List<long>(100);
            var sendMicroseconds = new List<double>(100);
            var watch = new System.Diagnostics.Stopwatch();
            for (int f = 0; f < 100; f++)
            {
                long frame = synth.StreamFrame;
                using (ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1))
                {
                    long start = recorder.CurrentValue;
                    watch.Restart();
                    streamer.Send(frame);
                    watch.Stop();
                    perFrame.Add(recorder.CurrentValue - start);
                }
                sendMicroseconds.Add(watch.Elapsed.TotalMilliseconds * 1000.0);
                yield return null;
            }
            // A burst in one frame: 20 x 64 stream calls. The counter counts every thread, and the Editor
            // allocates on its own now and then (hundreds of bytes); a call that allocated even one small
            // object (24 bytes) would show 30 KB here. The smallest of three frames.
            long burst = long.MaxValue;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                long frame = synth.StreamFrame;
                using (ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1))
                {
                    long start = recorder.CurrentValue;
                    for (int i = 0; i < 20; i++) streamer.Send(frame);
                    burst = Math.Min(burst, recorder.CurrentValue - start);
                }
                yield return null;
            }
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            List<long> frames = streamer.streamFrames;
            int backwards = 0;
            for (int i = 1; i < frames.Count; i++) if (frames[i] < frames[i - 1]) backwards++;
            // Each stream's ramps against the differences of its successive frames.
            int rampChecks = 0, rampErrors = 0, firstRampErrors = 0;
            foreach (var stream in events.Where(e => e.kind == SynthEventKind.VoiceParameter).GroupBy(e => (e.voiceId, e.parameter)))
            {
                List<SynthEvent> s = stream.ToList();
                if (s[0].value1 != 0f) firstRampErrors++;
                for (int i = 1; i < s.Count; i++)
                {
                    long expected = Math.Max(32, Math.Min(2400, s[i].time - s[i - 1].time));
                    if ((long)s[i].value1 != expected) rampErrors++;
                    rampChecks++;
                }
            }
            var sends = sendMicroseconds.OrderBy(x => x).ToList();
            long allocated = perFrame.Sum(), framesAllocating = perFrame.Count(b => b > 0);
            Debug.Log(Inv($"P4 swarm live: {liveLeft.Length} frames, {events.Count} events, {frames.Count} streamed frames, late {late}, dropped {dropped}, refused {refused}, unmatched {unmatched}; first difference left {firstLeft}, right {firstRight}; StreamFrame changed within a frame {streamer.changedWithinFrame}, went back {backwards}; ramps checked {rampChecks}, wrong {rampErrors}, first sends not 0: {firstRampErrors}; 64 stream calls a frame: {allocated} bytes over 100 frames ({framesAllocating} frames allocating), median {sends[50]:F1} us, longest {sends[99]:F1} us; 1280 calls in one frame: {burst} bytes"));
            Assert.That(late, Is.EqualTo(0), "late");
            Assert.That(dropped, Is.EqualTo(0), "dropped");
            Assert.That(refused, Is.EqualTo(0), "refused");
            Assert.That(frames.Count, Is.GreaterThan(200));
            Assert.That(Sonosthesia.Sound.Tests.SignalAnalysis.Rms(liveLeft), Is.GreaterThan(0.005));
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
            Assert.That(streamer.changedWithinFrame, Is.EqualTo(0));
            Assert.That(backwards, Is.EqualTo(0));
            Assert.That(rampChecks, Is.GreaterThan(1000));
            Assert.That(rampErrors, Is.EqualTo(0));
            Assert.That(firstRampErrors, Is.EqualTo(0), "a stream's first send with its note-on ramps over 0");
            // Less than a byte a call: no call allocates (see the burst above).
            Assert.That(burst, Is.LessThan(20 * 64), $"{burst} bytes for 1280 stream calls in one frame");
        }

        /// <summary>
        /// A stream's first send without its note-on ramps over 10 ms; a pause caps the ramp at
        /// 50 ms; <c>StreamParameter</c> writes the patch and raises <c>ParameterChanged</c> as
        /// <c>SetParameter</c> does, and sends a ramp event; <c>SetVoiceParameter</c> ramps over 10 ms.
        /// </summary>
        [UnityTest, Category("P4M4"), Timeout(120000)]
        public IEnumerator StreamRampsAndGlobalStreams()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, s => s.recordEvents = true);
            yield return LiveSynth.WaitRealtime(0.5f);
            var changes = new List<(SubtractiveParam p, float v)>();
            synth.ParameterChanged += (p, v) => changes.Add((p, v));
            int id = synth.NoteOn(60f, 0.5f);
            yield return null;
            synth.StreamVoiceParameter(id, ModDestination.Cutoff, 1f);
            yield return null;
            synth.StreamVoiceParameter(id, ModDestination.Cutoff, 0.5f);
            for (int k = 0; k < 10; k++) yield return null;
            synth.StreamVoiceParameter(id, ModDestination.Cutoff, 0f);
            synth.SetVoiceParameter(id, ModDestination.Pan, 0.5f);
            synth.StreamParameter(SubtractiveParam.CutoffHz, 2345f);
            yield return null;
            synth.StreamParameter(SubtractiveParam.CutoffHz, 2000f);
            bool remembered = synth.TryGetVoiceOffset(id, ModDestination.Pan, out float pan);
            float patchCutoff = synth.initialPatch.Resolve()[(int)SubtractiveParam.CutoffHz];
            var events = new List<SynthEvent>(synth.RecordedEvents);
            int sampleRate = synth.SampleRate;
            synth.AllNotesOff();
            int afterAllOff = synth.StreamedNoteCount;
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            var cutoff = events.Where(e => e.kind == SynthEventKind.VoiceParameter && e.parameter == (int)ModDestination.Cutoff).ToList();
            var panEvent = events.Single(e => e.kind == SynthEventKind.VoiceParameter && e.parameter == (int)ModDestination.Pan);
            var ramps = events.Where(e => e.kind == SynthEventKind.RampParameter).ToList();
            Debug.Log(Inv($"P4 stream ramps: cutoff stream ramps {string.Join(", ", cutoff.Select(e => e.value1))} at frames {string.Join(", ", cutoff.Select(e => e.time))}; SetVoiceParameter ramp {panEvent.value1}; global ramps {string.Join(", ", ramps.Select(e => e.value1))}"));
            Assert.That(cutoff.Count, Is.EqualTo(3));
            Assert.That(cutoff[0].value1, Is.EqualTo(0.01f * sampleRate), "first send, the note started in an earlier frame: 10 ms");
            Assert.That(cutoff[1].value1, Is.EqualTo(Math.Max(32, Math.Min(2400, cutoff[1].time - cutoff[0].time))));
            Assert.That(cutoff[2].value1, Is.EqualTo(0.05f * sampleRate), "after a pause of ten frames: 50 ms");
            Assert.That(panEvent.value1, Is.EqualTo(0.01f * sampleRate), "SetVoiceParameter: 10 ms");
            Assert.That(remembered && pan == 0.5f, Is.True, "the generator remembers the note's offset");
            Assert.That(ramps.Count, Is.EqualTo(2));
            Assert.That(ramps[0].value0, Is.EqualTo(2345f));
            Assert.That(ramps[0].value1, Is.EqualTo(0.01f * sampleRate), "a global stream's first send: 10 ms");
            Assert.That(ramps[1].value1, Is.EqualTo(Math.Max(32, Math.Min(2400, ramps[1].time - ramps[0].time))));
            Assert.That(changes.Count(c => c.p == SubtractiveParam.CutoffHz), Is.EqualTo(2), "ParameterChanged once per stream call");
            Assert.That(patchCutoff, Is.EqualTo(2000f), "the patch follows the stream");
            Assert.That(afterAllOff, Is.EqualTo(0), "all notes off forgets the streams");
        }

        /// <summary>After a forced audio configuration reset, held notes come back with their offsets, in force from their first sample (ramp 0).</summary>
        [UnityTest, Category("P4M4"), Timeout(120000)]
        public IEnumerator HeldNotesComeBackWithTheirOffsetsAfterAReset()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, s => s.recordEvents = true);
            yield return LiveSynth.WaitRealtime(0.5f);
            int a = synth.NoteOn(57f, 0.6f), b = synth.NoteOn(64f, 0.6f);
            yield return null;
            synth.StreamVoiceParameter(a, ModDestination.Cutoff, -1.5f);
            synth.StreamVoiceParameter(a, ModDestination.Pan, 0.7f);
            synth.SetVoiceParameter(b, ModDestination.Pitch, 3f);
            yield return LiveSynth.WaitRealtime(0.3f);
            long restartedBefore = synth.RestartedNotes;
            AudioSettings.Reset(AudioSettings.GetConfiguration());
            float start = Time.realtimeSinceStartup;
            while (synth.RestartedNotes < restartedBefore + 2 && Time.realtimeSinceStartup - start < 5f) yield return null;
            yield return LiveSynth.WaitRealtime(0.3f);
            long restarted = synth.RestartedNotes - restartedBefore;
            var sent = new List<SynthEvent>(synth.RecordedEvents);
            synth.AllNotesOff();
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            SynthEvent noteA = sent.First(e => e.kind == SynthEventKind.NoteOn && e.voiceId == a);
            var offsets = sent.Where(e => e.kind == SynthEventKind.VoiceParameter).ToList();
            Debug.Log(Inv($"P4 reset: restarted {restarted}; offsets sent after the reset: {string.Join("; ", offsets.Select(e => Inv($"id {e.voiceId} {(ModDestination)e.parameter} {e.value0} ramp {e.value1} at {e.time}")))}"));
            Assert.That(restarted, Is.EqualTo(2));
            void Expect(int id, ModDestination d, float value)
            {
                SynthEvent note = sent.First(e => e.kind == SynthEventKind.NoteOn && e.voiceId == id);
                SynthEvent o = offsets.Single(e => e.voiceId == id && e.parameter == (int)d);
                Assert.That(o.value0, Is.EqualTo(value), $"{id} {d}");
                Assert.That(o.value1, Is.EqualTo(0f), $"{id} {d}: ramp 0");
                Assert.That(o.time, Is.EqualTo(note.time), $"{id} {d}: at the note-on's frame");
                Assert.That(sent.IndexOf(o), Is.GreaterThan(sent.IndexOf(note)), $"{id} {d}: after the note-on");
            }
            Expect(a, ModDestination.Cutoff, -1.5f);
            Expect(a, ModDestination.Pan, 0.7f);
            Expect(b, ModDestination.Pitch, 3f);
            Assert.That(noteA.time, Is.GreaterThanOrEqualTo(0));
        }
    }
}
