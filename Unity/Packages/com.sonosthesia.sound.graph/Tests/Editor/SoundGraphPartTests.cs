// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M11).

using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Graph.Editor.Nodes;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Testing;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;
using GtGraph = Unity.GraphToolkit.Editor.Graph;

namespace Sonosthesia.Sound.Graph.Editor.Tests
{
    /// <summary>Parts: a graph as a node of another is the same as its nodes drawn there.</summary>
    public sealed class SoundGraphPartTests
    {
        [SetUp]
        public void SetUp() => TestAssets.Begin();

        [TearDown]
        public void TearDown()
        {
            TestAssets.Clear();
            AssetDatabase.Refresh();
        }

        static string PathOf(string name) => SoundGraphEditorTests.PathOf(name);

        static SoundGraphDrawing Part(string name = "Filter")
        {
            SoundGraphFiles.CreatePart(PathOf(name));
            return SoundGraphFiles.Load(PathOf(name));
        }

        static IPort In(ISubgraphNode node, string name) => node.GetInputPorts().Single(p => p.DisplayName == name);
        static IPort Out(ISubgraphNode node, string name) => node.GetOutputPorts().Single(p => p.DisplayName == name);
        static T The<T>(GtGraph g) where T : INode => g.GetNodes().OfType<T>().Single();

        /// <summary>The smallest instrument, with a part between its oscillator and its amp.</summary>
        static SoundGraphDrawing Main(SoundGraphDrawing part, out ISubgraphNode node, string name = "main")
        {
            SoundGraphDrawing d = GraphDatabase.CreateGraph<SoundGraphDrawing>(PathOf(name));
            Assert.That(SoundGraphConvert.Fill(d, SoundGraphTemplates.Instrument()), Is.Empty);
            node = d.AddSubgraphNode(part, Vector2.zero);
            Insert(d, node);
            return d;
        }

        static void Insert(SoundGraphDrawing d, ISubgraphNode node)
        {
            IPort amp = The<AmpNode>(d).GetInputPortByName("In"), before = amp.FirstConnectedPort;
            d.Disconnect(before, amp);
            Assert.That(d.Connect(before, In(node, "In")) && d.Connect(Out(node, "Out"), amp), Is.True);
        }

        static SoundGraphModel Flat(float cutoff)
        {
            SoundGraphModel m = SoundGraphTemplates.Instrument();
            SoundGraphNode filter = m.Add("PlainFilter", "Filter/PlainFilter"), held = m.Add("Constant", "Filter:Cutoff").Set("Value", cutoff);
            return m.Connect(m.Find("Oscillator")["Out"], filter["In"]).Connect(held["Out"], filter["Cutoff"]).Connect(filter["Out"], m.Find("Amp")["In"]);
        }

        static string[] Errors(SoundGraphCheck c) => c.Messages.Where(m => m.isError).Select(m => m.text).ToArray();

        [Test]
        public void APartIsTheSameAsItsNodesDrawnThere()
        {
            SoundGraphDrawing main = Main(Part(), out ISubgraphNode node);
            Assert.That(In(node, "Cutoff").TrySetValue(700f), Is.True);
            SoundGraphCheck check = SoundGraphCheck.Of(main);
            Assert.That(check.Messages, Is.Empty);
            SoundGraphEditorTests.AssertSame(Flat(700f), check.Model);
            Assert.That(check.Program.SameShape(SoundGraphBuilder.Build(Flat(700f)).program), Is.True);
        }

        [Test]
        public void ANumberMovedOnAPartIsNoOtherProgram()
        {
            SoundGraphDrawing main = Main(Part(), out ISubgraphNode node);
            SoundProgram before = SoundGraphCheck.Of(main).Program;
            In(node, "Cutoff").TrySetValue(300f);
            Assert.That(SoundGraphCheck.Of(main).Program.SameShape(before), Is.True);
        }

        [Test]
        public void AnInputOfAPartTakesAWire()
        {
            SoundGraphDrawing main = Main(Part(), out ISubgraphNode node);
            var octaves = new OctavesNode();
            main.AddNode(octaves);
            main.Connect(octaves.GetOutputPortByName("Out"), In(node, "Cutoff"));
            SoundGraphModel m = SoundGraphCheck.Of(main).Model;
            Assert.That(m.wires.Select(w => w.from + " > " + w.to), Has.Member("Octaves.Out > Filter/PlainFilter.Cutoff"));
            Assert.That(m.nodes.Any(n => n.type == "Constant"), Is.False);
        }

