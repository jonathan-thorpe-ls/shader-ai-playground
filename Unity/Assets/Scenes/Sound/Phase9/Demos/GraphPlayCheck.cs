// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 9, M13), after SceneSoundMeasurement.cs.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Measure;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Demos
{
    /// <summary>One graph, as <see cref="GraphPlayCheck"/> found it.</summary>
    [Serializable]
    public sealed class GraphPlayCheckLine
    {
        public string graph, patch;
        public bool plays;
        /// <summary>The loudest sample as the graph is drawn, and with a patch.</summary>
        public float peak, patchPeak;
        /// <summary>The median time of a block, in per cent of the time it lasts.</summary>
        public double percent;
        public int blocks;
        public long late, dropped, notFinite;
        public string failure = "";
    }

    [Serializable]
    public sealed class GraphPlayCheckResult
    {
        public bool passed, inEditor;
        public string unity = "", processor = "";
        public int sampleRate, bufferFrames;
        public List<GraphPlayCheckLine> lines = new List<GraphPlayCheckLine>();
    }

    /// <summary>
    /// Plays every graph of the GraphPlay scene in turn, as it is drawn and then with a patch, and says
    /// which were not heard, were late or were not finite. A player started with
    /// <c>-graphCheck &lt;file&gt;</c> does it by itself, writes the result there as JSON and quits, with 1 for a
    /// failure; a test does it in the Editor. About two seconds a graph.
    /// </summary>
    public sealed class GraphPlayCheck : MonoBehaviour
    {
        public const string Argument = "-graphCheck";
        /// <summary>Quieter than this, about -50 dB, nothing was heard.</summary>
        public const float Heard = 0.003f;

        /// <summary>What <c>captureBlocks</c> of the two components is to be before the scene starts: over three minutes of blocks of 256.</summary>
        public const int Blocks = 40000;

        /// <summary>Whether this player was started to check itself.</summary>
        public static bool IsAsked => !Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), Argument) >= 0;

        public GraphPlayCheckResult Result { get; private set; }
        public bool Finished { get; private set; }

        public IEnumerator Run(GraphPlay scene)
        {
            AudioConfiguration audio = AudioSettings.GetConfiguration();
            Result = new GraphPlayCheckResult { inEditor = Application.isEditor, unity = Application.unityVersion, processor = SystemInfo.processorType, sampleRate = audio.sampleRate, bufferFrames = audio.dspBufferSize };
            yield return Wait(0.5f);
            bool passed = scene.entries.Count > 0;
            foreach (GraphEntry entry in scene.entries)
            {
                var line = new GraphPlayCheckLine { graph = entry.graph != null ? entry.graph.name : "" };
                Result.lines.Add(line);
                yield return Of(scene, entry, line);
                passed &= line.failure.Length == 0;
            }
            Result.passed = passed;
            Finished = true;
        }

        static IEnumerator Of(GraphPlay scene, GraphEntry entry, GraphPlayCheckLine line)
        {
            if (entry.graph == null || entry.graph.Program == null)
            {
                line.failure = "no program";
                yield break;
            }
            scene.Choose(entry.graph);
            bool isEffect = entry.graph.Program.kind == SoundGraphKind.Effect, notes = entry.graph.Program.kind == SoundGraphKind.Instrument;
            SynthHostBase host = isEffect ? scene.effect : scene.synth;
            // The one before fades, and what it left sounding ends.
            yield return Wait(0.3f);
            SynthReport before = host.LatestReport;
            var held = new List<int>();
            void Hold()
            {
                if (notes) foreach (float pitch in new[] { 48f, 55f, 63f }) held.Add(scene.synth.NoteOn(pitch, 0.8f));
            }
            void LetGo()
            {
                foreach (int id in held) scene.synth.NoteOff(id);
                held.Clear();
            }
            ulong from = LastBlock(host);
            long cursor = 0;
            host.ReadPeaks(ref cursor, out _, out _, out _);
            Hold();
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 1.1f)
            {
                yield return null;
                line.peak = Mathf.Max(line.peak, Peak(host, ref cursor));
            }
            line.percent = Cost(host, from, out line.blocks);
            LetGo();

            SynthPresets presets = PresetsOf(host);
            if (presets != null && presets.Library.Entries.Count > 0 && presets.Select(0))
            {
                line.patch = presets.CurrentName;
                yield return Wait(0.15f);
                host.ReadPeaks(ref cursor, out _, out _, out _);
                Hold();
                start = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - start < 0.8f)
                {
                    yield return null;
                    line.patchPeak = Mathf.Max(line.patchPeak, Peak(host, ref cursor));
                }
                LetGo();
            }

            SynthReport after = host.LatestReport;
            // Choosing what the source plays begins a new instance, which counts from nothing.
            line.late = after.eventsLate >= before.eventsLate ? after.eventsLate - before.eventsLate : after.eventsLate;
            line.dropped = after.eventsDropped >= before.eventsDropped ? after.eventsDropped - before.eventsDropped : after.eventsDropped;
            line.notFinite = after.nonFiniteResets >= before.nonFiniteResets ? after.nonFiniteResets - before.nonFiniteResets : after.nonFiniteResets;
            line.plays = isEffect ? scene.effect.Host.PlaysTheGraph : scene.synth.Host.PlaysTheGraph;
            line.failure = !line.plays ? "it does not play"
                : line.peak < Heard ? "nothing was heard"
                : line.patch != null && line.patchPeak < Heard ? "nothing was heard with a patch"
                : line.late > 0 ? "events were late"
                : line.dropped > 0 ? "events were dropped"
                : line.notFinite > 0 ? "it was not finite"
                : line.blocks == 0 ? "no block was timed" : "";
        }

        static float Peak(SynthHostBase host, ref long cursor) => host.ReadPeaks(ref cursor, out float left, out float right, out _) ? Mathf.Max(left, right) : 0f;

        static SynthPresets PresetsOf(SynthHostBase host)
        {
            foreach (SynthPresets p in host.GetComponents<SynthPresets>()) if (p.Generator == host) return p;
            return null;
        }

        static ulong LastBlock(SynthHostBase host)
        {
            if (!host.TryQuery(out SynthQuery q)) return 0;
            SynthBlockRecord[] blocks = SynthMeasurement.ReadBlocks(q);
            return blocks.Length > 0 ? blocks[blocks.Length - 1].dspTime : 0;
        }

        static double Cost(SynthHostBase host, ulong after, out int count)
        {
            count = 0;
            if (!host.TryQuery(out SynthQuery q)) return 0;
            var times = new List<double>();
            foreach (SynthBlockRecord b in SynthMeasurement.ReadBlocks(q))
                if (b.dspTime > after) times.Add(SynthMeasurement.TicksToMicroseconds(b.endTicks - b.startTicks));
            count = times.Count;
            AudioConfiguration audio = AudioSettings.GetConfiguration();
            return count > 0 ? 100 * SynthMeasurement.Percentile(times, 50) / (audio.dspBufferSize * 1e6 / audio.sampleRate) : 0;
        }

        static IEnumerator Wait(float seconds)
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds) yield return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FromCommandLine()
        {
            if (Application.isEditor) return;
            string[] arguments = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(arguments, Argument);
            if (at < 0 || at + 1 >= arguments.Length) return;
            var scene = FindAnyObjectByType<GraphPlay>();
            if (scene == null)
            {
                Debug.LogError(Argument + ": no GraphPlay in the scene");
                Application.Quit(1);
                return;
            }
            var check = scene.gameObject.AddComponent<GraphPlayCheck>();
            check.StartCoroutine(check.RunAndQuit(scene, arguments[at + 1]));
        }

        IEnumerator RunAndQuit(GraphPlay scene, string file)
        {
            yield return Run(scene);
            File.WriteAllText(file, JsonUtility.ToJson(Result, true));
            foreach (GraphPlayCheckLine l in Result.lines) Debug.Log(Text(l));
            Application.Quit(Result.passed ? 0 : 1);
        }

        public static string Text(GraphPlayCheckLine l) => string.Format(CultureInfo.InvariantCulture, "{0}: peak {1:F3}, {2} {3:F3}, {4:F2} % of a core in {5} blocks, late {6} {7}", l.graph, l.peak, l.patch ?? "no patch", l.patchPeak, l.percent, l.blocks, l.late, l.failure);
    }
}
