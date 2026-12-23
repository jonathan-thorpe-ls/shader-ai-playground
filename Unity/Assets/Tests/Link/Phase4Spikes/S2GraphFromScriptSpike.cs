using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Link.Phase4.Spikes
{
    /// <summary>
    /// Link Phase 4, spike S2 (plan §5.13): in Graph Toolkit of 6000.7, can a script make a graph
    /// asset of a type of its own, add a node whose ports come from a schema written in its
    /// options, set options, join ports, place nodes and save; is all of it there when the file is
    /// opened again; and can the places of nodes be read back for an export?
    /// </summary>
    public sealed class S2GraphFromScriptSpike
    {
        private const string SourceFields = "position:vector3;where:vector2;depth:float;tint:colour;turn:quaternion;key:id:fixed";
        private const string DestinationFields = "level:float;size:float;hue:colour";

        private static readonly Vector2 SourceAt = new(-420f, 40f);
        private static readonly Vector2 RemapAt = new(-60f, 10f);
        private static readonly Vector2 DestinationAt = new(320f, 60f);

        [SetUp]
        public void SetUp() => LinkSpikeAssets.MakeFolder();

        [TearDown]
        public void TearDown() => LinkSpikeAssets.DeleteFolder();

        private static (LinkSpikeGraph graph, LinkSpikeSourceNode source, LinkSpikeRemapNode remap, LinkSpikeDestinationNode destination)
            Build(string name)
        {
            // (a) a graph asset of the spikes' own type
            LinkSpikeGraph graph = GraphDatabase.CreateGraph<LinkSpikeGraph>(LinkSpikeAssets.PathOf(name));
            Assert.That(graph, Is.Not.Null, "CreateGraph<T>");

            // (b, c) ports from a schema written in an option, set from script
            LinkSpikeSourceNode source = new();
            graph.AddNode(source);
            Assert.That(source.OutputPortCount, Is.Zero, "no fields yet");
            Assert.That(source.GetNodeOptionByName(LinkSpikeSchemaNode.SchemaOption).TrySetValue("touch"), Is.True);
            Assert.That(source.GetNodeOptionByName(LinkSpikeSchemaNode.FieldsOption).TrySetValue(SourceFields), Is.True,
                "TrySetValue<string> on a string option");
            bool automatic = source.OutputPortCount == 6;
            source.DefineNode();
            Debug.Log($"[S2] setting an option redefined the ports without DefineNode: {automatic}");

            LinkSpikeDestinationNode destination = new();
            graph.AddNode(destination);
            destination.GetNodeOptionByName(LinkSpikeSchemaNode.SchemaOption).TrySetValue("glow");
            destination.GetNodeOptionByName(LinkSpikeSchemaNode.FieldsOption).TrySetValue(DestinationFields);
            destination.DefineNode();

            LinkSpikeRemapNode remap = new();
            graph.AddNode(remap);
            Assert.That(remap.GetNodeOptionByName("In Max").TrySetValue(2.5f), Is.True, "float option, exact type");
            Assert.That(remap.GetNodeOptionByName("In Max").TrySetValue(3), Is.False, "an int into a float option is refused");
            Assert.That(remap.GetNodeOptionByName("Clamp").TrySetValue(false), Is.True);

            // (e) places
            source.Position = SourceAt;
            remap.Position = RemapAt;
            destination.Position = DestinationAt;

            // (d) wires
            Assert.That(graph.Connect(source.GetOutputPortByName("depth"), remap.GetInputPortByName("value")), Is.True, "Connect depth -> remap");
            Assert.That(graph.Connect(remap.GetOutputPortByName("value"), destination.GetInputPortByName("level")), Is.True, "Connect remap -> level");
            Assert.That(graph.Connect(source.GetOutputPortByName("tint"), destination.GetInputPortByName("hue")), Is.True, "Connect tint -> hue");
            return (graph, source, remap, destination);
        }

        [Test]
        public void S2a_PortsComeFromTheSchemaInTheOptionsWithTheirTypes()
        {
            var (graph, source, _, destination) = Build("ports");
            Assert.That(source.OutputPortCount, Is.EqualTo(6));
            Assert.That(source.GetOutputPortByName("position").DataType, Is.EqualTo(typeof(Vector3)));
            Assert.That(source.GetOutputPortByName("where").DataType, Is.EqualTo(typeof(Vector2)));
            Assert.That(source.GetOutputPortByName("depth").DataType, Is.EqualTo(typeof(float)));
            Assert.That(source.GetOutputPortByName("tint").DataType, Is.EqualTo(typeof(Color)));
            Assert.That(source.GetOutputPortByName("turn").DataType, Is.EqualTo(typeof(Quaternion)));
            Assert.That(source.GetOutputPortByName("key").DataType, Is.EqualTo(typeof(LinkSpikeId)));
            Assert.That(destination.InputPortCount, Is.EqualTo(3));

            // A wire between two types is refused; nothing converts by itself (plan §5.2).
            bool vectorToFloat = graph.IsConnectionAllowed(source.GetOutputPortByName("position"), destination.GetInputPortByName("size"));
            bool idToFloat = graph.IsConnectionAllowed(source.GetOutputPortByName("key"), destination.GetInputPortByName("size"));
            bool floatToFloat = graph.IsConnectionAllowed(source.GetOutputPortByName("depth"), destination.GetInputPortByName("size"));
            Debug.Log($"[S2] allowed: vector3->float {vectorToFloat}, id->float {idToFloat}, float->float {floatToFloat}");
            Assert.That(vectorToFloat, Is.False);
            Assert.That(idToFloat, Is.False);
            Assert.That(floatToFloat, Is.True);

            // A field removed from the schema takes its port away; its wire is reported.
            source.GetNodeOptionByName(LinkSpikeSchemaNode.FieldsOption).TrySetValue("position:vector3;where:vector2;tint:colour");
            source.DefineNode();
            Assert.That(source.OutputPortCount, Is.EqualTo(3));
            Debug.Log($"[S2] remap input still connected after its source port went: {FindRemap(graph).GetInputPortByName("value").IsConnected}");
        }

        private static INode FindRemap(Graph graph) => LinkSpikeAssets.Only<LinkSpikeRemapNode>(graph);

        [Test]
        public void S2b_SavedGraphReopensFromItsFileWithNodesWiresOptionsAndPlaces()
        {
            var (graph, _, _, _) = Build("saved");
            Hash128 graphId = graph.ID;
            string path = GraphDatabase.GetGraphAssetPath(graph);
            Assert.That(path, Is.EqualTo(LinkSpikeAssets.PathOf("saved")), "GetGraphAssetPath");

            LinkSpikeGraph reloaded = LinkSpikeAssets.SaveAndReopenCopy(graph, "saved-copy");
            Assert.That(ReferenceEquals(reloaded, graph), Is.False, "the copy is another object");
            Debug.Log($"[S2] graph id kept by the copy: {reloaded.ID == graphId}; file {new FileInfo(path).Length} bytes, " +
                      $"first line '{File.ReadAllLines(path)[0]}'");
            Check(reloaded);

            // The same path, loaded again (what an importer would do).
            LinkSpikeGraph again = GraphDatabase.LoadGraph<LinkSpikeGraph>(path);
            Debug.Log($"[S2] LoadGraph of the same path returns the same object: {ReferenceEquals(again, graph)}");
            Check(again);
        }

        private static void Check(Graph graph)
        {
            Assert.That(graph.NodeCount, Is.EqualTo(3));
            LinkSpikeSourceNode source = LinkSpikeAssets.Only<LinkSpikeSourceNode>(graph);
            LinkSpikeRemapNode remap = LinkSpikeAssets.Only<LinkSpikeRemapNode>(graph);
            LinkSpikeDestinationNode destination = LinkSpikeAssets.Only<LinkSpikeDestinationNode>(graph);

            Assert.That(LinkSpikeAssets.OptionText(source, LinkSpikeSchemaNode.FieldsOption), Is.EqualTo(SourceFields));
            Assert.That(LinkSpikeAssets.OptionText(source, LinkSpikeSchemaNode.SchemaOption), Is.EqualTo("touch"));
            Assert.That(source.OutputPortCount, Is.EqualTo(6), "ports defined again from the options on load");
            Assert.That(source.GetOutputPortByName("key").DataType, Is.EqualTo(typeof(LinkSpikeId)));
            Assert.That(remap.GetNodeOptionByName("In Max").TryGetValue(out float inMax), Is.True);
            Assert.That(inMax, Is.EqualTo(2.5f));
            Assert.That(remap.GetNodeOptionByName("Clamp").TryGetValue(out bool clamp) && !clamp, Is.True);

            Assert.That(source.Position, Is.EqualTo(SourceAt));
            Assert.That(remap.Position, Is.EqualTo(RemapAt));
            Assert.That(destination.Position, Is.EqualTo(DestinationAt));

            IPort level = destination.GetInputPortByName("level");
            Assert.That(level.IsConnected, Is.True);
            Assert.That(level.FirstConnectedPort.Name, Is.EqualTo("value"));
            Assert.That(INodeExtensions.GetNode(level.FirstConnectedPort), Is.SameAs(remap));
            Assert.That(INodeExtensions.GetNode(remap.GetInputPortByName("value").FirstConnectedPort), Is.SameAs(source));
            Assert.That(destination.GetInputPortByName("hue").FirstConnectedPort.Name, Is.EqualTo("tint"));
            Assert.That(destination.GetInputPortByName("size").IsConnected, Is.False);
            Assert.That(graph.GetWire(source.GetOutputPortByName("depth"), remap.GetInputPortByName("value")), Is.Not.Null, "GetWire");
        }

        /// <summary>(g) The export: every node's type, place, options and every wire, read by script.</summary>
        [Test]
        public void S2c_PlacesAndWiresAreReadBackForAnExport()
        {
            var (graph, _, _, _) = Build("export");
            LinkSpikeGraph reloaded = LinkSpikeAssets.SaveAndReopenCopy(graph, "export-copy");
            string json = Export(reloaded);
            Debug.Log("[S2] export:\n" + json);
            StringAssert.Contains("\"type\": \"LinkSpikeSourceNode\", \"x\": -420, \"y\": 40", json);
            StringAssert.Contains("\"type\": \"LinkSpikeRemapNode\", \"x\": -60, \"y\": 10", json);
            StringAssert.Contains("\"type\": \"LinkSpikeDestinationNode\", \"x\": 320, \"y\": 60", json);
            StringAssert.Contains("\"from\": [0, \"depth\"], \"to\": [1, \"value\"]", json);
            StringAssert.Contains("\"from\": [1, \"value\"], \"to\": [2, \"level\"]", json);
            StringAssert.Contains("\"from\": [0, \"tint\"], \"to\": [2, \"hue\"]", json);
        }

        /// <summary>A minimal stand-in for the plan's <c>.linkgraph.json</c> export, with nodes ordered source, process, destination.</summary>
        private static string Export(Graph graph)
        {
            List<INode> nodes = new()
            {
                LinkSpikeAssets.Only<LinkSpikeSourceNode>(graph),
                LinkSpikeAssets.Only<LinkSpikeRemapNode>(graph),
                LinkSpikeAssets.Only<LinkSpikeDestinationNode>(graph),
            };
            CultureInfo c = CultureInfo.InvariantCulture;
            StringBuilder text = new();
            text.Append("{ \"nodes\": [\n");
            for (int i = 0; i < nodes.Count; i++)
            {
                INode node = nodes[i];
                text.Append($"  {{ \"type\": \"{node.GetType().Name}\", \"x\": {node.Position.x.ToString(c)}, \"y\": {node.Position.y.ToString(c)}, \"options\": {{");
                bool first = true;
                foreach (INodeOption option in node.NodeOptions)
                {
                    string value = option.DataType == typeof(string) && option.TryGetValue(out string s) ? $"\"{s}\""
                        : option.DataType == typeof(float) && option.TryGetValue(out float f) ? f.ToString(c)
                        : option.DataType == typeof(bool) && option.TryGetValue(out bool b) ? (b ? "true" : "false")
                        : "null";
                    text.Append(first ? " " : ", ").Append($"\"{option.Name}\": {value}");
                    first = false;
                }
                text.Append(" } }").Append(i < nodes.Count - 1 ? ",\n" : "\n");
            }
            text.Append("], \"wires\": [\n");
            List<string> wires = new();
            List<IPort> connected = new();
            for (int i = 0; i < nodes.Count; i++)
                foreach (IPort output in nodes[i].GetOutputPorts())
                {
                    connected.Clear();
                    output.GetConnectedPorts(connected);
                    foreach (IPort input in connected)
                        wires.Add($"  {{ \"from\": [{i}, \"{output.Name}\"], \"to\": [{nodes.IndexOf(INodeExtensions.GetNode(input))}, \"{input.Name}\"] }}");
                }
            text.Append(string.Join(",\n", wires)).Append("\n] }");
            return text.ToString();
        }

        [Test]
        public void S2d_OnGraphChangedRunsAndCanLogOnANode()
        {
            int before = LinkSpikeGraph.ChangedCalls;
            var (graph, source, _, _) = Build("changed");
            source.GetNodeOptionByName(LinkSpikeSchemaNode.FieldsOption).TrySetValue("bad:notatype");
            source.DefineNode();
            GraphDatabase.SaveGraph(graph);
            Debug.Log($"[S2] OnGraphChanged calls while building from script and saving: {LinkSpikeGraph.ChangedCalls - before}");
            Assert.Pass($"OnGraphChanged ran {LinkSpikeGraph.ChangedCalls - before} times");
        }
    }
}
