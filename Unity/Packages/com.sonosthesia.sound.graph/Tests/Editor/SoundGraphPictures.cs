// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M8).

using System;
using System.IO;
using System.Linq;
using Sonosthesia.Sound.Graph.Tests;
using Sonosthesia.Testing;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.Editor.Tests
{
    /// <summary>Opens a drawing in its window for a picture taken from the command line, which cannot be done while a test runs.</summary>
    public static class SoundGraphPictures
    {
        static string PicturePath => SoundGraphEditorTests.PathOf("Picture");

        public static string Open(string what, float width, float height)
        {
            TestAssets.Begin();
            if (what == "part" || what == "with part") return OpenPart(what == "part", width, height);
            SoundGraphModel model = what switch
            {
                "drone" => Graphs.Drone(),
                "instrument" => Graphs.Instrument(),
                "new instrument" => SoundGraphTemplates.Instrument(),
                "new drone" => SoundGraphTemplates.Drone(),
                "new effect" => SoundGraphTemplates.Effect(),
                "views" => Views(),
                "every" => Every(),
                _ => FactoryGraphs.Names.Contains(what) ? FactoryGraphs.Draw(what) : Graphs.Around(what, true)
            };
            SoundGraphFiles.Create(PicturePath, model);
            return Show(width, height);
        }

        /// <summary>The template of a part, or an instrument that has it before its Amp.</summary>
        static string OpenPart(bool itself, float width, float height)
        {
            string part = itself ? PicturePath : SoundGraphEditorTests.PathOf("Filter Part");
            SoundGraphFiles.CreatePart(part);
            if (itself) return Show(width, height);
            SoundGraphDrawing whole = GraphDatabase.CreateGraph<SoundGraphDrawing>(PicturePath);
            SoundGraphConvert.Fill(whole, SoundGraphTemplates.Instrument());
            ISubgraphNode used = whole.AddSubgraphNode(SoundGraphFiles.Load(part), Vector2.zero);
            IPort amp = SoundGraphCheck.Of(whole).Nodes["Amp"].GetInputPortByName("In"), osc = amp.FirstConnectedPort;
            whole.Disconnect(osc, amp);
            whole.Connect(osc, used.GetInputPort(0));
            whole.Connect(used.GetOutputPort(0), amp);
            SoundGraphLayout.Apply(whole);
            SoundGraphFiles.Save(whole);
            return Show(width, height);
        }

        static string Show(float width, float height)
        {
            AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(PicturePath));
            EditorWindow window = Shown();
            if (window == null) return "no window";
            window.position = new Rect(60f, 60f, width, height);
            return window.titleContent.text;
        }

        /// <summary>An instrument that uses each view: a drawn envelope, steps, a wavetable, a loop.</summary>
        public static SoundGraphModel Views()
        {
            var g = new SoundGraphModel { name = "Views" };
            SoundGraphNode note = g.Add("Note"), wave = g.Add("Wave"), steps = g.Add("Modulator").Set("Kind", 1f).Set("Rate", 4f).Set("Steps", "1 0.2 -0.5 0.7 0 -1 0.4 0.1"), envelope = g.Add("Envelope").Set("Points", "0 0; 0.02 1; 0.3 0.4 0.5 hold; 0.8 0 0.3");
            SoundGraphNode octaves = g.Add("Octaves").Set("In", 800f), filter = g.Add("PlainFilter"), mix = g.Add("Mix"), back = g.Add("Feedback").Set("Gain", 0.5f), amp = g.Add("Amp"), voices = g.Add("VoiceMix"), output = g.Add("Output");
            g.Connect(note["Pitch"], wave["Pitch"]).Connect(steps["Out"], octaves["Shift"]).Connect(octaves["Out"], filter["Cutoff"]).Connect(wave["Out"], filter["In"]);
            g.Connect(filter["Out"], mix["A"]).Connect(back["Out"], mix["B"]).Connect(mix["Out"], back["In"]).Connect(mix["Out"], amp["In"]).Connect(envelope["Out"], amp["Gain"]);
            return g.Connect(amp["Out"], voices["Left"]).Connect(voices["Left"], output["Left"]).Connect(voices["Right"], output["Right"]);
        }

        /// <summary>Every node of the catalogue, once, to compare the sizes that the layout expects.</summary>
        static SoundGraphModel Every()
        {
            var g = new SoundGraphModel { name = "Every" };
            foreach (SoundNodeInfo info in SoundNodeCatalogue.All) g.Add(info.id);
            g.Add("Modulator").Set("Kind", 1f);
            return g;
        }

        /// <summary>The window of the picture; other graphs may be open, and are left alone.</summary>
        public static EditorWindow Shown() => Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(w => w is IGraphWindow { Graph: SoundGraphDrawing d } && GraphDatabase.GetGraphAssetPath(d) == PicturePath);

        /// <summary>The nodes drawn otherwise than the layout expects: taller by 4, or wider.</summary>
        public static string Sizes()
        {
            var window = (IGraphWindow)Shown();
            var b = new System.Text.StringBuilder();
            System.Collections.Generic.List<VisualElement> drawn = Shown().rootVisualElement.Query(className: "ge-node").ToList();
            float widest = 0f;
            foreach (INode n in window.Graph.GetNodes())
            {
                Vector2 estimate = SoundGraphLayout.EstimateSize(n);
                VisualElement e = drawn.OrderBy(x => (x.layout.position - n.Position).sqrMagnitude).First();
                if (e.layout.width > widest) widest = e.layout.width;
                if (Mathf.Abs(e.layout.height - estimate.y) > 4f || e.layout.width > estimate.x) b.Append(n.GetType().Name).Append(": expected ").Append(estimate).Append(", drawn ").Append(e.layout.size).Append('\n');
            }
            return b + "widest " + widest + ", " + drawn.Count + " nodes";
        }

        public static int Close()
        {
            int closed = 0;
            for (EditorWindow w = Shown(); w != null && closed < 10; w = Shown(), closed++) w.Close();
            TestAssets.Clear();
            AssetDatabase.Refresh();
            return closed;
        }
    }
}
