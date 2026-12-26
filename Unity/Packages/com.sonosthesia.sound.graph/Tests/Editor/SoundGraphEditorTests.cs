// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M8 and M9).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Graph.Editor.Nodes;
using Sonosthesia.Sound.Graph.Tests;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Testing;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Editor.Tests
{
    /// <summary>The graph window's side of a sound graph: its nodes, a drawing to a model and back, the file, and where messages sit.</summary>
    public sealed class SoundGraphEditorTests
    {
        [SetUp]
        public void SetUp() => TestAssets.Begin();

        [TearDown]
        public void TearDown()
        {
            TestAssets.Clear();
            AssetDatabase.Refresh();
        }

        public static string PathOf(string name) => TestAssets.Folder + "/" + name + "." + SoundGraphDrawing.Extension;

        static SoundGraphDrawing Empty(string name = "drawing") => GraphDatabase.CreateGraph<SoundGraphDrawing>(PathOf(name));

        static SoundGraphDrawing Draw(SoundGraphModel model, string name = "drawing")
        {
            SoundGraphDrawing drawing = Empty(name);
            Assert.That(SoundGraphConvert.Fill(drawing, model), Is.Empty);
            return drawing;
        }

        // ------------------------------------------------------------------ nodes

        [Test]
        public void TheNodeClassesAreThoseOfTheCatalogue() =>
            Assert.That(File.ReadAllText(Path.GetFullPath(SoundNodeWriter.FilePath)), Is.EqualTo(SoundNodeWriter.Text()), "run Sonosthesia > Sound > Graphs > Write Node Classes");

        [Test]
        public void EveryNodeHasThePortsAndOptionsOfTheCatalogue()
        {
            SoundGraphDrawing drawing = Empty();
            foreach (SoundNodeInfo info in SoundNodeCatalogue.All)
            {
                var node = (SoundCatalogueNode)Activator.CreateInstance(SoundNodeClasses.ByType[info.id]);
                drawing.AddNode(node);
                Assert.That(node.GetInputPorts().Select(p => p.Name), Is.EqualTo(info.inputs.Select(p => p.id)), info.id);
                Assert.That(node.GetOutputPorts().Select(p => p.Name), Is.EqualTo(info.outputs.Select(p => p.id)), info.id);
                foreach (NodePortInfo p in info.inputs)
                {
                    IPort port = node.GetInputPortByName(p.id);
                    Assert.That(port.DataType, Is.EqualTo(SoundCatalogueNode.TypeOf(p.kind)), info.id + "." + p.id);
                    Assert.That(port.Tooltip, Is.Not.Empty, info.id + "." + p.id);
                    if (p.kind != PortKind.Control) continue;
                    Assert.That(port.TryGetValue(out float value), Is.True);
                    Assert.That(value, Is.EqualTo(p.spec.defaultValue), info.id + "." + p.id);
                }
                foreach (NodePortInfo p in info.outputs) Assert.That(node.GetOutputPortByName(p.id).DataType, Is.EqualTo(SoundCatalogueNode.TypeOf(p.kind)), info.id + "." + p.id);
                foreach (NodeOptionInfo o in info.options)
                {
                    INodeOption option = node.GetNodeOptionByName(o.id);
                    Assert.That(option, Is.Not.Null, info.id + "." + o.id);
                    Assert.That(option.Tooltip, Is.Not.Empty, info.id + "." + o.id);
                    if (o.kind == NodeOptionKind.Choice)
                    {
                        Assert.That(o.min, Is.EqualTo(0f), "an enum counts from 0");
                        Assert.That(Enum.GetValues(option.DataType).Length, Is.EqualTo(o.choices.Length), info.id + "." + o.id);
                    }
                    if (o.IsText) continue;
                    Assert.That(SoundOptionValues.TryRead(option, out float value), Is.True, info.id + "." + o.id);
                    Assert.That(value, Is.EqualTo(o.defaultValue), info.id + "." + o.id);
                }
                Assert.That(node.Tooltip, Is.EqualTo(info.summary));
            }
        }

        // ------------------------------------------------------------------ there and back

        static IEnumerable<TestCaseData> Models()
        {
            yield return new TestCaseData(Graphs.Instrument()).SetName("{m}(Instrument)");
            yield return new TestCaseData(Graphs.Drone()).SetName("{m}(Drone)");
            yield return new TestCaseData(Graphs.Effect()).SetName("{m}(Effect)");
            yield return new TestCaseData(Loop()).SetName("{m}(Loop)");
            yield return new TestCaseData(SoundGraphPictures.Views()).SetName("{m}(Views)");
            yield return new TestCaseData(EveryValueMoved()).SetName("{m}(EveryValueMoved)");
        }

        static SoundGraphModel Loop()
        {
            var g = new SoundGraphModel { name = "Loop" };
            SoundGraphNode noise = g.Add("PlainNoise"), mix = g.Add("Mix"), back = g.Add("Feedback", "Around").Set("Time", 0.1f), filter = g.Add("PlainFilter"), output = g.Add("Output");
            g.Connect(noise["Out"], mix["A"]).Connect(back["Out"], mix["B"]).Connect(mix["Out"], filter["In"]).Connect(filter["Out"], back["In"]);
            return g.Connect(filter["Out"], output["Left"]);
        }

        /// <summary>Every node once, with every value and option away from its default, and an id of its own.</summary>
        static SoundGraphModel EveryValueMoved()
        {
            var g = new SoundGraphModel { name = "Moved" };
            foreach (SoundNodeInfo info in SoundNodeCatalogue.All)
            {
                SoundGraphNode n = g.Add(info.id, "The " + info.id);
                foreach (NodeOptionInfo o in info.options)
                {
                    if (o.IsText) n.Set(o.id, o.kind == NodeOptionKind.Steps ? "1 -1" : o.kind == NodeOptionKind.Envelope ? "0 0; 0.1 1 0.5 hold; 1 0" : "Text of " + o.id);
                    else if (o.min < o.max) n.Set(o.id, o.defaultValue == o.max ? o.min : o.max);
                }
                foreach (NodePortInfo p in info.inputs) if (p.kind == PortKind.Control) n.Set(p.id, p.spec.defaultValue == p.spec.max ? p.spec.min : p.spec.max);
            }
            return g;
        }

        public static void AssertSame(SoundGraphModel expected, SoundGraphModel actual)
        {
            Assert.That(actual.nodes.Select(n => n.id + ": " + n.type), Is.EqualTo(expected.nodes.Select(n => n.id + ": " + n.type)));
            for (int i = 0; i < expected.nodes.Count; i++)
            {
                SoundGraphNode a = expected.nodes[i], b = actual.nodes[i];
                Assert.That(b.values.Select(v => (v.name, v.value)), Is.EquivalentTo(a.values.Select(v => (v.name, v.value))), a.id);
                Assert.That(b.texts.Select(t => (t.name, t.text)), Is.EquivalentTo(a.texts.Select(t => (t.name, t.text))), a.id);
            }
            Assert.That(actual.wires.Select(w => w.from + " > " + w.to), Is.EquivalentTo(expected.wires.Select(w => w.from + " > " + w.to)));
        }

        [TestCaseSource(nameof(Models))]
        public void AModelDrawnAndReadIsTheSame(SoundGraphModel model) => AssertSame(model, SoundGraphConvert.ToModel(Draw(model), out _));

        [TestCaseSource(nameof(Models))]
        public void ADrawingIsLaidOutToBeRead(SoundGraphModel model) => Assert.That(SoundGraphLayout.Check(Draw(model)), Is.Empty);

        /// <summary>A node by its id, for a test that edits a drawing.</summary>
        static SoundCatalogueNode Node(SoundGraphDrawing drawing, string id)
        {
            SoundGraphConvert.ToModel(drawing, out Dictionary<string, INode> nodes);
            return (SoundCatalogueNode)nodes[id];
        }

        [Test]
        public void NodesAreNamedByTheirTypeAndNumbered()
        {
            SoundGraphDrawing drawing = Empty();
            var first = new MixNode();
            var named = new MixNode();
            foreach (SoundCatalogueNode n in new[] { first, named, new MixNode() }) drawing.AddNode(n);
            named.GetNodeOptionByName(SoundCatalogueNode.IdOption).TrySetValue("Bus");
            Assert.That(SoundGraphConvert.ToModel(drawing, out _).nodes.Select(n => n.id), Is.EqualTo(new[] { "Mix", "Bus", "Mix2" }));
        }

        [Test]
        public void TheWindowsOwnConstantIsAConstant()
        {
            SoundGraphDrawing drawing = Draw(Graphs.Drone());
            IConstantNode constant = drawing.CreateConstantNode(Vector2.zero, 7f);
            Assert.That(drawing.Connect(constant.GetOutputPort(0), Node(drawing, "Oscillator").GetInputPortByName("Detune")), Is.True);
            SoundGraphCheck check = SoundGraphCheck.Of(drawing);
            Assert.That(check.Messages, Is.Empty);
            Assert.That(check.Model.Find("Constant").TryGet("Value", out float value) && value == 7f);
            Assert.That(check.Model.wires.Any(w => w.from.ToString() == "Constant.Out" && w.to.ToString() == "Oscillator.Detune"));
        }

        // ------------------------------------------------------------------ a new graph

        [Test]
        public void EachTemplateIsWholeAndOfItsKind()
        {
            foreach ((SoundGraphModel model, SoundGraphKind kind) in new[] { (SoundGraphTemplates.Instrument(), SoundGraphKind.Instrument), (SoundGraphTemplates.Drone(), SoundGraphKind.Drone), (SoundGraphTemplates.Effect(), SoundGraphKind.Effect) })
            {
                SoundGraphCheck check = SoundGraphCheck.Of(Draw(model, model.name));
                Assert.That(check.Messages, Is.Empty, model.name);
                Assert.That(check.Program.kind, Is.EqualTo(kind));
            }
        }

        [Test]
        public void TidyPlacesTheNodesAgain()
        {
            SoundGraphDrawing drawing = Draw(SoundGraphPictures.Views());
            foreach (INode n in drawing.GetNodes()) n.Position = Vector2.zero;
            Assert.That(SoundGraphLayout.Check(drawing), Is.Not.Empty);
            SoundGraphTemplates.Tidy(drawing);
            Assert.That(SoundGraphLayout.Check(drawing), Is.Empty);
        }

        // ------------------------------------------------------------------ messages

        [Test]
        public void AVariableIsRefusedOnItsNode()
        {
            SoundGraphDrawing drawing = Draw(Graphs.Drone());
            IVariableNode node = drawing.AddVariableNode(drawing.CreateVariable("speed", 1f), Vector2.zero);
            SoundGraphCheck check = SoundGraphCheck.Of(drawing);
            Assert.That(check.Program, Is.Null);
            Assert.That(check.Messages.Single().context, Is.SameAs(node));
            Assert.That(check.Messages.Single().text, Does.Contain("Parameter"));
        }

        [Test]
        public void AnErrorSitsOnThePortOrTheNodeItIsAbout()
        {
            SoundGraphModel model = Graphs.Instrument();
            model.Disconnect(model.Find("Amp")["In"]);
            model.Find("Adsr").Set("Sustain", 3f);
            model.Add("Parameter");
            model.Connect(model.Find("Parameter")["Out"], model.Find("Adsr")["Attack"]);
            SoundGraphDrawing drawing = Draw(model);
            Assert.That(SoundGraphCheck.Of(drawing).Messages.Single(m => m.isError).context, Is.SameAs(Node(drawing, "Adsr").GetInputPortByName("Sustain")));
            Node(drawing, "Adsr").GetInputPortByName("Sustain").TrySetValue(1f);
            SoundGraphCheck check = SoundGraphCheck.Of(drawing);
            Assert.That(check.Program, Is.Null);
            Assert.That(check.Messages.Where(m => m.isError).Select(m => m.context), Is.EquivalentTo(new object[] { Node(drawing, "Amp").GetInputPortByName("In"), Node(drawing, "Parameter") }));
            Assert.That(check.Messages.Single(m => ReferenceEquals(m.context, Node(drawing, "Parameter"))).text, Is.EqualTo("Name: a parameter needs a name.").IgnoreCase);
        }

        [Test]
        public void OnlyPortsOfOneKindConnect()
        {
            SoundGraphDrawing drawing = Draw(Graphs.Instrument());
            IPort sound = Node(drawing, "Oscillator").GetOutputPortByName("Out"), value = Node(drawing, "Amp").GetInputPortByName("Gain"), gate = Node(drawing, "Adsr").GetInputPortByName("Gate");
            Assert.That(drawing.IsConnectionAllowed(sound, value), Is.False);
            Assert.That(drawing.IsConnectionAllowed(sound, gate), Is.False);
            Assert.That(drawing.IsConnectionAllowed(Node(drawing, "Note").GetOutputPortByName("Gate"), gate), Is.True);
        }

        // ------------------------------------------------------------------ the file

        [TestCaseSource(nameof(Models))]
        public void AFileImportsAsTheGraphThatWasDrawn(SoundGraphModel model)
        {
            if (model.name == "Moved") UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            SoundGraphAsset asset = SoundGraphFiles.Create(PathOf(model.name), model);
            Assert.That(asset.name, Is.EqualTo(model.name));
            AssertSame(model, asset.Model);
            SoundGraphBuild direct = SoundGraphBuilder.Build(model);
            Assert.That(asset.Program == null, Is.EqualTo(direct.program == null));
            if (direct.program != null) Assert.That(JsonUtility.ToJson(asset.Program), Is.EqualTo(JsonUtility.ToJson(direct.program)), "the program a script would build");
        }

        [Test]
        public void AFileWithAnErrorSaysWhy()
        {
            SoundGraphModel model = Graphs.Drone();
            model.Disconnect(model.Find("Output")["Left"]);
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            SoundGraphAsset asset = SoundGraphFiles.Create(PathOf("broken"), model);
            Assert.That(asset.Program, Is.Null);
            Assert.That(asset.Messages, Does.Contain("Output.Left: nothing feeds it"));
        }

        [Test]
        public void ASavedEditIsImportedIntoTheSameAsset()
        {
            SoundGraphAsset asset = SoundGraphFiles.Create(PathOf("edited"), Graphs.Drone());
            int revision = asset.Revision;
            SoundGraphDrawing drawing = SoundGraphFiles.Load(PathOf("edited"));
            Node(drawing, "Oscillator").GetInputPortByName("Pitch").TrySetValue(60f);
            Assert.That(SoundGraphFiles.Save(drawing), Is.SameAs(asset), "what refers to it keeps it");
            Assert.That(asset.Revision, Is.Not.EqualTo(revision));
            Assert.That(asset.Program.cells[asset.Program.FindCell("Oscillator", "Pitch")].value, Is.EqualTo(60f));
        }

        // ------------------------------------------------------------------ the Inspector and the cost

        static string[] Inspected(SoundGraphModel model, out SoundGraphAsset asset)
        {
            asset = SoundGraphFiles.Create(PathOf("inspected"), model);
            var editor = (SoundGraphAssetEditor)UnityEditor.Editor.CreateEditor(asset, typeof(SoundGraphAssetEditor));
            try
            {
                UnityEngine.UIElements.VisualElement root = editor.CreateInspectorGUI();
                return UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(root).ToList().Select(l => l.name + ": " + l.text)
                    .Concat(UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.HelpBox>(root).ToList().Select(h => h.messageType + ": " + h.text)).ToArray();
            }
            finally { UnityEngine.Object.DestroyImmediate(editor); }
        }

        [Test]
        public void TheInspectorSaysWhatAGraphIsAndTakes()
        {
            SoundGraphModel model = Graphs.Instrument();
            model.Connect(model.Add("Parameter").Set("Name", "Colour").Set("PerNote", 1f)["Out"], model.Find("Oscillator")["Width"]);
            string all = string.Join("\n", Inspected(model, out SoundGraphAsset asset));
            Assert.That(all, Does.Contain("An instrument").And.Contain("A note takes about").And.Contain("8 notes: ").And.Contain("Parameters: Colour (per note)"));
            Assert.That(all, Does.Not.Contain("Error: "));
            Assert.That(SoundGraphCost.Of(asset.Program).CoreShare, Is.EqualTo((8f * asset.Program.voiceCost + asset.Program.sharedCost) * 48e-6f).Within(1e-6f));
        }

        [Test]
        public void TheInspectorSaysWhatIsWrong()
        {
            SoundGraphModel model = Graphs.Instrument();
            model.Disconnect(model.Find("Output")["Left"]);
            model.Disconnect(model.Find("Output")["Right"]);
            Assert.That(string.Join("\n", Inspected(model, out SoundGraphAsset asset)), Does.Contain("Error: "));
            Assert.That(asset.Program, Is.Null);
        }

        [TestCase(0.5f, false, "0.50")]
        [TestCase(-12.34f, false, "-12.3")]
        [TestCase(1500.4f, false, "1500")]
        [TestCase(1f, true, "0 dB")]
        [TestCase(0.1f, true, "-20 dB")]
        [TestCase(0f, true, "–")]
        public void ALiveValueIsShort(float value, bool isLevel, string text) => Assert.That(SoundGraphLive.Format(value, isLevel), Is.EqualTo(text));
    }
}
