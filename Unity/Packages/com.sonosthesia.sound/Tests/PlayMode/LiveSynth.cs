// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using Sonosthesia.Sound.Measure;
using Sonosthesia.Sound.Unity;
using Unity.Scripting.LifecycleManagement;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>Helpers for live synthesizer tests (Play Mode entered from an EditMode test).</summary>
    [NoAutoStaticsCleanup]
    public static class LiveSynth
    {
        public static void OpenEmptyScene() =>
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);

        /// <summary>Creates a listener and a playing synthesizer, with a sequence input when asked. Call in Play Mode.</summary>
        public static (GameObject listener, SubtractiveSynthGenerator synth, SequenceSynthInput sequence) Create(
            bool sequence, Action<SubtractiveSynthGenerator> configure = null)
        {
            var listener = new GameObject("Listener", typeof(AudioListener));
            var go = new GameObject("Synth");
            go.SetActive(false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            var synth = go.AddComponent<SubtractiveSynthGenerator>();
            configure?.Invoke(synth);
            SequenceSynthInput input = null;
            if (sequence)
            {
                input = go.AddComponent<SequenceSynthInput>();
                input.synth = synth;
            }
            go.SetActive(true);
            return (listener, synth, input);
        }

        public static void Destroy(GameObject listener, SubtractiveSynthGenerator synth)
        {
            if (synth != null) Object.Destroy(synth.gameObject);
            if (listener != null) Object.Destroy(listener);
        }

        public static IEnumerator WaitRealtime(float seconds)
        {
            float start = Time.realtimeSinceStartup, last = start;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                yield return null;
                float now = Time.realtimeSinceStartup;
                LongestFrameMs = Mathf.Max(LongestFrameMs, (now - last) * 1000f);
                last = now;
            }
        }

        /// <summary>
        /// The longest main-thread frame seen while waiting since a test set this to 0 (phase 7, M3):
        /// an event is late when a frame outlasts the margin, so a failure names it.
        /// </summary>
        public static float LongestFrameMs { get; set; }

        /// <summary>
        /// Twice the default margin on every path, for a live test that is not about the margin
        /// (phase 7, M3): the Editor makes a long frame now and then, whatever the scene does.
        /// Calling it again changes nothing.
        /// </summary>
        public static void WideMargin(SynthGeneratorBase g)
        {
            g.latencyFrames = Math.Max(g.latencyFrames, 2 * 1056);
            g.directLatencyFrames = Math.Max(g.directLatencyFrames, 2 * 384);
        }

        public static unsafe float[] ReadSamples(in SynthQuery q)
        {
            int n = System.Threading.Volatile.Read(ref q.capture->samplesWritten);
            var s = new float[n];
            for (int i = 0; i < n; i++) s[i] = q.capture->samples[i];
            return s;
        }

        /// <summary>
        /// Both channels of the capture, at one length: the capture may still be running, so the
        /// count is read once for both.
        /// </summary>
        public static unsafe (float[] left, float[] right) ReadStereo(in SynthQuery q)
        {
            int n = System.Threading.Volatile.Read(ref q.capture->samplesWritten);
            var left = new float[n];
            var right = new float[n];
            for (int i = 0; i < n; i++)
            {
                left[i] = q.capture->samples[i];
                right[i] = q.capture->samplesRight[i];
            }
            return (left, right);
        }

        // The calculations are the measurement component's (phase 3 plan §5.2, M6).
        public static SynthBlockRecord[] ReadBlocks(in SynthQuery q) => SynthMeasurement.ReadBlocks(q);
        public static long[] ReadMargins(in SynthQuery q) => SynthMeasurement.ReadMargins(q);
        public static long[] ReadDelays(in SynthQuery q) => SynthMeasurement.ReadDelays(q);

        /// <summary>Nearest-rank percentile of a sorted copy.</summary>
        public static double Percentile(IReadOnlyList<double> values, double p) => SynthMeasurement.Percentile(values, p);

        /// <summary>Profiler timestamp ticks (the clock <c>Process</c> and <c>SendStamp</c> read) to microseconds.</summary>
        public static double TicksToMicroseconds(long ticks) => SynthMeasurement.TicksToMicroseconds(ticks);

        /// <summary>Gaps in dspTime between successive blocks (a step other than the previous block's size).</summary>
        public static int DspGaps(SynthBlockRecord[] blocks) => SynthMeasurement.DspGaps(blocks);
    }

    /// <summary>
    /// Counts <c>GC.Alloc</c> samples per thread in Profiler frames, and finds the thread that runs
    /// the synthesizer's <c>Process</c> (a Burst marker naming <c>SubtractiveSynthRealtime</c>, or
    /// the instrument's real-time struct given to the constructor: phase 4, M13).
    /// Call <see cref="Collect"/> often enough that the Profiler's frame history is not overrun.
    /// </summary>
    public sealed class AllocationCounter
    {
        int _last = -1;
        readonly Dictionary<int, bool> _synthMarkers = new Dictionary<int, bool>();
        readonly string _marker;

        public AllocationCounter(string marker = "SubtractiveSynthRealtime") => _marker = marker;

        public int Frames { get; private set; }
        public long OnSynthThread { get; private set; }
        public long OnAudioThreads { get; private set; }
        public long Elsewhere { get; private set; }
        public string SynthThread { get; private set; } = "";
        public int FramesWithSynth { get; private set; }

        public void Start()
        {
            ProfilerDriver.ClearAllFrames();
            Profiler.enabled = true;
            ProfilerDriver.enabled = true;
            _last = ProfilerDriver.lastFrameIndex;
        }

        public void Stop()
        {
            Collect();
            ProfilerDriver.enabled = false;
            Profiler.enabled = false;
        }

        public void Collect()
        {
            int last = ProfilerDriver.lastFrameIndex;
            for (int frame = Math.Max(_last + 1, ProfilerDriver.firstFrameIndex); frame <= last; frame++)
            {
                Frames++;
                bool synthSeen = false;
                for (int thread = 0; ; thread++)
                {
                    using RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, thread);
                    if (view == null || !view.valid) break;
                    int gc = view.GetMarkerId("GC.Alloc");
                    long allocations = 0;
                    bool synth = false;
                    for (int i = 0; i < view.sampleCount; i++)
                    {
                        int id = view.GetSampleMarkerId(i);
                        if (id == gc) allocations++;
                        if (!_synthMarkers.TryGetValue(id, out bool isSynth))
                        {
                            string name = view.GetMarkerName(id) ?? "";
                            isSynth = name.Contains(_marker);
                            _synthMarkers[id] = isSynth;
                        }
                        synth |= isSynth;
                    }
                    string threadName = view.threadGroupName + "/" + view.threadName;
                    if (synth)
                    {
                        synthSeen = true;
                        SynthThread = threadName;
                        OnSynthThread += allocations;
                    }
                    else if (threadName.IndexOf("Audio", StringComparison.OrdinalIgnoreCase) >= 0) OnAudioThreads += allocations;
                    else Elsewhere += allocations;
                }
                if (synthSeen) FramesWithSynth++;
            }
            _last = Math.Max(_last, last);
        }
    }
}
