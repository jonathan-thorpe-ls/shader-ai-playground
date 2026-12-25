// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M6).

using System.Collections;
using System.IO;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Measure;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using Sonosthesia.Sound.Editor;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// The measurement component of phase 3 (plan §5.2, M6): a short run that every part
    /// completes, and the five-minute runs of M6's configurations (explicit).
    /// </summary>
    public class SynthMeasurementComponentTests
    {
        /// <summary>Runs a measurement on a synth in Play Mode; returns when it ends or after <paramref name="limit"/> seconds.</summary>
        static IEnumerator Measure(SynthMeasurement measurement, float limit)
        {
            Assert.That(measurement.StartMeasurement(), Is.True, "the measurement did not start");
            float start = Time.realtimeSinceStartup;
            while (measurement.IsRunning && Time.realtimeSinceStartup - start < limit) yield return null;
        }

        static unsafe bool HasCapture(in SynthQuery q) => q.capture != null;

        [UnityTest, Category("SoundLive"), Timeout(300000)] // M6
        public IEnumerator EveryPartCompletesAndThePatchComesBack()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, _) = LiveSynth.Create(false, s => s.initialPatch.Set(SubtractiveParam.CutoffHz, 2345f));
            yield return LiveSynth.WaitRealtime(0.5f);
            SynthPatch before = synth.CapturePatch("before");
            int frameRate = Application.targetFrameRate;
            var measurement = synth.gameObject.AddComponent<SynthMeasurement>();
            measurement.synth = synth;
            measurement.label = "M6 test";
            measurement.seconds = SynthMeasurement.MinSeconds;
            measurement.liveEvents = 100;
            measurement.stamps = 50;
            measurement.blockSeconds = 1f;
            SynthMeasurementResult completed = null;
            measurement.Completed += r => completed = r;
            yield return Measure(measurement, 120f);
            yield return LiveSynth.WaitRealtime(0.3f);
            bool running = measurement.IsRunning;
            SynthMeasurementResult result = measurement.Result;
            SynthPatch after = synth.CapturePatch("after");
            bool hasInstance = synth.TryQuery(out SynthQuery q);
            bool captureFreed = hasInstance && !HasCapture(q);
            int frameRateAfter = Application.targetFrameRate;
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Assert.That(running, Is.False, "still running after 120 s");
            Assert.That(result, Is.Not.Null);
            Assert.That(completed, Is.SameAs(result));
            Assert.That(result.failure, Is.Null.Or.Empty);
            Assert.That(result.sequenceBlocks, Is.GreaterThan(1000));
            Assert.That(result.sequenceEvents, Is.GreaterThan(100));
            Assert.That(result.frames, Is.GreaterThan(100));
            Assert.That(result.liveEvents, Is.EqualTo(100));
            Assert.That(result.stamps, Is.EqualTo(50));
            Assert.That(result.unison1Active, Is.EqualTo(8));
            Assert.That(result.unison4Active, Is.EqualTo(8));
            // The two are not compared (phase 7, M3): macOS clocks a lightly loaded audio thread down, and
            // one part measured longer than four, 334 and 331 us against 316. NoteCostTests compares costs, offline.
            Assert.That(result.unison1MedianUs, Is.GreaterThan(0));
            Assert.That(result.unison4MedianUs, Is.GreaterThan(0));
            Assert.That(result.sampleRate, Is.EqualTo(AudioSettings.outputSampleRate));
            Assert.That(result.measuredFramesPerSecond, Is.EqualTo(result.sampleRate).Within(2).Percent);
            Assert.That(result.jsonPath, Is.Not.Null.And.Not.Empty);
            Assert.That(File.Exists(result.jsonPath), Is.True, result.jsonPath);
            StringAssert.Contains("\"liveEvents\": 100", File.ReadAllText(result.jsonPath));
            File.Delete(result.jsonPath);
            Assert.That(result.Summary(), Does.StartWith("M6 test "));
            Assert.That(hasInstance, Is.True, "no instance after the run");
            Assert.That(captureFreed, Is.True, "the capture of the run was kept");
            Assert.That(frameRateAfter, Is.EqualTo(frameRate));
            float[] b = before.Resolve(), a = after.Resolve();
            for (int p = 0; p < b.Length; p++)
                Assert.That(a[p], Is.EqualTo(b[p]), ((SubtractiveParam)p).ToString());
        }

        static IEnumerator FiveMinutes(string scene)
        {
            if (scene == null) LiveSynth.OpenEmptyScene();
            else UnityEditor.SceneManagement.EditorSceneManager.OpenScene($"{SoundFolders.Scenes}/{scene}.unity");
            yield return new EnterPlayMode();
            GameObject listener = null;
            SubtractiveSynthGenerator synth;
            if (scene == null) (listener, synth, _) = LiveSynth.Create(false);
            else synth = Object.FindAnyObjectByType<SubtractiveSynthGenerator>();
            yield return LiveSynth.WaitRealtime(1f);
            // The display is kept on: with it off, Windows stalls the Editor (phase 3, M4).
            bool kept = EditorProcessQoS.KeepDisplayOn(true);
            Debug.Log("M6 run" + (scene != null ? " in " + scene : "") + ", display kept on " + kept + ": " + SynthHostTests.EditorDescription());
            var measurement = synth.gameObject.AddComponent<SynthMeasurement>();
            measurement.synth = synth;
            measurement.label = scene == null ? "M6" : "M6 " + scene;
            try
            {
                yield return Measure(measurement, 400f);
            }
            finally { EditorProcessQoS.KeepDisplayOn(false); }
            SynthMeasurementResult result = measurement.Result;
            bool running = measurement.IsRunning;
            if (listener != null) LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();
            if (scene != null) UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            Assert.That(running, Is.False);
            Assert.That(result, Is.Not.Null);
            Assert.That(result.failure, Is.Null.Or.Empty);
        }

        /// <summary>M6, configurations 1 and 2: five minutes on a synth in an empty scene.</summary>
        [UnityTest, Explicit, Category("SoundLong"), Timeout(900000)] // M6
        public IEnumerator FiveMinutesInAnEmptyScene() => FiveMinutes(null);

        /// <summary>M6, configuration 3: five minutes on the synth of SynthPlay, its panel drawn.</summary>
        [UnityTest, Explicit, Category("SoundLong"), Timeout(900000)] // M6
        public IEnumerator FiveMinutesInSynthPlay() => FiveMinutes("SynthPlay");
    }
}
