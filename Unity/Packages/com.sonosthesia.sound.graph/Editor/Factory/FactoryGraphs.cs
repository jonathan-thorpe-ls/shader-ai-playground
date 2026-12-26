// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.9, M12).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// The twelve graphs that come with the package, each with patches of its own. They are written
    /// here and drawn into files by <see cref="Write"/>, so a change to one is made here; to change
    /// one in its window, copy the file first.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static partial class FactoryGraphs
    {
        const string Root = "Packages/com.sonosthesia.sound.graph/Factory";
        public const string Folder = Root + "/Graphs", PatchFolder = Root + "/Patches";

        /// <summary>Each graph by its file's name: the two that check the engine, those that play notes, the drones, the effects.</summary>
        public static readonly IReadOnlyList<(string name, Func<SoundGraphModel> draw)> All = new (string, Func<SoundGraphModel>)[]
        {
            ("SubtractiveVoice", SubtractiveVoice), ("ModularVoice", ModularVoice),
            ("TouchFm", TouchFm), ("PluckedLoop", PluckedLoop), ("StruckBody", StruckBody), ("CrossedChains", CrossedChains), ("StepGates", StepGates),
            ("SlowNetwork", SlowNetwork), ("WindAndVoices", WindAndVoices),
            ("DuckingDelay", DuckingDelay), ("SpiralShift", SpiralShift), ("BreathingRoom", BreathingRoom),
        };

        public static IEnumerable<string> Names => All.Select(g => g.name);
        public static string PathOf(string name) => Folder + "/" + name + "." + SoundGraphDrawing.Extension;
        public static SoundGraphAsset Load(string name) => AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(PathOf(name));

        /// <summary>A graph as it is written here.</summary>
        public static SoundGraphModel Draw(string name)
        {
            SoundGraphModel g = All.First(a => a.name == name).draw();
            g.name = name;
            return g;
        }

        /// <summary>The files of a graph's patches, in the order of their names.</summary>
        public static string[] PatchFiles(string name) => Directory.Exists(PatchFolder + "/" + name) ? Directory.GetFiles(PatchFolder + "/" + name, "*.json").Select(f => f.Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal).ToArray() : Array.Empty<string>();

        public static SynthPatch[] Patches(string name) => PatchFiles(name).Select(f => SynthPatch.FromJson(File.ReadAllText(f))).ToArray();

        /// <summary>Writes every graph and patch again. A file that is there is changed in place, so what refers to it still does.</summary>
        [MenuItem("Sonosthesia/Sound/Graphs/Write Factory Graphs")]
        public static void Write()
        {
            Directory.CreateDirectory(Folder);
            foreach ((string name, _) in All)
            {
                SoundGraphFiles.Rewrite(PathOf(name), Draw(name));
                Directory.CreateDirectory(PatchFolder + "/" + name);
                foreach (SynthPatch patch in PatchesOf(name)) File.WriteAllText(PatchFolder + "/" + name + "/" + patch.name.Replace(" ", "") + ".json", patch.ToJson() + "\n");
            }
            AssetDatabase.Refresh();
            Debug.Log("FactoryGraphs: wrote " + All.Count + " graphs");
        }

        // ------------------------------------------------------------------ how they are written

        /// <summary>What an input or option is given: a number, a text, or a wire.</summary>
        readonly struct Given
        {
            public readonly float number;
            public readonly string text;
            public readonly SoundGraphPort? wire;

            Given(float number, string text, SoundGraphPort? wire)
            {
                this.number = number;
                this.text = text;
                this.wire = wire;
            }

            public static implicit operator Given(float v) => new Given(v, null, null);
            public static implicit operator Given(string v) => new Given(0f, v, null);
            public static implicit operator Given(SoundGraphPort v) => new Given(0f, null, v);
            /// <summary>A node stands for its first output.</summary>
            public static implicit operator Given(SoundGraphNode n) => new Given(0f, null, n[SoundNodeCatalogue.Of(n.type).outputs[0].id]);
        }

        /// <summary>A graph while it is written: each node with all that it is given, in one line.</summary>
        sealed class Sketch
        {
            public readonly SoundGraphModel model = new SoundGraphModel();

            public SoundGraphNode Node(string type, string id, params (string name, Given value)[] given)
            {
                SoundGraphNode node = model.Add(type, id);
                foreach ((string name, Given v) in given) Give(node, name, v);
                return node;
            }

            public void Give(SoundGraphNode node, string name, Given v)
            {
                if (v.wire.HasValue) model.Connect(v.wire.Value, node[name]);
                else if (v.text != null) node.Set(name, v.text);
                else node.Set(name, v.number);
            }

            /// <summary>A knob: a value of the panel and the patches.</summary>
            public SoundGraphNode Knob(string name, string group, float min, float max, float start, ParamUnit unit = ParamUnit.None, ParamTaper taper = ParamTaper.Linear, bool perNote = false)
            {
                SoundGraphNode node = model.Add("Parameter", name).Set("Name", name).Set("Group", group).Set("Minimum", min).Set("Maximum", max).Set("Default", start);
                if (unit != ParamUnit.None) node.Set("Unit", (float)unit);
                if (taper != ParamTaper.Linear) node.Set("Taper", (float)taper);
                return perNote ? node.Set("PerNote", 1f) : node;
            }

            public SoundGraphNode Percent(string name, string group, float start, bool perNote = false) => Knob(name, group, 0f, 1f, start, ParamUnit.Percent, perNote: perNote);
            public SoundGraphNode Hertz(string name, string group, float min, float max, float start, bool perNote = false) => Knob(name, group, min, max, start, ParamUnit.Hz, ParamTaper.Exponential, perNote);
            public SoundGraphNode Seconds(string name, string group, float min, float max, float start) => Knob(name, group, min, max, start, ParamUnit.Seconds, ParamTaper.Exponential);

            public SoundGraphNode Times(string id, Given a, Given b) => Node("Times", id, ("A", a), ("B", b));
            public SoundGraphNode Add(string id, Given a, Given b) => Node("Add", id, ("A", a), ("B", b));
            public SoundGraphNode Octaves(string id, Given hertz, Given shift) => Node("Octaves", id, ("In", hertz), ("Shift", shift));
            public SoundGraphNode Scale(string id, Given value, Given from, Given to, Given low, Given high) => Node("Scale", id, ("In", value), ("InMin", from), ("InMax", to), ("OutMin", low), ("OutMax", high));

            public SoundGraphModel Out(Given left, Given right)
            {
                Node("Output", "Output", ("Left", left), ("Right", right));
                return model;
            }
        }
    }
}