        [Test]
        public void APartUsedTwiceIsTwo()
        {
            SoundGraphDrawing part = Part(), main = Main(part, out ISubgraphNode first);
            ISubgraphNode second = main.AddSubgraphNode(part, Vector2.zero);
            Insert(main, second);
            In(second, "Cutoff").TrySetValue(200f);
            SoundGraphCheck check = SoundGraphCheck.Of(main);
            Assert.That(check.Messages, Is.Empty);
            Assert.That(check.Model.nodes.Select(n => n.id), Is.SupersetOf(new[] { "Filter/PlainFilter", "Filter2/PlainFilter", "Filter:Cutoff", "Filter2:Cutoff" }));
            Assert.That(check.Model.Find("Filter2:Cutoff").TryGet("Value", out float value) ? value : 0f, Is.EqualTo(200f));
            Assert.That(check.Model.wires.Select(w => w.from + " > " + w.to), Has.Member("Filter/PlainFilter.Out > Filter2/PlainFilter.In"));
        }

        [Test]
        public void APartInAPartAndOneInsideTheFile()
        {
            SoundGraphDrawing outer = Part("Outer"), inner = Part("Inner");
            ISubgraphNode deep = outer.AddSubgraphNode(inner, Vector2.zero);
            var filter = The<PlainFilterNode>(outer);
            IVariableNode end = outer.GetNodes().OfType<IVariableNode>().Single(v => v.Variable.Name == "Out");
            outer.Disconnect(filter.GetOutputPortByName("Out"), end.GetInputPort(0));
            outer.Connect(filter.GetOutputPortByName("Out"), In(deep, "In"));
            outer.Connect(Out(deep, "Out"), end.GetInputPort(0));
            SoundGraphFiles.Save(outer);
            SoundGraphDrawing main = Main(outer, out _);
            ISubgraphNode own = main.CreateLocalSubgraphNode<SoundGraphDrawing>("Own", Vector2.zero);
            SoundGraphTemplates.Part((SoundGraphDrawing)own.GetSubgraph());
            Insert(main, own);
            SoundGraphCheck check = SoundGraphCheck.Of(main);
            Assert.That(check.Messages, Is.Empty);
            Assert.That(check.Model.nodes.Select(n => n.id), Is.SupersetOf(new[] { "Outer/PlainFilter", "Outer/Inner/PlainFilter", "Outer/Inner:Cutoff", "Own/PlainFilter" }));
            Assert.That(SoundGraphParts.IsPart(own.GetSubgraph()) && SoundGraphParts.IsPart(inner) && !SoundGraphParts.IsPart(main), Is.True);
            Assert.That(SoundGraphParts.Uses(main, inner) && !SoundGraphParts.Uses(inner, main), Is.True);
            SoundGraphAsset asset = SoundGraphFiles.Save(main);
            Assert.That(asset.Program, Is.Not.Null, asset.Messages);
            Assert.That(asset.Program.SameShape(check.Program), Is.True);
        }

        [Test]
        public void ASavedPartIsHeardInTheGraphsThatUseIt()
        {
            SoundGraphDrawing part = Part(), main = Main(part, out _);
            SoundGraphAsset asset = SoundGraphFiles.Save(main);
            Assert.That(asset.Program.FindCell("Filter/PlainFilter", "Resonance"), Is.GreaterThanOrEqualTo(0));
            The<PlainFilterNode>(part).GetInputPortByName("Resonance").TrySetValue(0.7f);
            // What is not saved is seen from the window of the whole, and not by the importer.
            Assert.That(ResonanceOf(SoundGraphCheck.Of(main).Model), Is.EqualTo(0.7f));
            AssetDatabase.ImportAsset(PathOf("main"), ImportAssetOptions.ForceUpdate);
            Assert.That(ResonanceOf(Asset("main").Model), Is.Zero);
            SoundGraphFiles.Save(part);
            AssetDatabase.Refresh();
            Assert.That(ResonanceOf(Asset("main").Model), Is.EqualTo(0.7f));
        }

        static SoundGraphAsset Asset(string name) => AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(PathOf(name));
        static float ResonanceOf(SoundGraphModel m) => m.Find("Filter/PlainFilter").TryGet("Resonance", out float v) ? v : 0f;

        [Test]
        public void BothFilesNewAtOnce()
        {
            SoundGraphFiles.Save(Main(Part("zPart"), out _, "aMain"));
            var files = new Dictionary<string, byte[]>();
            foreach (string p in new[] { PathOf("aMain"), PathOf("zPart") })
                foreach (string f in new[] { p, p + ".meta" }) files[f] = File.ReadAllBytes(f);
            AssetDatabase.DeleteAsset(PathOf("aMain"));
            AssetDatabase.DeleteAsset(PathOf("zPart"));
            foreach (KeyValuePair<string, byte[]> f in files) File.WriteAllBytes(f.Key, f.Value);
            AssetDatabase.Refresh();
            Assert.That(Asset("aMain").Program, Is.Not.Null, Asset("aMain").Messages);
        }

