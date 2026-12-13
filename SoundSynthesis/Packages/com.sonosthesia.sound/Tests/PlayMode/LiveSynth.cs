// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using Sonosthesia.Sound.Unity;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>Helpers for live synthesizer tests (Play Mode entered from an EditMode test).</summary>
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
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds) yield return null;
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

        public static unsafe SynthBlockRecord[] ReadBlocks(in SynthQuery q)
        {
            int n = System.Threading.Volatile.Read(ref q.capture->blocksWritten);
            var b = new SynthBlockRecord[n];
            for (int i = 0; i < n; i++) b[i] = q.capture->blocks[i];
            return b;
        }

        public static unsafe long[] ReadMargins(in SynthQuery q)
        {
            int n = System.Threading.Volatile.Read(ref q.capture->marginsWritten);
            var m = new long[n];
            for (int i = 0; i < n; i++) m[i] = q.capture->margins[i];
            return m;
        }

        public static unsafe long[] ReadDelays(in SynthQuery q)
        {
            int n = System.Threading.Volatile.Read(ref q.capture->delaysWritten);
            var d = new long[n];
            for (int i = 0; i < n; i++) d[i] = q.capture->delays[i];
            return d;
        }

        /// <summary>Nearest-rank percentile of a sorted copy.</summary>
        public static double Percentile(IReadOnlyList<double> values, double p)
        {
            var sorted = new List<double>(values);
            sorted.Sort();
            if (sorted.Count == 0) return double.NaN;
            int rank = (int)Math.Ceiling(p / 100.0 * sorted.Count);
            return sorted[Math.Max(0, Math.Min(sorted.Count - 1, rank - 1))];
        }

        /// <summary>Profiler timestamp ticks (the clock <c>Process</c> and <c>SendStamp</c> read) to microseconds.</summary>
        public static double TicksToMicroseconds(long ticks)
        {
            var ratio = global::Unity.Profiling.LowLevel.Unsafe.ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
            return ticks * (double)ratio.Numerator / ratio.Denominator / 1000.0;
        }

        /// <summary>Gaps in dspTime between successive blocks (a step other than the previous block's size).</summary>
        public static int DspGaps(SynthBlockRecord[] blocks)
        {
            int gaps = 0;
            for (int i = 2; i < blocks.Length; i++) // the first two blocks share a dspTime (plan M2)
                if (blocks[i].dspTime - blocks[i - 1].dspTime != (ulong)blocks[i - 1].frames) gaps++;
            return gaps;
        }
    }

    /// <summary>
    /// Counts <c>GC.Alloc</c> samples per thread in Profiler frames, and finds the thread that runs
    /// the synthesizer's <c>Process</c> (a Burst marker naming <c>SubtractiveSynthRealtime</c>).
    /// Call <see cref="Collect"/> often enough that the Profiler's frame history is not overrun.
    /// </summary>
    public sealed class AllocationCounter
    {
        int _last = -1;
        readonly Dictionary<int, bool> _synthMarkers = new Dictionary<int, bool>();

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
                            isSynth = name.Contains("SubtractiveSynthRealtime");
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
