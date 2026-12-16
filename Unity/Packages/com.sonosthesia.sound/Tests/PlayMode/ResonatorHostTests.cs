// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13).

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
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// The scraped resonator on its live host, <see cref="ResonatorGenerator"/> (phase 4 plan §5.6,
    /// M13): live equals offline, <see cref="ResonatorState"/> against the offline event list, no
    /// allocation on the audio thread, the safety stage and the limiter, the block cost. Live
    /// tests enter Play Mode themselves; run them with the machine unlocked.
    /// </summary>
    public unsafe class ResonatorHostTests
    {
        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        static (GameObject listener, ResonatorGenerator resonator, ResonatorState state) Create(Action<ResonatorGenerator> configure = null)
        {
            var listener = new GameObject("Listener", typeof(AudioListener));
            var go = new GameObject("Resonator");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var resonator = go.AddComponent<ResonatorGenerator>();
            var state = go.AddComponent<ResonatorState>();
            configure?.Invoke(resonator);
            go.SetActive(true);
            return (listener, resonator, state);
        }

        static void Destroy(GameObject listener, ResonatorGenerator resonator)
        {
            if (resonator != null) Object.Destroy(resonator.gameObject);
            if (listener != null) Object.Destroy(listener);
        }

        /// <summary>The recorded events rendered offline with the instance's initial values and its limiter, clamped as the safety stage does.</summary>
        public static (float[] left, float[] right) RenderOffline(ResonatorGenerator resonator, IReadOnlyList<SynthEvent> events, int frames,
            int sampleRate, List<VoiceEvent> voiceEvents = null)
        {
            ScrapedResonator* offline = ScrapedResonator.Create(sampleRate, resonator.seed);
            offline->limiterOn = true;
            try
            {
                for (int p = 0; p < ResonatorParameters.Count; p++) offline->Initialise((ResonatorParam)p, resonator.InitialValues[p]);
                var left = new float[frames];
                var right = new float[frames];
                fixed (float* l = left)
                fixed (float* r = right)
                    OfflineRenderer.RenderStereo(offline, events, l, r, frames, 256, voiceEvents);
                for (int i = 0; i < frames; i++)
                {
                    left[i] = Math.Max(-1f, Math.Min(1f, left[i]));
                    right[i] = Math.Max(-1f, Math.Min(1f, right[i]));
                }
                return (left, right);
            }
            finally { ScrapedResonator.Destroy(offline); }
        }

        static int FirstDifference(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return i;
            return -1;
        }

        static void Capture(ResonatorGenerator r, float seconds)
        {
            r.captureFrames = (int)(48000 * seconds);
            r.captureBlocks = 4096;
            r.captureMargins = 4096;
            r.recordEvents = true;
            // Streams are sent "now" from the main thread; a margin as the synth's stream tests take.
            r.latencyFrames *= 2;
            r.directLatencyFrames *= 2;
        }

        /// <summary>
        /// Two contacts streamed every frame (speed, position, pressure), four strikes, a stream of
        /// a body parameter: the live output equals the offline render of the recorded events on
        /// both channels, and <see cref="ResonatorState"/> raised the contacts' starts and the
        /// strikes at the frames of the offline event list, and showed the contacts and the modes.
        /// </summary>
        [UnityTest, Category("P4M13")]
        public IEnumerator LiveContactsStreamsAndStrikesEqualOffline([Values] SynthInputPath path)
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, resonator, state) = Create(r =>
            {
                Capture(r, 8f);
                r.inputPath = path;
            });
            var started = new List<(long frame, int id)>();
            var struck = new List<long>();
            state.ContactStarted += e => started.Add((e.frame, e.voiceId));
            state.Struck += e => struck.Add(e.frame);

            float[] strikeTimes = { 1.0f, 2.0f, 2.7f, 4.2f };
            bool[] strikeSent = new bool[strikeTimes.Length];
            int c1 = -1, c2 = -1;
            bool off1 = false, off2 = false;
            int maxTouching = 0, modeCount = 0;
            float loudestMode = 0f;
            bool contactSeen = false;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 6f)
            {
                yield return null;
                float t = Time.realtimeSinceStartup - start;
                if (c1 < 0 && t >= 0.3f) c1 = resonator.ContactOn(0.3f, 0.7f);
                if (c2 < 0 && t >= 1.5f) c2 = resonator.ContactOn(0.7f, 0.5f);
                if (c1 >= 0 && !off1)
                {
                    resonator.StreamContact(c1, ContactParam.Speed, 0.5f + 0.3f * Mathf.Sin(2f * t));
                    resonator.StreamContact(c1, ContactParam.Position, 0.3f + 0.15f * Mathf.Sin(1.3f * t));
                }
                if (c2 >= 0 && !off2)
                {
                    resonator.StreamContact(c2, ContactParam.Speed, 0.4f);
                    resonator.StreamContact(c2, ContactParam.Pressure, 0.5f + 0.4f * Mathf.Sin(3f * t));
                }
                for (int k = 0; k < strikeTimes.Length; k++)
                {
                    if (strikeSent[k] || t < strikeTimes[k]) continue;
                    strikeSent[k] = true;
                    resonator.Strike(0.15f + 0.2f * k, 0.4f + 0.15f * k);
                }
                if (t >= 2.5f) resonator.StreamParameter(ResonatorParam.Brightness, 0.6f * Mathf.Sin(t));
                if (!off1 && t >= 3.5f) { resonator.ContactOff(c1); off1 = true; }
                if (!off2 && t >= 4.5f) { resonator.ContactOff(c2); off2 = true; }
                if (t >= 2f && t < 3f)
                {
                    maxTouching = Math.Max(maxTouching, state.TouchingCount);
                    modeCount = Math.Max(modeCount, state.ModeCount);
                    for (int m = 0; m < state.ModeCount; m++) loudestMode = Math.Max(loudestMode, state.ModeLevels[m]);
                    contactSeen |= state.TryGetContact(c1, out ContactState cs) && cs.touching;
                }
            }

            Assert.That(resonator.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            Assert.That(resonator.DirectActive, Is.EqualTo(path == SynthInputPath.Direct));
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(resonator.RecordedEvents);
            int sampleRate = query.sampleRate;
            long late = query.latest.eventsLate;
            int initialModes = (int)resonator.InitialValues[(int)ResonatorParam.Modes];
            var offlineEvents = new List<VoiceEvent>();
            var (left, right) = RenderOffline(resonator, events.Where(e => e.time < liveLeft.Length).ToList(), liveLeft.Length, sampleRate, offlineEvents);
            Destroy(listener, resonator);
            yield return new ExitPlayMode();

            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            // The last blocks' events may not have been read by the state yet.
            long horizon = liveLeft.Length - 4096;
            List<long> offlineStarts = offlineEvents.Where(e => e.kind == VoiceEventKind.Started && e.frame < horizon).Select(e => e.frame).ToList();
            List<long> offlineStrikes = offlineEvents.Where(e => e.kind == VoiceEventKind.Struck && e.frame < horizon).Select(e => e.frame).ToList();
            List<long> liveStarts = started.Where(s => s.frame < horizon).Select(s => s.frame).ToList();
            List<long> liveStrikes = struck.Where(f => f < horizon).ToList();
            int streams = events.Count(e => e.kind == SynthEventKind.VoiceParameter && e.time < liveLeft.Length);
            Debug.Log(Inv($"P4M13 resonator live against offline ({path}): {liveLeft.Length} frames, {events.Count} events ({streams} contact streams), late {late}; ") +
                      Inv($"first difference left {firstLeft}, right {firstRight}; starts live [{string.Join(",", liveStarts)}] offline [{string.Join(",", offlineStarts)}]; ") +
                      Inv($"strikes live [{string.Join(",", liveStrikes)}] offline [{string.Join(",", offlineStrikes)}]; touching at most {maxTouching}, modes {modeCount}, loudest mode {loudestMode:F4}"));
            Assert.That(late, Is.EqualTo(0), "events arrived after their time");
            Assert.That(streams, Is.GreaterThan(200));
            Assert.That(SignalAnalysis.Rms(liveLeft), Is.GreaterThan(1e-3));
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
            Assert.That(offlineStrikes.Count, Is.EqualTo(4));
            Assert.That(liveStarts, Is.EqualTo(offlineStarts), "contact starts");
            Assert.That(liveStrikes, Is.EqualTo(offlineStrikes), "strikes");
            Assert.That(maxTouching, Is.EqualTo(2));
            Assert.That(contactSeen, Is.True, "the first contact was shown touching");
            Assert.That(modeCount, Is.EqualTo(initialModes));
            Assert.That(loudestMode, Is.GreaterThan(0f));
        }

        /// <summary>A forced non-finite sample (a poisoned body) is caught by the safety stage: the engine resets and plays on.</summary>
        [UnityTest, Category("P4M13")]
        public IEnumerator NonFiniteSampleResetsTheResonator()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, resonator, _) = Create(r =>
            {
                r.captureFrames = 48000 * 4;
                r.PoisonNextInstance = true;
            });
            yield return LiveSynth.WaitRealtime(0.5f);
            resonator.Strike(0.3f, 0.8f);
            yield return LiveSynth.WaitRealtime(0.5f);
            Assert.That(resonator.TryQuery(out SynthQuery first), Is.True, "no generator instance");
            long resets = first.latest.nonFiniteResets;
            resonator.Strike(0.3f, 0.8f);
            yield return LiveSynth.WaitRealtime(1f);
            Assert.That(resonator.TryQuery(out SynthQuery q), Is.True);
            var (left, right) = LiveSynth.ReadStereo(q);
            long resetsAfter = q.latest.nonFiniteResets;
            Destroy(listener, resonator);
            yield return new ExitPlayMode();

            int nonFinite = left.Count(v => !float.IsFinite(v)) + right.Count(v => !float.IsFinite(v));
            float[] tail = left.Skip(Math.Max(0, left.Length - 24000)).ToArray();
            Debug.Log(Inv($"P4M13 safety stage: resets {resets} after the first strike, {resetsAfter} at the end; non-finite samples in the capture {nonFinite}; ") +
                      Inv($"RMS of the last 0.5 s {SignalAnalysis.Rms(tail):E3}"));
            Assert.That(resets, Is.GreaterThanOrEqualTo(1), "the safety stage did not reset the engine");
            Assert.That(resetsAfter, Is.EqualTo(resets), "it kept resetting after the first");
            Assert.That(nonFinite, Is.EqualTo(0));
            Assert.That(SignalAnalysis.Rms(tail), Is.GreaterThan(1e-4), "no sound after the reset");
        }

        /// <summary>
        /// The output limiter works on the resonator: four contacts at full pressure and speed and a
        /// strike every 50 ms on a long, undamped body at 0 dB (3.8 times full scale offline without
        /// the limiter) stay under −1 dBFS, nothing is clamped, and live equals offline.
        /// </summary>
        [UnityTest, Category("P4M13")]
        public IEnumerator LimiterHoldsALoudResonatorAndLiveEqualsOffline()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, resonator, _) = Create(r =>
            {
                Capture(r, 6f);
                r.initialPatch.Set(ResonatorParam.MasterGainDb, 0f);
                r.initialPatch.Set(ResonatorParam.DecaySeconds, 20f);
                r.initialPatch.Set(ResonatorParam.Damping, 0f);
                r.initialPatch.Set(ResonatorParam.Modes, 4f);
                r.initialPatch.Set(ResonatorParam.Width, 0f);
                r.initialPatch.Set(ResonatorParam.ReverbMix, 0f);
            });
            yield return LiveSynth.WaitRealtime(0.3f);
            var ids = new List<int>();
            for (int c = 0; c < 4; c++) ids.Add(resonator.ContactOn(0.1f * (c + 1), 1f));
            float start = Time.realtimeSinceStartup, lastStrike = -1f;
            while (Time.realtimeSinceStartup - start < 4f)
            {
                yield return null;
                float t = Time.realtimeSinceStartup - start;
                foreach (int id in ids) resonator.StreamContact(id, ContactParam.Speed, 1f);
                if (t - lastStrike >= 0.05f)
                {
                    lastStrike = t;
                    resonator.Strike(0.05f, 1f);
                }
            }
            Assert.That(resonator.TryQuery(out SynthQuery q), Is.True);
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(q);
            var events = new List<SynthEvent>(resonator.RecordedEvents);
            long late = q.latest.eventsLate, limited = q.latest.limitedFrames, clamped = q.latest.clampedSamples;
            var (left, right) = RenderOffline(resonator, events.Where(e => e.time < liveLeft.Length).ToList(), liveLeft.Length, q.sampleRate);
            Destroy(listener, resonator);
            yield return new ExitPlayMode();

            float peak = Math.Max(liveLeft.Max(Math.Abs), liveRight.Max(Math.Abs));
            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            Debug.Log(Inv($"P4M13 resonator limiter: {liveLeft.Length} frames, {events.Count} events, late {late}; limited frames {limited}, clamped {clamped}, peak {peak:F4}; ") +
                      Inv($"first difference left {firstLeft}, right {firstRight}"));
            Assert.That(late, Is.EqualTo(0));
            Assert.That(limited, Is.GreaterThan(0), "the limiter never worked");
            Assert.That(clamped, Is.EqualTo(0), "the clamp behind the limiter worked");
            Assert.That(peak, Is.LessThanOrEqualTo(0.8913f));
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
        }

        /// <summary>
        /// Ten seconds of four streamed contacts and strikes under the Profiler: no allocation on the
        /// thread that runs the resonator's <c>Process</c>; and the live block cost from the block
        /// records (Process start to end), logged and bounded at a quarter of a block's duration.
        /// </summary>
        [UnityTest, Category("P4M13"), Category("P4Cost")]
        public IEnumerator AudioThreadDoesNotAllocateAndTheBlockCostIsSmall()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, resonator, state) = Create(r =>
            {
                r.captureBlocks = 4096;
                r.initialPatch.Set(ResonatorParam.Modes, 32f);
                r.initialPatch.Set(ResonatorParam.ReverbMix, 0.3f);
            });
            state.bands = true;
            yield return LiveSynth.WaitRealtime(0.3f);
            var counter = new AllocationCounter("ResonatorRealtime");
            counter.Start();
            var ids = new List<int>();
            for (int c = 0; c < 4; c++) ids.Add(resonator.ContactOn(0.2f * (c + 1), 0.8f));
            float start = Time.realtimeSinceStartup, lastCollect = 0f, lastStrike = 0f;
            while (Time.realtimeSinceStartup - start < 10f)
            {
                yield return null;
                float t = Time.realtimeSinceStartup - start;
                for (int c = 0; c < ids.Count; c++)
                {
                    resonator.StreamContact(ids[c], ContactParam.Speed, 0.5f + 0.4f * Mathf.Sin(t + c));
                    resonator.StreamContact(ids[c], ContactParam.Position, 0.5f + 0.4f * Mathf.Sin(0.7f * t + c));
                }
                if (t - lastStrike > 0.4f)
                {
                    lastStrike = t;
                    resonator.Strike(Mathf.Repeat(t * 0.37f, 1f), 0.5f);
                }
                if (t - lastCollect > 2f)
                {
                    lastCollect = t;
                    counter.Collect();
                }
            }
            counter.Stop();
            Assert.That(resonator.TryQuery(out SynthQuery q), Is.True);
            SynthBlockRecord[] blocks = LiveSynth.ReadBlocks(q);
            int bufferFrames = q.bufferFrameCount;
            int sampleRate = q.sampleRate;
            Destroy(listener, resonator);
            yield return new ExitPlayMode();

            var costs = blocks.Where(b => b.voicesActive > 0).Select(b => LiveSynth.TicksToMicroseconds(b.endTicks - b.startTicks)).ToList();
            double blockMicroseconds = 1e6 * bufferFrames / sampleRate;
            double median = LiveSynth.Percentile(costs, 50), p99 = LiveSynth.Percentile(costs, 99), max = costs.Count > 0 ? costs.Max() : 0;
            Debug.Log(Inv($"P4M13 resonator live: allocations on {counter.SynthThread}: {counter.OnSynthThread} in {counter.FramesWithSynth} of {counter.Frames} profiled frames ") +
                      Inv($"(other audio threads {counter.OnAudioThreads}); block cost over {costs.Count} blocks of {bufferFrames} frames with contacts: median {median:F1} µs, ") +
                      Inv($"99th percentile {p99:F1} µs, largest {max:F1} µs; a block lasts {blockMicroseconds:F0} µs"));
            Assert.That(counter.FramesWithSynth, Is.GreaterThan(0), "the resonator's Process was not found in the Profiler frames");
            Assert.That(counter.OnSynthThread, Is.EqualTo(0), "allocation on the audio thread");
            Assert.That(costs.Count, Is.GreaterThan(500));
            Assert.That(p99, Is.LessThan(blockMicroseconds / 4), "the resonator takes more than a quarter of a block");
        }
    }
}
