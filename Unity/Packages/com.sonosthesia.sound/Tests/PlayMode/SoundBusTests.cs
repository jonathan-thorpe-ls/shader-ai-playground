// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.4, M6).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using E = Sonosthesia.Sound.Engine.EffectChainParameters;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    public class SoundBusTests
    {
        const int Frames = 3 * 48000;

        static T Make<T>(string name, Action<T> with = null) where T : Component
        {
            var go = new GameObject(name);
            go.SetActive(false);
            var c = go.AddComponent<T>();
            with?.Invoke(c);
            go.SetActive(true);
            return c;
        }

        static SoundBus Bus(Action<SoundBus> with = null) => Make<SoundBus>("Bus", b =>
        {
            b.captureFrames = Frames;
            b.captureBlocks = 2048;
            b.recordEvents = true;
            b.latencyFrames = 2 * 1056;
            b.directLatencyFrames = 2 * 384;
            with?.Invoke(b);
        });

        static SubtractiveSynthGenerator Synth(string name, SoundBus bus, float levelDb) => Make<SubtractiveSynthGenerator>(name, s =>
        {
            s.captureFrames = Frames;
            s.captureBlocks = 2048;
            LiveSynth.WideMargin(s);
            var send = s.gameObject.AddComponent<SoundSend>();
            send.bus = bus;
            send.levelDb = levelDb;
        });

        static void Destroy(params Component[] all)
        {
            foreach (Component c in all)
                if (c != null) Object.Destroy(c.gameObject);
        }

        /// <summary>Zero for a frame before or after what was recorded.</summary>
        static float At(float[] x, long i) => i >= 0 && i < x.Length ? x[i] : 0f;

        /// <summary>
        /// The bus gives what its chain makes of the sum of what its sources gave in the same block:
        /// two instruments, their recordings added at the levels of their sends and rendered
        /// through the bus's events, are the bus's recording.
        /// </summary>
        [UnityTest, Timeout(60000)] // Phase 8, M6
        public IEnumerator TheBusIsTheChainOnTheSumOfItsSourcesWithNoDelay()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var listener = new GameObject("Listener", typeof(AudioListener));
            SoundBus bus = Bus(b => b.SetModule(0, ModuleType.Plate));
            float[] setup = Enumerable.Range(0, E.Count).Select(bus.GetParameterTarget).ToArray();
            SubtractiveSynthGenerator a = Synth("A", bus, -6f), c = Synth("B", bus, 0f);
            yield return LiveSynth.WaitRealtime(0.5f);
            int senders = bus.Senders;
            bool sending = a.GetComponent<SoundSend>().Sending && c.GetComponent<SoundSend>().Sending;
            a.NoteOn(57, 0.9f);
            yield return LiveSynth.WaitRealtime(0.15f);
            c.NoteOn(64, 0.9f);
            yield return LiveSynth.WaitRealtime(0.15f);
            bus.SetModule(1, ModuleType.Phaser);
            bus.SetCell(0, 0, 1.2f);
            yield return LiveSynth.WaitRealtime(0.7f);
            Assert.That(bus.TryQuery(out SynthQuery bq) && a.TryQuery(out SynthQuery aq) && c.TryQuery(out SynthQuery cq), Is.True);
            bus.TryQuery(out bq); a.TryQuery(out aq); c.TryQuery(out cq);
            (float[] left, float[] right) = LiveSynth.ReadStereo(bq);
            (float[] al, float[] ar) = LiveSynth.ReadStereo(aq);
            (float[] cl, float[] cr) = LiveSynth.ReadStereo(cq);
            long t = (long)LiveSynth.ReadBlocks(bq)[0].dspTime, ta = (long)LiveSynth.ReadBlocks(aq)[0].dspTime, tc = (long)LiveSynth.ReadBlocks(cq)[0].dspTime;
            var events = new List<SynthEvent>(bus.RecordedEvents);
            SynthReport report = bq.latest;
            Destroy(a, c, bus);
            Object.Destroy(listener);
            yield return LiveSynth.WaitRealtime(0.1f);
            yield return new ExitPlayMode();

            Assert.That(senders, Is.EqualTo(2));
            Assert.That(sending, Is.True);
            Assert.That(report.eventsLate + report.eventsDropped + report.nonFiniteResets, Is.Zero);
            // What was recorded by all three, less the last block, which one of them may lack.
            int n = (int)Math.Min(left.Length, Math.Min(al.Length + ta - t, cl.Length + tc - t)) - 1024;
            float[] x = new float[n], y = new float[n];
            float half = Mathf.Pow(10f, -6f / 20f);
            for (int i = 0; i < n; i++)
            {
                x[i] = half * At(al, i + t - ta) + At(cl, i + t - tc);
                y[i] = half * At(ar, i + t - ta) + At(cr, i + t - tc);
            }
            var (l, r) = EffectRenderer.Render(x, y, setup.Select((v, p) => (p, v)), events);
            double worst = 0;
            for (int i = 0; i < n; i++) worst = Math.Max(worst, Math.Max(Math.Abs(l[i] - left[i]), Math.Abs(r[i] - right[i])));
            Debug.Log(Inv($"P8M6 the bus live and offline: {n} frames, worst difference {worst:E2}, peak {l.Max():F2}"));
            Assert.That(l.Max(), Is.GreaterThan(0.02f), "a sound");
            Assert.That(worst, Is.LessThan(1e-4));
        }

        /// <summary>
        /// The level of the final mix over the last half of some frames, in decibels.
        /// <c>AudioListener.GetOutputData</c> does not hold what a root output adds: this does.
        /// </summary>
        static IEnumerator FinalMix(int frames, Action<double> done)
        {
            double sum = 0;
            long n = 0;
            for (int i = 0; i < frames; i++)
            {
                yield return null;
                int count = AudioRenderer.GetSampleCountForCaptureFrame() * 2;
                using var buffer = new global::Unity.Collections.NativeArray<float>(count, global::Unity.Collections.Allocator.Temp);
                if (!AudioRenderer.Render(buffer) || i < frames / 2) continue;
                for (int k = 0; k < count; k++) sum += buffer[k] * (double)buffer[k];
                n += count;
            }
            done(10 * Math.Log10(Math.Max(1e-12, sum / Math.Max(1, n))));
        }

        /// <summary>
        /// What is heard of a bus, in the final mix: its effects on top of its sources, nothing when it
        /// is empty or off, and its tail when the source has stopped. The listener's volume acts on
        /// what each source sends, and so not on a tail that rings already.
        /// </summary>
        [UnityTest, Timeout(60000)] // Phase 8, M6
        public IEnumerator WhatOfABusIsHeard()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var listener = new GameObject("Listener", typeof(AudioListener));
            SoundBus bus = Bus();
            var clip = AudioClip.Create("Sine", 4800, 1, 48000, false);
            clip.SetData(Enumerable.Range(0, 4800).Select(i => 0.1f * Mathf.Sin(2 * Mathf.PI * i / 48f)).ToArray(), 0);
            SoundSend send = Make<SoundSend>("Source", s =>
            {
                s.bus = bus;
                s.Source.clip = clip;
                s.Source.loop = true;
                s.Source.playOnAwake = true;
            });
            Time.captureFramerate = 60;
            bool recording = AudioRenderer.Start();
            double empty = 0, both = 0, off = 0, quiet = 0, plate = 0, tail = 0, tailQuiet = 0;
            yield return FinalMix(40, v => empty = v);
            bus.SetModule(0, ModuleType.Equaliser);
            yield return FinalMix(40, v => both = v);
            AudioListener.volume = 0.1f;
            yield return FinalMix(40, v => quiet = v);
            AudioListener.volume = 1f;
            bus.enabled = false;
            yield return FinalMix(40, v => off = v);
            bus.enabled = true;
            bus.SetModule(0, ModuleType.Plate);
            bus.SetCell(0, 0, 8f);
            yield return FinalMix(60, v => plate = v);
            send.Source.Stop();
            yield return FinalMix(20, v => tail = v);
            AudioListener.volume = 0f;
            yield return FinalMix(20, v => tailQuiet = v);
            AudioListener.volume = 1f;
            AudioRenderer.Stop();
            Time.captureFramerate = 0;
            Destroy(bus);
            Destroy(send);
            Object.Destroy(listener);
            yield return LiveSynth.WaitRealtime(0.1f);
            yield return new ExitPlayMode();
            Debug.Log(Inv($"P8M6 the final mix, dB: an empty bus {empty:F1}, an equaliser at rest {both:F1}, listener volume 0.1 {quiet:F1}, the bus off {off:F1}, a plate {plate:F1}, its tail {tail:F1}, with the listener at 0 {tailQuiet:F1}"));
            Assert.That(recording, Is.True);
            Assert.That(empty, Is.EqualTo(-26).Within(0.1), "an empty bus adds nothing: the sine as it is, centred");
            Assert.That(both, Is.EqualTo(empty + 6.02).Within(0.1), "the same again");
            Assert.That(quiet, Is.EqualTo(both - 20).Within(0.1), "scaled once");
            Assert.That(off, Is.EqualTo(empty).Within(0.1));
            Assert.That(tail, Is.GreaterThan(-45), "the source has stopped");
            Assert.That(tailQuiet, Is.GreaterThan(tail - 12), "a known limitation: Unity's listener volume does not reach a root output");
        }

        /// <summary>A tail goes on when its source has gone; a bus is given its places back; switched on again it sounds; and it can go before its sources.</summary>
        [UnityTest, Timeout(60000)] // Phase 8, M6
        public IEnumerator ATailOutlastsItsSourceAndABusCanComeAndGo()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var listener = new GameObject("Listener", typeof(AudioListener));
            SoundBus bus = Bus();
            SubtractiveSynthGenerator a = Synth("A", bus, 0f);
            yield return LiveSynth.WaitRealtime(0.4f);
            a.NoteOn(57, 0.9f);
            yield return LiveSynth.WaitRealtime(0.4f);
            float emptyPeak = bus.LatestReport.peak;
            a.GetComponent<SoundSend>().levelDb = SoundSend.MinLevelDb;
            yield return LiveSynth.WaitRealtime(0.3f);
            float notSent = bus.LatestReport.peak;
            a.GetComponent<SoundSend>().levelDb = 0f;
            bus.SetModule(0, ModuleType.Plate);
            bus.SetCell(0, 0, 6f);
            yield return LiveSynth.WaitRealtime(0.6f);
            float wetPeak = bus.LatestReport.peak;
            Destroy(a);
            yield return LiveSynth.WaitRealtime(0.4f);
            float tailPeak = bus.LatestReport.peak;
            int senders = bus.Senders;
            bus.enabled = false;
            yield return LiveSynth.WaitRealtime(0.3f);
            bus.enabled = true;
            SubtractiveSynthGenerator b = Synth("B", bus, 0f);
            yield return LiveSynth.WaitRealtime(0.4f);
            b.NoteOn(57, 0.9f);
            yield return LiveSynth.WaitRealtime(0.4f);
            float again = bus.LatestReport.peak;
            // Destroyed under a source that sends to it.
            Destroy(bus);
            yield return LiveSynth.WaitRealtime(0.2f);
            bool stillSending = b.GetComponent<SoundSend>().Sending;
            Destroy(b);
            Object.Destroy(listener);
            yield return LiveSynth.WaitRealtime(0.1f);
            yield return new ExitPlayMode();
            Debug.Log(Inv($"P8M6 the bus's own peak: empty {emptyPeak:F4}, not sent {notSent:F4}, a plate {wetPeak:F4}, its tail {tailPeak:F4}, again {again:F4}"));
            Assert.That(emptyPeak, Is.GreaterThan(0.01f), "the empty bus is sent to");
            Assert.That(notSent, Is.Zero, "a send turned all the way down");
            Assert.That(tailPeak, Is.GreaterThan(0.01f), "the tail");
            Assert.That(senders, Is.Zero, "the place is given back");
            Assert.That(again, Is.GreaterThan(0.01f));
            Assert.That(stillSending, Is.False);
        }

        /// <summary>
        /// An effect is not run while its source is stopped (S1). Played again it has moved its clock
        /// on, so a value set then is taken at once and not after as long as it was stopped, and its
        /// old tail is not heard.
        /// </summary>
        [UnityTest, Timeout(60000)] // Phase 8, M6
        public IEnumerator AnEffectWhoseSourceStoppedStartsCleanAndOnTime()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var listener = new GameObject("Listener", typeof(AudioListener));
            var clip = AudioClip.Create("Silence after a burst", 48000, 1, 48000, false);
            clip.SetData(Enumerable.Range(0, 48000).Select(i => i < 9600 ? 0.5f * Mathf.Sin(i * 0.1f) : 0f).ToArray(), 0);
            SoundEffects effects = Make<SoundEffects>("Clip", e =>
            {
                e.Source.clip = clip;
                e.Source.playOnAwake = false;
                e.latencyFrames = 2 * 1056;
                e.directLatencyFrames = 2 * 384;
                e.captureMargins = 64;
                e.SetModule(0, ModuleType.Plate);
                e.SetCell(0, 0, 20f);
                e.SetMix(0, 1f);
            });
            effects.Source.Play();
            yield return LiveSynth.WaitRealtime(0.35f);
            float sounding = effects.LatestReport.peak;
            effects.Source.Stop();
            yield return LiveSynth.WaitRealtime(1f);
            // Played from the clip's silence.
            effects.Source.Play();
            effects.Source.time = 0.5f;
            yield return LiveSynth.WaitRealtime(0.15f);
            float after = effects.LatestReport.peak;
            effects.SetParameter(E.OutputGainDb, -12f);
            yield return LiveSynth.WaitRealtime(0.1f);
            Assert.That(effects.TryQuery(out SynthQuery q), Is.True);
            long[] margins = LiveSynth.ReadMargins(q);
            long late = q.latest.eventsLate;
            Object.Destroy(effects.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();
            Assert.That(sounding, Is.GreaterThan(0.01f));
            Assert.That(after, Is.LessThan(1e-4f), "the tail of before");
            Assert.That(margins, Is.Not.Empty);
            Assert.That(margins.Max(), Is.LessThan(4800), "the value waits for no longer than its latency");
            Assert.That(late, Is.Zero);
        }

        [UnityTest, Timeout(60000)] // Phase 8, M6
        public IEnumerator ASourceCanChangeItsBusAndTheThirtyThirdIsToldSo()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var listener = new GameObject("Listener", typeof(AudioListener));
            SoundBus first = Bus(), second = Bus();
            var clip = AudioClip.Create("Sine", 4800, 1, 48000, false);
            clip.SetData(Enumerable.Range(0, 4800).Select(i => 0.01f * Mathf.Sin(2 * Mathf.PI * i / 48f)).ToArray(), 0);
            LogAssert.Expect(LogType.Warning, new Regex("takes 32 sources"));
            SoundSend[] sends = Enumerable.Range(0, 33).Select(i => Make<SoundSend>("Source " + i, s =>
            {
                s.bus = first;
                s.Source.clip = clip;
                s.Source.loop = true;
                s.Source.playOnAwake = true;
            })).ToArray();
            yield return LiveSynth.WaitRealtime(0.4f);
            int full = first.Senders, sending = sends.Count(s => s.Sending);
            for (int round = 0; round < 6; round++)
            {
                foreach (SoundSend s in sends.Take(8)) s.bus = round % 2 == 0 ? second : first;
                yield return null;
            }
            foreach (SoundSend s in sends.Take(8)) s.bus = second;
            yield return LiveSynth.WaitRealtime(0.4f);
            int left = first.Senders, moved = second.Senders;
            float peak = second.LatestReport.peak;
            Destroy(sends);
            yield return LiveSynth.WaitRealtime(0.2f);
            int none = first.Senders + second.Senders;
            Destroy(first, second);
            Object.Destroy(listener);
            yield return LiveSynth.WaitRealtime(0.1f);
            yield return new ExitPlayMode();
            Assert.That(full, Is.EqualTo(32));
            Assert.That(sending, Is.EqualTo(32));
            Assert.That(moved, Is.EqualTo(8));
            Assert.That(left, Is.EqualTo(25), "the one that waited took a place that came free");
            Assert.That(peak, Is.GreaterThan(0.01f));
            Assert.That(none, Is.Zero);
        }

        [Test] // Phase 8, M6
        public void AFarSourceSendsMoreOfWhatIsHeard()
        {
            SoundSend send = Make<SoundSend>("Send", s => { s.levelDb = -10f; s.nearDistance = 2f; s.farDistance = 12f; s.farLevelDb = 8f; });
            try
            {
                Assert.That(send.LevelAt(1f), Is.EqualTo(-10f));
                Assert.That(send.LevelAt(7f), Is.EqualTo(-6f).Within(1e-4f));
                Assert.That(send.LevelAt(100f), Is.EqualTo(-2f).Within(1e-4f));
                Assert.That(send.LevelAt(100f, 0f), Is.EqualTo(-10f), "2D");
                send.farDistance = 1f;
                Assert.That(send.LevelAt(3f), Is.EqualTo(-2f).Within(1e-4f), "a far that is nearer than near");
                Assert.That(float.IsFinite(send.LevelAt(2f)), Is.True);
                send.levelDb = SoundSend.MinLevelDb;
                Assert.That(send.LevelAt(100f), Is.EqualTo(SoundSend.MinLevelDb), "a send that is shut stays shut at a distance");
            }
            finally { Object.DestroyImmediate(send.gameObject); }
        }

        [Test] // Phase 8, M6
        public void AModulePutInABusIsAllWet()
        {
            SoundBus bus = Bus();
            try
            {
                bus.SetModule(2, ModuleType.Reverb);
                Assert.That(bus.GetParameterTarget(E.Of(2, E.Mix)), Is.EqualTo(1f));
                Assert.That(EffectPatches.Resolve(bus.CurrentPatch, out _)[E.Of(2, E.Mix)], Is.EqualTo(1f), "and in its patch");
            }
            finally { Object.DestroyImmediate(bus.gameObject); }
        }
    }
}
