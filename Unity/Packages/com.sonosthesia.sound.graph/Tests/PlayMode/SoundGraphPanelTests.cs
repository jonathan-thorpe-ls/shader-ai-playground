// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.7, M7).

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Editor;
using Sonosthesia.Sound.Graph.UI;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.UI.Tests;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.PlayTests
{
    /// <summary>The panel made from a graph, in a window and in the Inspector.</summary>
    public class SoundGraphPanelTests
    {
        readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _made) if (o != null) Object.DestroyImmediate(o);
            _made.Clear();
        }

        GraphSynthGenerator Make(SoundGraphModel m)
        {
            GraphSynthGenerator s = HostGraphs.Make(SoundGraphAsset.Create(m), x => x.playOnEnable = false);
            _made.Add(s.graph);
            _made.Add(s.gameObject);
            return s;
        }

        static VisualElement Load(TestPanel panel)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Packages/com.sonosthesia.sound.graph/Runtime/UI/SoundGraphPanel.uxml");
            Assert.That(tree, Is.Not.Null);
            VisualElement root = tree.Instantiate();
            root.style.flexGrow = 1f;
            panel.Root.Add(root);
            return root;
        }

        static SoundGraphModel Another()
        {
            SoundGraphModel m = HostGraphs.Instrument();
            m.Find("CutoffKnob").Set("Name", "Colour").Set("Group", "Tone");
            m.Find("LoudKnob").Set("Group", "Tone");
            m.Find("Envelope").Set("Name", "Shape");
            return m;
        }

        [Test]
        public void EveryParameterAndNamedEnvelopeHasAControlInItsGroup()
        {
            using var panel = new TestPanel();
            VisualElement root = Load(panel);
            GraphSynthGenerator synth = Make(HostGraphs.Instrument());
            using var binding = new SoundGraphBinding(root, synth.Host, synth);
            VisualElement groups = root.Q(SoundGraphBinding.GroupsName), envelopes = root.Q(SoundGraphBinding.EnvelopesName);
            Assert.That(groups.Children().Select(c => c.name), Is.EqualTo(new[] { "Filter", SoundGraphBinding.OtherGroup }));
            Assert.That(groups.Query<Knob>().ToList().Select(k => k.name), Is.EquivalentTo(new[] { "Cutoff", "Loudness", "ModWheel" }));
            Assert.That(root.Q("Filter").Q<Knob>().valueText, Does.Contain("Hz"));
            Assert.That(envelopes.Query<BreakpointEditor>().ToList().Select(e => (e.name, e.points)), Is.EqualTo(new[] { ("Level", 4) }));
            // Another graph: everything is made again.
            synth.graph.Take(Another());
            Assert.That(synth.Host.PlaysTheGraph, Is.True);
            Assert.That(groups.Children().Select(c => c.name), Is.EqualTo(new[] { "Tone", SoundGraphBinding.OtherGroup }));
            Assert.That(envelopes.Q<BreakpointEditor>().name, Is.EqualTo("Shape"));
            synth.SetGraph(null);
            Assert.That(root.Q(SoundGraphBinding.NothingName), Is.Not.Null);
        }

        [Test]
        public void AControlSetsItsValueAndAChangeElsewhereMovesIt()
        {
            using var panel = new TestPanel();
            VisualElement root = Load(panel);
            GraphSynthGenerator synth = Make(HostGraphs.Instrument());
            var log = new List<string>();
            using var binding = new SoundGraphBinding(root, synth.Host, synth, () => log.Add("before"), () => log.Add("after"));
            var knob = root.Q<Knob>("Cutoff");
            ParamInfo info = synth.ParameterTable[synth.Find("Cutoff")];
            knob.value = info.ToNormalised(400f);
            Assert.That(synth.GetParameterTarget(synth.Find("Cutoff")), Is.EqualTo(400f).Within(1f));
            Assert.That(log, Is.EqualTo(new[] { "before", "after" }));
            synth.TrySetParameter("Cutoff", 5000f);
            Assert.That(knob.value, Is.EqualTo(info.ToNormalised(5000f)).Within(1e-4f));
            var editor = root.Q<BreakpointEditor>("Level");
            EnvelopeShape shape = synth.Host.Envelope(0);
            shape.SetPoint(1, 0.5f, 0.25f);
            synth.Host.SetEnvelope(0, shape);
            Assert.That((editor.Model.TimeOf(1), editor.Model.LevelOf(1)), Is.EqualTo((0.5f, 0.25f)));
        }

        /// <summary>A finger on the pad sets two parameters over their ranges; a change elsewhere moves the lines; another graph has its own two.</summary>
        [Test]
        public void ThePadSetsTwoParameters()
        {
            using var panel = new TestPanel();
            VisualElement root = Load(panel);
            GraphSynthGenerator synth = Make(HostGraphs.Instrument());
            using var pad = new SoundGraphPad(root, synth.Host);
            string[] names = synth.Host.Program.parameters.Select(p => p.name).ToArray();
            Assert.That((pad.Across, pad.Up), Is.EqualTo((synth.Find(names[0]), synth.Find(names[1]))));
            pad.Choose("Cutoff", "Loudness");
            int cutoff = synth.Find("Cutoff"), loudness = synth.Find("Loudness");
            float Place(int cell) => synth.ParameterTable[cell].ToNormalised(synth.GetParameterTarget(cell));
            pad.Pad.Model.Width = 400f;
            pad.Pad.Model.Height = 200f;
            pad.Pad.Press(1, new Vector2(100f, 50f));
            Assert.That(Place(cutoff), Is.EqualTo(0.25f).Within(1e-3f));
            Assert.That(Place(loudness), Is.EqualTo(0.75f).Within(1e-3f));
            // A second finger does not pull them elsewhere.
            pad.Pad.Press(2, new Vector2(390f, 190f));
            Assert.That(Place(cutoff), Is.EqualTo(0.25f).Within(1e-3f));
            pad.Pad.Move(1, new Vector2(200f, 100f));
            pad.Flush();
            Assert.That(Place(cutoff), Is.EqualTo(0.5f).Within(1e-3f));
            pad.Pad.ReleaseAll();
            synth.Host.Set(cutoff, synth.ParameterTable[cutoff].FromNormalised(0.9f));
            pad.Flush();
            Assert.That(pad.Pad.VerticalLines, Has.Count.Zero, "the lines across are the accents");
            Assert.That(pad.Pad.HorizontalLines.Single(), Is.EqualTo(0.5f).Within(1e-3f));
            pad.Choose("Cutoff", SoundGraphPad.None);
            Assert.That((pad.Up, pad.Pad.HorizontalLines.Count), Is.EqualTo((-1, 0)));
            synth.graph.Take(Another());
            Assert.That(synth.Host.PlaysTheGraph, Is.True);
            Assert.That((pad.Across >= 0, root.Q<DropdownField>(SoundGraphPad.AcrossName).choices.Contains("Colour")), Is.EqualTo((true, true)));
        }

        /// <summary>The presets are those of the graph that is run now, with none current when it is another.</summary>
        [Test]
        public void ThePresetsFollowTheGraph()
        {
            SoundGraphAsset one = SoundGraphAsset.Create(HostGraphs.Instrument()), two = SoundGraphAsset.Create(Another());
            one.name = "One";
            two.name = "Two";
            _made.Add(one);
            _made.Add(two);
            GraphSynthGenerator synth = HostGraphs.Make(one, x => x.playOnEnable = false);
            _made.Add(synth.gameObject);
            var presets = synth.gameObject.AddComponent<SynthPresets>();
            presets.userFolderOverride = "Temp/SoundGraph/NoSuchFolder";
            foreach ((string of, string name) in new[] { ("One", "A"), ("One", "B"), ("Two", "C") })
            {
                var text = new TextAsset(new SynthPatch { name = name, instrument = GraphHost.InstrumentPrefix + of }.ToJson());
                _made.Add(text);
                presets.factoryPatches.Add(text);
            }
            int told = 0;
            presets.Changed += () => told++;
            Assert.That(presets.Library.Entries.Select(e => e.name), Is.EqualTo(new[] { "A", "B" }));
            Assert.That(presets.Select(1), Is.True);
            synth.TrySetParameter("Cutoff", 300f);
            Assert.That((presets.CurrentIndex, presets.Modified), Is.EqualTo((1, true)));
            told = 0;
            synth.SetGraph(two);
            Assert.That((told > 0, presets.CurrentIndex, presets.Modified), Is.EqualTo((true, -1, false)));
            Assert.That(presets.Library.Entries.Select(e => e.name), Is.EqualTo(new[] { "C" }));
            Assert.That(presets.Next(), Is.True);
            Assert.That(synth.CurrentPatch.name, Is.EqualTo("C"));
        }

        /// <summary>The Inspector: a control writes the component's patch, and an undo brings the value back.</summary>
        [Test]
        public void TheInspectorSetsAndUndoes()
        {
            using var panel = new TestPanel(420f, 700f);
            GraphSynthGenerator synth = Make(HostGraphs.Instrument());
            var editor = (GraphHostEditor)UnityEditor.Editor.CreateEditor(synth);
            _made.Add(editor);
            panel.Root.Add(editor.CreateInspectorGUI());
            var knob = panel.Root.Q<Knob>("Loudness");
            Undo.IncrementCurrentGroup();
            knob.value = 0.8f;
            Assert.That(synth.initialPatch.entries.Single().value, Is.EqualTo(0.8f).Within(1e-4f));
            Undo.PerformUndo();
            Assert.That(synth.initialPatch.entries, Is.Empty);
            Assert.That(synth.GetParameterTarget(synth.Find("Loudness")), Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(knob.value, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(panel.Root.Q<HelpBox>("graphProblem").style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        /// <summary>For a person or an agent to look at: the panel in a window, until <see cref="ClosePicture"/>. Called by name, not a test.</summary>
        public static string OpenPicture()
        {
            var panel = new TestPanel(1500f, 850f);
            panel.window.titleContent = new GUIContent(PictureTitle);
            VisualElement root = Load(panel);
            root.Q(className: SubtractiveSynthPanel.PanelUssClassName).AddToClassList(SubtractiveSynthPanel.ScreenUssClassName);
            GraphSynthGenerator synth = HostGraphs.Make(SoundGraphAsset.Create(HostGraphs.Instrument()), x => x.playOnEnable = false);
            synth.gameObject.hideFlags = HideFlags.HideAndDontSave;
            new SoundGraphBinding(root, synth.Host, synth);
            root.RegisterCallback<DetachFromPanelEvent>(_ => Object.DestroyImmediate(synth.gameObject));
            return PictureTitle;
        }

        const string PictureTitle = "Graph Panel Picture";

        public static int ClosePicture()
        {
            TestPanelWindow[] open = Resources.FindObjectsOfTypeAll<TestPanelWindow>();
            foreach (TestPanelWindow w in open) w.Close();
            return open.Length;
        }
    }
}
