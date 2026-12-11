// SPDX-License-Identifier: MIT

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Tests;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Sound.Probe.Tests
{
    /// <summary>Live probe tests. EditMode tests that enter Play Mode, so they can use the core test helpers.</summary>
    public class ProbeLiveTests
    {
        public const int CaptureFrames = 48000 * 3;

        /// <summary>Creates a listener and a playing probe. Call in Play Mode.</summary>
        public static (GameObject listener, ProbeGenerator probe) CreateProbe(float frequency, float gainDb,
            int captureFrames, int captureBlocks, System.Action<ProbeGenerator> configure = null)
        {
            var listener = new GameObject("Listener", typeof(AudioListener));
            var go = new GameObject("Probe");
            go.SetActive(false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            var probe = go.AddComponent<ProbeGenerator>();
            probe.frequency = frequency;
            probe.gainDb = gainDb;
            probe.captureFrames = captureFrames;
            probe.captureBlocks = captureBlocks;
            configure?.Invoke(probe);
            source.generator = probe;
            go.SetActive(true);
            source.Play();
            return (listener, probe);
        }

        /// <summary>
        /// Replaces the open scene with an empty one, so a scene left open in the Editor (such as
        /// Probe.unity, which has its own listener and generator) does not run during a test.
        /// </summary>
        public static void OpenEmptyScene() =>
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);

        public static IEnumerator WaitRealtime(float seconds)
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds) yield return null;
        }

        /// <summary>Copies what the capture holds now. The instance must still exist.</summary>
        public static unsafe (float[] samples, ProbeBlockRecord[] blocks) ReadCapture(in ProbeQuery query)
        {
            ProbeCapture* capture = query.capture;
            int n = System.Threading.Volatile.Read(ref capture->samplesWritten);
            int b = System.Threading.Volatile.Read(ref capture->blocksWritten);
            var samples = new float[n];
            for (int i = 0; i < n; i++) samples[i] = capture->samples[i];
            var blocks = new ProbeBlockRecord[b];
            for (int i = 0; i < b; i++) blocks[i] = capture->blocks[i];
            return (samples, blocks);
        }

        /// <summary>Copies the recorded message delays, in profiler ticks.</summary>
        public static unsafe long[] ReadDelays(in ProbeQuery query)
        {
            ProbeCapture* capture = query.capture;
            int n = System.Threading.Volatile.Read(ref capture->delaysWritten);
            var delays = new long[n];
            for (int i = 0; i < n; i++) delays[i] = capture->delays[i];
            return delays;
        }

        public static unsafe int BlocksWritten(in ProbeQuery query) =>
            System.Threading.Volatile.Read(ref query.capture->blocksWritten);

        [UnityTest]
        public IEnumerator LiveSineHasRequestedFrequencyAndGain()
        {
            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            const float frequency = 440f, gainDb = -12f;
            var (listener, probe) = CreateProbe(frequency, gainDb, CaptureFrames, 4096);
            yield return WaitRealtime(2f);

            Assert.That(probe.TryQuery(out ProbeQuery query), Is.True, "no generator instance");
            var (samples, blocks) = ReadCapture(query);
            AudioSettings.GetDSPBufferSize(out int bufferLength, out int bufferCount);

            Object.Destroy(probe.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            var blockSizes = blocks.Select(r => r.frames).Distinct().OrderBy(x => x).ToArray();
            var dspDeltas = new List<ulong>();
            for (int i = 1; i < blocks.Length; i++) dspDeltas.Add(blocks[i].dspTime - blocks[i - 1].dspTime);
            var deltaSet = dspDeltas.GroupBy(d => d).OrderByDescending(g => g.Count())
                .Select(g => $"{g.Key}x{g.Count()}").Take(6);
            var irregular = Enumerable.Range(1, blocks.Length - 1)
                .Where(i => blocks[i].dspTime - blocks[i - 1].dspTime != (ulong)blocks[i - 1].frames)
                .Select(i => $"#{i}:{blocks[i - 1].dspTime}->{blocks[i].dspTime} interval {Stats.TicksToMicroseconds(blocks[i].startTicks - blocks[i - 1].startTicks):F0}us")
                .Take(4);
            double measured = SignalAnalysis.EstimateFrequency(samples, query.sampleRate);
            double rms = SignalAnalysis.Rms(samples);
            double expectedRms = ProbeGenerator.DbToGain(gainDb) / System.Math.Sqrt(2);

            Debug.Log(
                $"M2 blocks={query.reportsReceived} recorded={blocks.Length} configured={bufferLength}x{bufferCount} " +
                $"blockSizes=[{string.Join(",", blockSizes)}] channels={query.latest.channels} burst={query.latest.burst} " +
                $"sampleRate={query.sampleRate} configures={query.configureCount} firstDspTime={(blocks.Length > 0 ? blocks[0].dspTime : 0)} " +
                $"dspDeltas=[{string.Join(",", deltaSet)}] irregular=[{string.Join(", ", irregular)}] frames={samples.Length} freq={measured:F4} rms={rms:F6} expectedRms={expectedRms:F6}");

            Assert.That(query.reportsReceived, Is.GreaterThan(0));
            Assert.That(blocks.Length, Is.GreaterThan(0));
            Assert.That(blockSizes, Is.EqualTo(new[] { bufferLength }), "block size differs from the configured DSP buffer");
            Assert.That(System.Math.Abs(measured - frequency) / frequency, Is.LessThan(0.0005));
            Assert.That(System.Math.Abs(rms - expectedRms) / expectedRms, Is.LessThan(0.01));
        }
    }
}
