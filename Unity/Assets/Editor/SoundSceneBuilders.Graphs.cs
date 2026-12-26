// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 9, M10 and M13).
using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Sound.Demos;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph;
using Sonosthesia.Sound.Graph.Demos;
using Sonosthesia.Sound.Graph.Editor;
using Sonosthesia.Sound.Graph.UI;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Midi;
using Sonosthesia.Sound.Unity;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Builds
{
    /// <summary>
    /// The scene that plays sound graphs (sound phase 9). Its folder is named here and not in
    /// <see cref="SoundFolders"/>, which belongs to a package that knows nothing of graphs, so it is
    /// not among <see cref="Scenes"/> either.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static partial class SoundSceneBuilders
    {
        public const string GraphFolder = SoundFolders.Scenes + "/Phase9";
        public const string GraphPlayPath = GraphFolder + "/" + SoundGraphListen.SceneName + ".unity";
        /// <summary>The graph the scene plays until it is given another: the one a new instrument starts as.</summary>
        public const string GraphPlayGraph = GraphFolder + "/FirstInstrument." + SoundGraphDrawing.Extension;
        const string GraphPlayUxml = GraphFolder + "/Demos/GraphPlay.uxml";
        /// <summary>What the effects are heard on: made of our own graphs, so that a player may hold it (Assets/Music may not be passed on).</summary>
        public const string GraphLoop = GraphFolder + "/Loop.wav";

        /// <summary>What to try with each graph of the list.</summary>
        static readonly Dictionary<string, string> GraphTexts = new Dictionary<string, string>
        {
            ["FirstInstrument"] = "The graph a new instrument starts as. Open it, press Listen, and change it while it plays.",
            ["SubtractiveVoice"] = "The subtractive synth, drawn. A place to start from.",
            ["ModularVoice"] = "A setting of the semi-modular instrument, drawn. A place to start from.",
            ["TouchFm"] = "Strike softly, then hard: the brightness follows. With MPE, slide up the key.",
            ["PluckedLoop"] = "A string: a burst of noise going round a tuned loop.",
            ["StruckBody"] = "Strike softly, then hard: the strike is folded before the body it rings.",
            ["CrossedChains"] = "Three waves in a ring, each moving the next. Hold one low note.",
            ["StepGates"] = "Hold a chord: it becomes a rhythm.",
            ["SlowNetwork"] = "Four delays that feed each other. Drag on the pad and wait.",
            ["WindAndVoices"] = "Noise as a wind, and as two voices in it. Drag on the pad.",
            ["DuckingDelay"] = "Echoes that step back while the loop plays, and come forward in its gap.",
            ["SpiralShift"] = "Echoes that climb on the left and fall on the right.",
            ["BreathingRoom"] = "A room that is large after a soft sound and small after a loud one.",
        };

        /// <summary>The graphs with their list, the panel made for the one that plays, the on-screen keys or a pad, the computer keyboard and MIDI, and a loop for the effects.</summary>
        [MenuItem("Sonosthesia/Sound/Scenes/GraphPlay")]
        public static void BuildGraphPlay()
        {
            Scene scene = NewScene();
            System.IO.Directory.CreateDirectory(GraphFolder);
            if (AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(GraphPlayGraph) == null) SoundGraphFiles.Create(GraphPlayGraph, SoundGraphTemplates.Instrument());
            if (AssetDatabase.LoadAssetAtPath<AudioClip>(GraphLoop) == null) WriteGraphLoop();
            Camera(new Vector3(0f, 0f, -10f), Quaternion.identity, DarkBackground, listener: true);
            var go = new GameObject("Graph Synth");
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<GraphSynthGenerator>();
            synth.graph = Load<SoundGraphAsset>(GraphPlayGraph);
            synth.tables = FactoryWavetables.CreateAsset();
            synth.samples = FactorySamples.CreateAsset();
            var effect = go.AddComponent<SoundGraphEffect>();
            effect.enabled = false;
            effect.tables = synth.tables;
            effect.samples = synth.samples;
            // The patches of every graph: each component offers those of the graph it runs.
            List<TextAsset> patches = FactoryGraphs.Names.SelectMany(FactoryGraphs.PatchFiles).Select(Load<TextAsset>).ToList();
            foreach (SynthHostBase host in new SynthHostBase[] { synth, effect })
            {
                var presets = go.AddComponent<SynthPresets>();
                presets.host = host;
                presets.factoryPatches = new List<TextAsset>(patches);
            }
            go.AddComponent<ComputerKeyboardInput>().synth = synth;
            go.AddComponent<MidiSynthInput>().synth = synth;

            var panel = new GameObject("Graph Panel");
            var renderer = panel.AddComponent<PanelRenderer>();
            renderer.panelSettings = Load<PanelSettings>(ScreenPanelSettings);
            renderer.visualTreeAsset = Load<VisualTreeAsset>(GraphPlayUxml);
            var shown = panel.AddComponent<SoundGraphPanel>();
            shown.source = synth;
            var play = panel.AddComponent<GraphPlay>();
            play.synth = synth;
            play.effect = effect;
            play.panel = shown;
            play.loop = Load<AudioClip>(GraphLoop);
            play.entries.Add(Entry("FirstInstrument", synth.graph));
            foreach (string name in FactoryGraphs.Names) play.entries.Add(Entry(name, FactoryGraphs.Load(name)));
            if (!EditorSceneManager.SaveScene(scene, GraphPlayPath)) throw new InvalidOperationException("Could not save " + GraphPlayPath);
            Debug.Log("SoundSceneBuilders: built " + GraphPlayPath);
        }

        static GraphEntry Entry(string name, SoundGraphAsset graph)
        {
            if (graph == null) throw new InvalidOperationException("no graph " + name + ": use Sonosthesia > Sound > Graphs > Write Factory Graphs");
            return new GraphEntry { graph = graph, label = ObjectNames.NicifyVariableName(name), text = GraphTexts[name] };
        }

        /// <summary>Four bars at 120 of a rhythm, a bass and a line, played by three of the graphs, with nothing in the last bar but what rings. What rings over the end is at the start.</summary>
        static void WriteGraphLoop()
        {
            const int Sr = PatchRenderer.SampleRate, Frames = 8 * Sr;
            float[] left = new float[2 * Frames], right = new float[2 * Frames];
            WavetableSet tables = FactoryWavetables.CreateInMemory();
            SampleSet samples = FactorySamples.CreateInMemory();
            void Add(string graph, string patch, float level, params (float beat, float beats, float pitch, float velocity)[] notes)
            {
                using var player = new SoundGraphPlayer(FactoryGraphs.Load(graph).Program, FactoryGraphs.Patches(graph).First(p => p.name == patch), tables, samples);
                var events = new List<SynthEvent>();
                // Twice, and the second time is kept: it has what rings over the end of the first.
                for (int pass = 0, id = 1; pass < 2; pass++)
                    foreach ((float beat, float beats, float pitch, float velocity) in notes)
                    {
                        long start = pass * Frames + (long)(beat * Sr / 2);
                        events.Add(SynthEvent.NoteOn(start, id, pitch, velocity));
                        events.Add(SynthEvent.NoteOff(start + (long)(beats * Sr / 2), id++));
                    }
                float[] l = new float[2 * Frames], r = new float[2 * Frames];
                player.Render(events, l, r);
                for (int i = 0; i < l.Length; i++)
                {
                    left[i] += level * l[i];
                    right[i] += level * r[i];
                }
            }
            try
            {
                Add("StepGates", "Dry Machine", 1f, (0f, 11.5f, 48f, 0.8f), (0f, 11.5f, 60f, 0.7f));
                Add("SubtractiveVoice", "Round Bass", 0.8f, (0f, 1.5f, 36f, 0.9f), (3f, 0.8f, 36f, 0.7f), (4f, 1.5f, 32f, 0.9f), (7f, 0.8f, 34f, 0.7f), (8f, 1.5f, 36f, 0.9f), (11f, 0.8f, 43f, 0.8f));
                Add("StruckBody", "Soft Marimba", 0.8f, (1f, 0.5f, 72f, 0.6f), (2.5f, 0.5f, 75f, 0.8f), (5f, 0.5f, 79f, 0.6f), (6.5f, 0.5f, 77f, 0.8f), (9f, 0.5f, 75f, 0.6f), (10f, 0.5f, 72f, 0.8f), (11f, 0.5f, 67f, 0.9f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tables);
                UnityEngine.Object.DestroyImmediate(samples);
            }
            left = left.Skip(Frames).ToArray();
            right = right.Skip(Frames).ToArray();
            float peak = Mathf.Max(left.Max(Mathf.Abs), right.Max(Mathf.Abs));
            for (int i = 0; i < Frames; i++)
            {
                left[i] *= 0.6f / peak;
                right[i] *= 0.6f / peak;
            }
            WavWriter.WriteStereoFloat(GraphLoop, left, right, Sr);
            AssetDatabase.ImportAsset(GraphLoop, ImportAssetOptions.ForceSynchronousImport);
        }
    }
}
