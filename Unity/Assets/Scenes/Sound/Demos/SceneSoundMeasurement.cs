// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.15, M20: a scene's sound measured in the player).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Sonosthesia.Sound.Measure;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>What <see cref="SceneSoundMeasurement"/> found, as written to its JSON file.</summary>
    [Serializable]
    public sealed class SceneSoundMeasurementResult
    {
        public string label;
        public string scene;
        /// <summary>The environment's energy during the run; -1 when the scene has no director or kept its own.</summary>
        public float energy = -1f;
        public string startedUtc;
        public float seconds;
        public int sampleRate;
        public int bufferFrames;
        public double blockPeriodUs;
        public int generators;
        /// <summary>Blocks of the audio thread in which every generator rendered.</summary>
        public int blocks;
        /// <summary>Per block, the sum of every generator's time (one thread renders them in turn).</summary>
        public double togetherMedianUs, togetherP99Us, togetherMaxUs;
        public double togetherMedianPercent, togetherP99Percent;
        public double framesMedianMs, framesP99Ms, framesMaxMs;
        public long eventsLate, eventsDropped, nonFiniteResets, limitedFrames;
        /// <summary>D14: at most 20 % of one core (the median) and the p99 under half the period.</summary>
        public bool withinBudget;
        public string[] perGenerator;
        public string failure;
    }

    /// <summary>
    /// Measures a scene's sound where it runs (phase 5 plan §5.15, M20): in a player started with
    /// <c>-soundMeasure &lt;seconds&gt; -soundScene &lt;name&gt;</c> it loads the scene, restarts every generator
    /// with a block history (the scene's scripts disabled round the restart, as the environment
    /// kit's checks do), lets the scene play, and reports its generators' cost together. Unity
    /// renders the generators one after another on one thread (phase 5, M1), so for each block of
    /// the audio thread the generators' times add, and the bus's of a scene that has one; the median and the p99 of that sum are read
    /// against the block's period (D14: at most 20 % of one core, the p99 under half the period).
    /// <c>-soundEnergy &lt;0..1&gt;</c> sets an environment's energy for the run (its busiest is 1).
    /// Also each generator's median, the events late and dropped, and the main thread's frames.
    /// Writes one line to the log and a JSON file to <c>Application.persistentDataPath/Measurements</c>,
    /// then quits (1 on a failure or a budget missed). <c>-soundScene SynthPlay</c> leaves the
    /// measurement to <see cref="SynthMeasurement"/>.
    /// </summary>
    public sealed class SceneSoundMeasurement : MonoBehaviour
    {
        public const float MinSeconds = 10f, WarmSeconds = 3f;

        public string sceneName;
        [Min(MinSeconds)] public float seconds = 60f;
        public string label = "M20";
        [Tooltip("The energy to measure an environment at (its director's); below 0, the scene's own.")]
        public float energy = -1f;
        public bool quitWhenDone = true;

        SceneSoundMeasurementResult _result;
        public SceneSoundMeasurementResult Result => _result;

        public bool StartMeasurement()
        {
            if (string.IsNullOrEmpty(sceneName) || !isActiveAndEnabled) return false;
            StartCoroutine(Run());
            return true;
        }

        IEnumerator Run()
        {
            _result = new SceneSoundMeasurementResult
            {
                label = label,
                scene = sceneName,
                startedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                seconds = seconds,
            };
            AudioConfiguration config = AudioSettings.GetConfiguration();
            _result.sampleRate = config.sampleRate;
            _result.bufferFrames = config.dspBufferSize;
            _result.blockPeriodUs = config.dspBufferSize * 1e6 / Math.Max(1, config.sampleRate);

            SceneManager.LoadScene(sceneName);
            float start = Time.realtimeSinceStartup;
            while (SceneManager.GetActiveScene().name != sceneName && Time.realtimeSinceStartup - start < 10f) yield return null;
            if (SceneManager.GetActiveScene().name != sceneName)
            {
                Finish("the scene " + sceneName + " did not load");
                yield break;
            }
            yield return null;
            yield return null;

            SynthHostBase[] generators = FindObjectsByType<SynthHostBase>();
            if (generators.Length == 0)
            {
                Finish("no generator in " + sceneName);
                yield break;
            }
            _result.generators = generators.Length;
            var scripts = new List<MonoBehaviour>();
            foreach (MonoBehaviour b in FindObjectsByType<MonoBehaviour>())
                if (b is IEnvironmentTouch && b.enabled) scripts.Add(b);

            // The restart, as EnvironmentChecks.StartCapture: the scripts end their notes, each
            // generator gets a new instance with a block history, the scripts start again.
            foreach (MonoBehaviour b in scripts) b.enabled = false;
            yield return null;
            int blocks = (int)((seconds + WarmSeconds + 10f) * config.sampleRate / Math.Max(1, config.dspBufferSize) * 1.2f) + 1000;
            foreach (SynthHostBase g in generators)
            {
                g.captureFrames = 0;
                g.captureBlocks = blocks;
                if (g is SynthGeneratorBase source)
                {
                    source.Source.Stop();
                    source.Source.Play();
                }
                else
                {
                    // Effects or a bus begin again when they are switched on again.
                    g.enabled = false;
                    g.enabled = true;
                }
            }
            yield return null;
            yield return null;
            start = Time.realtimeSinceStartup;
            while (!AllStarted(generators) && Time.realtimeSinceStartup - start < 5f) yield return null;
            if (!AllStarted(generators))
            {
                Finish("a generator's new instance did not start");
                yield break;
            }
            foreach (MonoBehaviour b in scripts) b.enabled = true;
            var director = FindAnyObjectByType<EnvironmentDirector>();
            if (director != null && energy >= 0f)
            {
                director.energy = Mathf.Clamp01(energy);
                _result.energy = director.energy;
            }

            // A little longer with a director: the scene starts again from its new energy (charges, orbits).
            float warm = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - warm < WarmSeconds + (director != null ? director.easeSeconds : 0f)) yield return null;
            ulong after = 0;
            foreach (SynthHostBase g in generators)
            {
                if (!g.TryQuery(out SynthQuery q)) continue;
                SynthBlockRecord[] records = SynthMeasurement.ReadBlocks(q);
                if (records.Length > 0) after = Math.Max(after, records[records.Length - 1].dspTime);
            }

            var frames = new List<double>((int)(seconds * 240f) + 100);
            start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000.0);
            }

            // Per block of the audio thread (its dspTime), the generators' times added.
            var sums = new Dictionary<ulong, double>();
            var counts = new Dictionary<ulong, int>();
            var lines = new List<string>();
            foreach (SynthHostBase g in generators)
            {
                if (!g.TryQuery(out SynthQuery q))
                {
                    Finish(g.name + ": no instance at the end");
                    yield break;
                }
                SynthBlockRecord[] records = SynthMeasurement.ReadBlocks(q);
                var own = new List<double>(records.Length);
                foreach (SynthBlockRecord r in records)
                {
                    if (r.dspTime <= after) continue;
                    double us = SynthMeasurement.TicksToMicroseconds(r.endTicks - r.startTicks);
                    own.Add(us);
                    sums.TryGetValue(r.dspTime, out double sum);
                    sums[r.dspTime] = sum + us;
                    counts.TryGetValue(r.dspTime, out int count);
                    counts[r.dspTime] = count + 1;
                }
                SynthReport report = q.latest;
                _result.eventsLate += report.eventsLate;
                _result.eventsDropped += report.eventsDropped;
                _result.nonFiniteResets += report.nonFiniteResets;
                _result.limitedFrames += report.limitedFrames;
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} ({1}) median {2:F0} us, p99 {3:F0} us, late {4}",
                    g.name, g.GetType().Name, SynthMeasurement.Percentile(own, 50), SynthMeasurement.Percentile(own, 99), report.eventsLate));
            }
            var together = new List<double>(sums.Count);
            foreach (KeyValuePair<ulong, double> kv in sums)
                if (counts[kv.Key] == generators.Length) together.Add(kv.Value);
            _result.blocks = together.Count;
            _result.perGenerator = lines.ToArray();
            if (together.Count == 0)
            {
                Finish("no block in which every generator rendered");
                yield break;
            }
            _result.togetherMedianUs = SynthMeasurement.Percentile(together, 50);
            _result.togetherP99Us = SynthMeasurement.Percentile(together, 99);
            _result.togetherMaxUs = Max(together);
            _result.togetherMedianPercent = 100 * _result.togetherMedianUs / _result.blockPeriodUs;
            _result.togetherP99Percent = 100 * _result.togetherP99Us / _result.blockPeriodUs;
            _result.framesMedianMs = SynthMeasurement.Percentile(frames, 50);
            _result.framesP99Ms = SynthMeasurement.Percentile(frames, 99);
            _result.framesMaxMs = Max(frames);
            _result.withinBudget = _result.togetherMedianPercent <= 20 && _result.togetherP99Percent < 50;
            Finish(_result.eventsLate > 0 ? "events late" : _result.nonFiniteResets > 0 ? "non-finite samples" : null);
        }

        static bool AllStarted(SynthHostBase[] generators)
        {
            foreach (SynthHostBase g in generators) if (g.StreamFrame < 0) return false;
            return true;
        }

        static double Max(List<double> values)
        {
            double m = double.NaN;
            foreach (double v in values) m = double.IsNaN(m) ? v : Math.Max(m, v);
            return m;
        }

        void Finish(string failure)
        {
            if (!string.IsNullOrEmpty(failure)) _result.failure = failure;
            SceneSoundMeasurementResult r = _result;
            string line = string.Format(CultureInfo.InvariantCulture,
                "{0} {1} {2}{22}: {3} generators, {4} blocks of {5} frames at {6} Hz ({7:F0} us); together median {8:F0} us ({9:F1} %), p99 {10:F0} us ({11:F1} % of the period), max {12:F0} us; frames median {13:F1} ms, p99 {14:F1} ms, max {15:F1} ms; late {16}, dropped {17}, non-finite {18}, limited frames {19}; within budget {20}{21}",
                r.label, SceneArgument, r.scene, r.generators, r.blocks, r.bufferFrames, r.sampleRate, r.blockPeriodUs,
                r.togetherMedianUs, r.togetherMedianPercent, r.togetherP99Us, r.togetherP99Percent, r.togetherMaxUs,
                r.framesMedianMs, r.framesP99Ms, r.framesMaxMs, r.eventsLate, r.eventsDropped, r.nonFiniteResets, r.limitedFrames,
                r.withinBudget, string.IsNullOrEmpty(r.failure) ? "" : "; FAILED: " + r.failure,
                r.energy >= 0f ? string.Format(CultureInfo.InvariantCulture, " at energy {0:F2}", r.energy) : "");
            Debug.Log(line);
            if (r.perGenerator != null) foreach (string g in r.perGenerator) Debug.Log(r.label + " " + r.scene + " generator: " + g);
            try
            {
                string folder = Path.Combine(Application.persistentDataPath, "Measurements");
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, string.Format(CultureInfo.InvariantCulture, "{0}-{1}-{2:yyyyMMdd-HHmmss}.json", r.label, r.scene, DateTime.UtcNow));
                File.WriteAllText(file, JsonUtility.ToJson(r, true));
                Debug.Log(r.label + " " + r.scene + ": written to " + file);
            }
            catch (Exception e)
            {
                Debug.LogError(r.label + " " + r.scene + ": the result could not be written: " + e.Message);
            }
            if (quitWhenDone) Application.Quit(string.IsNullOrEmpty(r.failure) && r.withinBudget ? 0 : 1);
        }

        /// <summary>The player's argument naming the scene to measure, beside <see cref="SynthMeasurement.CommandLineArgument"/>.</summary>
        public const string SceneArgument = SynthMeasurement.SceneArgument;
        /// <summary>Optional with <see cref="SceneArgument"/>: the energy, 0 to 1, to measure an environment at.</summary>
        public const string EnergyArgument = "-soundEnergy";

        /// <summary>In a player, <c>-soundMeasure &lt;seconds&gt; -soundScene &lt;name&gt;</c> measures that scene and quits.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FromCommandLine()
        {
            if (Application.isEditor) return;
            string[] args = Environment.GetCommandLineArgs();
            string scene = ArgumentAfter(args, SceneArgument);
            if (string.IsNullOrEmpty(scene) || scene == SynthMeasurement.MeasuredScene) return;
            float requested = 60f;
            if (float.TryParse(ArgumentAfter(args, SynthMeasurement.CommandLineArgument), NumberStyles.Float, CultureInfo.InvariantCulture, out float s)) requested = s;
            var go = new GameObject("Scene Sound Measurement");
            DontDestroyOnLoad(go);
            var measurement = go.AddComponent<SceneSoundMeasurement>();
            measurement.sceneName = scene;
            measurement.seconds = Math.Max(MinSeconds, requested);
            if (float.TryParse(ArgumentAfter(args, EnergyArgument), NumberStyles.Float, CultureInfo.InvariantCulture, out float e)) measurement.energy = e;
            string label = ArgumentAfter(args, SynthMeasurement.LabelArgument);
            if (!string.IsNullOrEmpty(label)) measurement.label = label;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}: measuring for {3:F0} s", measurement.label, SceneArgument, scene, measurement.seconds));
            measurement.StartMeasurement();
        }

        static string ArgumentAfter(string[] args, string name)
        {
            int at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }
    }
}
