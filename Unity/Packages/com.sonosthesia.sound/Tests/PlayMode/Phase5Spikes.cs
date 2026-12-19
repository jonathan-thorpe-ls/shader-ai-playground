// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.1, M1): the two spikes the environments depend
// on, and the send point. Explicit: each runs for minutes in Play Mode and logs its figures as
// "P5M1 spike" lines. Run with the machine unlocked, in the windowed Editor.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.PlayTests
{
    public unsafe class Phase5Spikes
    {
        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        static double Median(List<double> v) => v.Count == 0 ? double.NaN : LiveSynth.Percentile(v, 50);
        static double P99(List<double> v) => v.Count == 0 ? double.NaN : LiveSynth.Percentile(v, 99);

        // ------------------------------------------------------------------ spike 1: many instances

        static SubtractiveSynthGenerator MakeSynth(Transform parent, int k)
        {
            var go = new GameObject("Synth " + k);
            go.transform.SetParent(parent, false);
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var s = go.AddComponent<SubtractiveSynthGenerator>();
            s.captureBlocks = 16384;
            s.directLatencyFrames *= 2;
            go.SetActive(true);
            return s;
        }

        static ResonatorGenerator MakeResonator(Transform parent, int k)
        {
            var go = new GameObject("Resonator " + k);
            go.transform.SetParent(parent, false);
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var r = go.AddComponent<ResonatorGenerator>();
            r.captureBlocks = 16384;
            r.directLatencyFrames *= 2;
            go.SetActive(true);
            return r;
        }

        /// <summary>
        /// N instances, each on its own AudioSource: the synth holding two ladder notes, or the
        /// resonator struck once a second. Per N, the audio thread's time per block summed over
        /// the instances (median, p99), whether instances' blocks overlap in time (several
        /// threads), the main thread's frame time and the time of one voice read per instance per
        /// frame, the memory Unity reports, the late events.
        /// </summary>
        [UnityTest, Explicit, Category("P5M1Spike")]
        public IEnumerator Spike1ManyInstances([Values("synth", "resonator")] string kind, [Values(20)] int seconds)
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            var lines = new List<string>();
            var voices = new VoiceState[SubtractiveSynth.SlotCount];
            foreach (int n in new[] { 1, 4, 8, 16, 24 })
            {
                long memoryBefore = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                var root = new GameObject("Instances " + n);
                var synths = new List<SubtractiveSynthGenerator>();
                var resonators = new List<ResonatorGenerator>();
                for (int k = 0; k < n; k++)
                {
                    if (kind == "synth") synths.Add(MakeSynth(root.transform, k));
                    else resonators.Add(MakeResonator(root.transform, k));
                }
                yield return LiveSynth.WaitRealtime(0.5f);
                long memoryAfter = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                for (int k = 0; k < synths.Count; k++)
                {
                    SubtractiveSynthGenerator s = synths[k];
                    s.SetParameter(P.FilterType, (float)SynthFilterType.LadderLowPass);
                    s.SetParameter(P.Resonance, 0.5f);
                    s.SetParameter(P.Osc2Level, 0.7f);
                    s.SetParameter(P.MasterGainDb, -30f);
                    s.NoteOn(48 + k % 12, 0.7f);
                    s.NoteOn(55 + k % 12, 0.7f);
                }
                foreach (ResonatorGenerator r in resonators) r.SetParameter(ResonatorParam.MasterGainDb, -30f);
                var frameMs = new List<double>();
                var readUs = new List<double>();
                float start = Time.realtimeSinceStartup, nextStrike = start;
                var watch = new Stopwatch();
                int k0 = 0;
                while (Time.realtimeSinceStartup - start < seconds)
                {
                    if (resonators.Count > 0 && Time.realtimeSinceStartup >= nextStrike)
                    {
                        foreach (ResonatorGenerator r in resonators) r.Strike(0.1f + 0.8f * ((k0++ % 7) / 7f), 0.6f);
                        nextStrike += 1f;
                    }
                    watch.Restart();
                    foreach (SubtractiveSynthGenerator s in synths) s.ReadVoices(voices);
                    foreach (ResonatorGenerator r in resonators) r.TryQuery(out _);
                    readUs.Add(watch.Elapsed.TotalMilliseconds * 1000);
                    yield return null;
                    frameMs.Add(Time.unscaledDeltaTime * 1000);
                }
                // Blocks by DSP time across instances.
                var byTime = new Dictionary<ulong, List<SynthBlockRecord>>();
                long late = 0;
                IEnumerable<SynthGeneratorBase> all = synths.Cast<SynthGeneratorBase>().Concat(resonators);
                foreach (SynthGeneratorBase g in all)
                {
                    Assert.That(g.TryQuery(out SynthQuery q), Is.True);
                    late += q.latest.eventsLate;
                    foreach (SynthBlockRecord b in LiveSynth.ReadBlocks(q))
                    {
                        if (!byTime.TryGetValue(b.dspTime, out List<SynthBlockRecord> list)) byTime[b.dspTime] = list = new List<SynthBlockRecord>();
                        list.Add(b);
                    }
                }
                var sums = new List<double>();
                int complete = 0, overlapping = 0;
                foreach (List<SynthBlockRecord> list in byTime.Values)
                {
                    if (list.Count != n) continue;
                    complete++;
                    double sum = 0;
                    foreach (SynthBlockRecord b in list) sum += LiveSynth.TicksToMicroseconds(b.endTicks - b.startTicks);
                    sums.Add(sum);
                    list.Sort((a, b) => a.startTicks.CompareTo(b.startTicks));
                    for (int i = 1; i < list.Count; i++)
                        if (list[i].startTicks < list[i - 1].endTicks)
                        {
                            overlapping++;
                            break;
                        }
                }
                string line = Inv($"{kind} x{n}: audio per block summed median {Median(sums):F1} us, p99 {P99(sums):F1} us ({complete} complete blocks, {overlapping} with instances overlapping in time); frame median {Median(frameMs):F2} ms, p99 {P99(frameMs):F2} ms; one read per instance per frame median {Median(readUs):F1} us; memory +{(memoryAfter - memoryBefore) / 1024.0:F0} KB; late {late}");
                Debug.Log("P5M1 spike 1: " + line);
                lines.Add(line);
                Object.Destroy(root);
                yield return LiveSynth.WaitRealtime(0.5f);
            }
            Object.Destroy(listener);
            Debug.Log("P5M1 spike 1 summary: " + string.Join("; ", lines));
            yield return new ExitPlayMode();
        }

        // ------------------------------------------------------------------ spike 2: a positioned generator

        static (double left, double right) ListenerRms(float[] buffer)
        {
            AudioListener.GetOutputData(buffer, 0);
            double l = LiveSynthRms(buffer);
            AudioListener.GetOutputData(buffer, 1);
            double r = LiveSynthRms(buffer);
            return (l, r);
        }

        static double LiveSynthRms(float[] x)
        {
            double s = 0;
            foreach (float v in x) s += (double)v * v;
            return Math.Sqrt(s / x.Length);
        }

        static double Db(double x) => 20 * Math.Log10(Math.Max(x, 1e-9));

        /// <summary>Waits until the listener's output settles at a position, then averages a few reads.</summary>
        static IEnumerator Settle(float[] buffer, List<(double l, double r)> into)
        {
            yield return LiveSynth.WaitRealtime(0.3f);
            double l = 0, r = 0;
            const int reads = 6;
            for (int i = 0; i < reads; i++)
            {
                var (a, b) = ListenerRms(buffer);
                l += a;
                r += b;
                yield return LiveSynth.WaitRealtime(0.05f);
            }
            into.Add((l / reads, r / reads));
        }

        static double ZeroCrossingHz(float[] x, double sampleRate) => Sonosthesia.Sound.Tests.SignalAnalysis.EstimateFrequency(x, sampleRate);

        /// <summary>
        /// A generator holding a sine on an AudioSource with spatial blend 1 (logarithmic roll-off,
        /// minimum distance 1, Doppler 0), moved around an AudioListener: what the listener hears
        /// (read with AudioListener.GetOutputData), level against distance, balance against
        /// azimuth, a hard-left generator spatialised, Doppler, and the frames from a jump of the
        /// source to the balance following it.
        /// </summary>
        [UnityTest, Explicit, Category("P5M1Spike")]
        public IEnumerator Spike2PositionedGenerator()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            var go = new GameObject("Positioned");
            go.SetActive(false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 1f;
            source.maxDistance = 500f;
            source.dopplerLevel = 0f;
            source.spread = 0f;
            var synth = go.AddComponent<SubtractiveSynthGenerator>();
            go.SetActive(true);
            yield return LiveSynth.WaitRealtime(0.5f);
            synth.SetParameter(P.Osc1Shape, 3f);
            synth.SetParameter(P.CutoffHz, 20000f);
            synth.SetParameter(P.AmpSustain, 1f);
            synth.SetParameter(P.MasterGainDb, -12f);
            int id = synth.NoteOn(69, 1f);
            var buffer = new float[4096];
            var lines = new List<string>();

            // 1. Can the mix be read at all?
            go.transform.position = new Vector3(0, 0, 1);
            var reads = new List<(double l, double r)>();
            yield return Settle(buffer, reads);
            bool readable = reads[0].l > 1e-5 || reads[0].r > 1e-5;
            lines.Add(Inv($"listener output readable: {readable} (rms at 1 m in front L {Db(reads[0].l):F1} dB, R {Db(reads[0].r):F1} dB)"));

            // 2a. Distance, in front.
            reads.Clear();
            float[] distances = { 1, 2, 4, 8, 16 };
            foreach (float d in distances)
            {
                go.transform.position = new Vector3(0, 0, d);
                yield return Settle(buffer, reads);
            }
            double reference = Db(0.5 * (reads[0].l + reads[0].r));
            lines.Add("distance (level re 1 m, expected -20 log10 d): " + string.Join(", ",
                distances.Select((d, i) => Inv($"{d} m {Db(0.5 * (reads[i].l + reads[i].r)) - reference:F1} dB (exp {-20 * Math.Log10(d):F1})"))));

            // 2b. Azimuth at 2 m.
            reads.Clear();
            float[] angles = { -90, -45, 0, 45, 90, 180 };
            foreach (float a in angles)
            {
                float rad = a * Mathf.Deg2Rad;
                go.transform.position = new Vector3(2 * Mathf.Sin(rad), 0, 2 * Mathf.Cos(rad));
                yield return Settle(buffer, reads);
            }
            lines.Add("azimuth at 2 m (L, R dB): " + string.Join(", ", angles.Select((a, i) => Inv($"{a} deg {Db(reads[i].l):F1}/{Db(reads[i].r):F1}"))));

            // 2c. A hard-left generator (pan offset -1) in front at 2 m, then at its right.
            reads.Clear();
            go.transform.position = new Vector3(0, 0, 2);
            yield return Settle(buffer, reads);
            synth.SetVoiceParameter(id, ModDestination.Pan, -1f);
            yield return Settle(buffer, reads);
            source.spread = 180f;
            yield return Settle(buffer, reads);
            source.spread = 0f;
            synth.SetVoiceParameter(id, ModDestination.Pan, 0f);
            lines.Add(Inv($"stereo generator in front at 2 m (L, R dB): centred {Db(reads[0].l):F1}/{Db(reads[0].r):F1}; panned hard left {Db(reads[1].l):F1}/{Db(reads[1].r):F1}; hard left with spread 180 {Db(reads[2].l):F1}/{Db(reads[2].r):F1}"));

            // 3. Doppler: the source moves across in front at 40 m/s, with Doppler 0 and 1.
            foreach (float doppler in new[] { 0f, 1f })
            {
                source.dopplerLevel = doppler;
                var hz = new List<double>();
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < 1.5f)
                {
                    float t = Time.realtimeSinceStartup - t0;
                    go.transform.position = new Vector3(-30 + 40 * t, 0, 3);
                    yield return null;
                    if (t > 0.2f && t < 0.6f)
                    {
                        AudioListener.GetOutputData(buffer, 0);
                        hz.Add(ZeroCrossingHz(buffer, AudioSettings.outputSampleRate));
                    }
                }
                lines.Add(Inv($"doppler {doppler}: approaching at 40 m/s the listener hears median {Median(hz):F1} Hz (the note is 440 Hz)"));
            }
            source.dopplerLevel = 0f;

            // 4. A jump from the left to the right: frames until the balance follows.
            go.transform.position = new Vector3(-2, 0, 0.01f);
            yield return LiveSynth.WaitRealtime(0.5f);
            go.transform.position = new Vector3(2, 0, 0.01f);
            int jumpFrame = Time.frameCount;
            var balance = new List<string>();
            int followed = -1;
            for (int f = 0; f < 12; f++)
            {
                yield return null;
                var (l, r) = ListenerRms(buffer);
                double b = Db(r) - Db(l);
                balance.Add(Inv($"{b:F0}"));
                if (followed < 0 && b > 0) followed = Time.frameCount - jumpFrame;
            }
            lines.Add(Inv($"jump left to right: the balance (R - L, dB, per frame, over a 4096-sample read) {string.Join(" ", balance)}; right louder after {followed} frames"));

            synth.NoteOff(id);
            foreach (string line in lines) Debug.Log("P5M1 spike 2: " + line);
            Object.Destroy(go);
            Object.Destroy(listener);
            yield return new ExitPlayMode();
        }

        // ------------------------------------------------------------------ the send point

        public enum SendPoint { FixedUpdate, Update, Coroutine, LateUpdate, UiCallback }

        /// <summary>Sends a short note every tenth frame from one point of the player loop.</summary>
        sealed class SendPointProbe : MonoBehaviour
        {
            public SubtractiveSynthGenerator synth;
            public SendPoint point;
            int _frame = -1;

            void Send()
            {
                if (Time.frameCount == _frame || Time.frameCount % 10 != 0) return;
                _frame = Time.frameCount;
                int id = synth.NoteOn(60, 0.5f);
                synth.NoteOff(id);
            }

            void FixedUpdate() { if (point == SendPoint.FixedUpdate) Send(); }
            void Update() { if (point == SendPoint.Update) Send(); }
            void LateUpdate() { if (point == SendPoint.LateUpdate) Send(); }

            void OnEnable()
            {
                if (point == SendPoint.Coroutine) StartCoroutine(Loop());
                if (point == SendPoint.UiCallback) Canvas.willRenderCanvases += Send;
            }

            void OnDisable() => Canvas.willRenderCanvases -= Send;

            IEnumerator Loop()
            {
                while (true)
                {
                    yield return null;
                    Send();
                }
            }
        }

        /// <summary>
        /// One generator per send point, each sending a note every tenth frame for 20 s, on the
        /// direct path (the default) and on the pipe: each event's margin before its frame.
        /// </summary>
        [UnityTest, Explicit, Category("P5M1Spike")]
        public IEnumerator SendPointMargins([Values] SynthInputPath path)
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            var canvas = new GameObject("Canvas", typeof(Canvas));
            var probes = new List<(SendPoint point, SubtractiveSynthGenerator synth)>();
            foreach (SendPoint point in Enum.GetValues(typeof(SendPoint)))
            {
                var go = new GameObject("Send " + point);
                go.SetActive(false);
                go.AddComponent<AudioSource>().playOnAwake = false;
                var synth = go.AddComponent<SubtractiveSynthGenerator>();
                synth.inputPath = path;
                synth.captureMargins = 8192;
                var probe = go.AddComponent<SendPointProbe>();
                probe.synth = synth;
                probe.point = point;
                synth.SetParameter(P.MasterGainDb, -40f);
                go.SetActive(true);
                probes.Add((point, synth));
            }
            yield return LiveSynth.WaitRealtime(20f);
            var lines = new List<string>();
            foreach (var (point, synth) in probes)
            {
                Assert.That(synth.TryQuery(out SynthQuery q), Is.True);
                long[] margins = LiveSynth.ReadMargins(q);
                var values = margins.Select(m => (double)m).ToList();
                lines.Add(Inv($"{point}: {values.Count} events, margin median {Median(values):F0} frames, smallest {(values.Count > 0 ? values.Min() : double.NaN):F0}, late {q.latest.eventsLate}"));
                Object.Destroy(synth.gameObject);
            }
            Debug.Log($"P5M1 send point ({path}): " + string.Join("; ", lines));
            Object.Destroy(canvas);
            Object.Destroy(listener);
            yield return new ExitPlayMode();
        }
    }
}