        [Test]
        public void AnErrorInAPartStandsOnThePartThatHasIt()
        {
            SoundGraphDrawing part = Part(), main = Main(part, out ISubgraphNode first);
            ISubgraphNode second = main.AddSubgraphNode(part, Vector2.zero);
            // The second has no sound, and is mixed in.
            var mix = new MixNode();
            main.AddNode(mix);
            IPort amp = The<AmpNode>(main).GetInputPortByName("In");
            main.Disconnect(Out(first, "Out"), amp);
            main.Connect(Out(first, "Out"), mix.GetInputPortByName("A"));
            main.Connect(Out(second, "Out"), mix.GetInputPortByName("B"));
            main.Connect(mix.GetOutputPortByName("Out"), amp);
            SoundGraphCheck check = SoundGraphCheck.Of(main);
            SoundGraphCheck.Message m = check.Messages.Single(x => x.isError);
            Assert.That((m.text, m.context), Is.EqualTo(("In Filter2/PlainFilter.In: nothing feeds it.", (object)second)));
            Assert.That(check.InParts.Single().context, Is.SameAs(The<PlainFilterNode>(part).GetInputPortByName("In")));
        }

        [Test]
        public void APartByItself()
        {
            SoundGraphDrawing part = Part();
            SoundGraphCheck check = SoundGraphCheck.Of(part);
            Assert.That((check.IsPart, check.Program == null, check.Messages.Count), Is.EqualTo((true, true, 0)));
            Assert.That((Asset("Filter").Program == null, Asset("Filter").Messages.StartsWith("This is a part")), Is.EqualTo((true, true)));
            Assert.That(SoundGraphListen.Listen(part), Does.StartWith("This is a part"));
            Assert.That(SoundGraphLayout.Check(part), Is.Empty);
            IPort cutoff = The<PlainFilterNode>(part).GetInputPortByName("Cutoff");
            part.Disconnect(cutoff.FirstConnectedPort, cutoff);
            Assert.That(cutoff.TrySetValue(1e6f), Is.True);
            Assert.That(Errors(SoundGraphCheck.Of(part)).Single(), Does.Contain("outside its range"));
        }

        [Test]
        public void WhatAPartCannotBe()
        {
            SoundGraphDrawing part = Part(), main = Main(part, out ISubgraphNode node);
            part.AddSubgraphNode(main, Vector2.zero);
            Assert.That(Errors(SoundGraphCheck.Of(main)), Has.Some.Contains("A part cannot hold itself").IgnoreCase);
            foreach (INode n in part.GetNodes().OfType<ISubgraphNode>().ToList()) n.RemoveFromGraph();
            Assert.That(Errors(SoundGraphCheck.Of(main)), Is.Empty);

            // Two parts that only pass on, each fed by the other.
            SoundGraphDrawing wire = Part("Wire");
            INode[] ends = wire.GetNodes().OfType<IVariableNode>().OrderBy(v => v.Variable.Name == "Out").ToArray();
            The<PlainFilterNode>(wire).RemoveFromGraph();
            wire.Connect(ends[0].GetOutputPort(0), ends[2].GetInputPort(0));
            ISubgraphNode round = main.AddSubgraphNode(wire, Vector2.zero), back = main.AddSubgraphNode(wire, Vector2.zero);
            main.Connect(Out(round, "Out"), In(back, "In"));
            main.Connect(Out(back, "Out"), In(round, "In"));
            IPort amp = The<AmpNode>(main).GetInputPortByName("In");
            main.Disconnect(amp.FirstConnectedPort, amp);
            main.Connect(Out(round, "Out"), amp);
            Assert.That(Errors(SoundGraphCheck.Of(main)), Has.Some.Contains("loop with nothing in it"));
        }

        [Test]
        public void EveryOutputDrawnKnowsWhatItShows()
        {
            SoundGraphDrawing part = Part(), main = Main(part, out ISubgraphNode node);
            SoundGraphCheck check = SoundGraphCheck.Of(main);
            string Shows(IPort port) => check.Outputs.Where(o => o.port == port).Select(o => o.place).FirstOrDefault();
            Assert.That(Shows(Out(node, "Out")), Is.EqualTo("Filter/PlainFilter.Out"));
            IVariableNode[] ends = part.GetNodes().OfType<IVariableNode>().ToArray();
            Assert.That(Shows(ends.Single(v => v.Variable.Name == "In").GetOutputPort(0)), Is.EqualTo("Oscillator.Out"));
            Assert.That(Shows(ends.Single(v => v.Variable.Name == "Cutoff").GetOutputPort(0)), Is.EqualTo("Filter:Cutoff.Out"));
        }
    }
}
