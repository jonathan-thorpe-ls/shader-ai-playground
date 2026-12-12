using System;
using NUnit.Framework;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Signals.Tests.Spikes
{
    /// <summary>A node whose output shows a lane count after its name, set from outside (Phase 10 spike G2).</summary>
    [Serializable]
    [Node("Spike", null, "Spike Lane Marker")]
    [UseWithGraph(typeof(SpikeGraph))]
    public sealed class SpikeLaneMarkerNode : Node
    {
        [NonSerialized] public int Lanes = 1;

        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            context.AddOption<string>("Name").WithDefaultValue("band.{i}").Delayed();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            context.AddInputPort<float>("In").Build();
            var builder = context.AddOutputPort<float>("Out");
            if (Lanes > 1)
                builder.WithDisplayName("Out ×" + Lanes).Build();
            else
                builder.Build();
        }
    }

    /// <summary>
    /// Phase 10 spikes (plan §10). G2: can an output port show ×N after its
    /// name, set from the last compile, without its name changing, so that
    /// wires survive? G3: do braces in a delayed text option reach the node
    /// unchanged and survive a save and reload? Neither can show what the
    /// window draws: §16 records that the window was captured by hand.
    /// </summary>
    public sealed class Phase10LaneSpikeTests
    {
        private const string Root = "Assets/Phase10SpikeOutput";
        private const string GraphPath = Root + "/Spike.spikegraph";

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(Root))
                AssetDatabase.CreateFolder("Assets", "Phase10SpikeOutput");
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(Root);

        [Test]
        public void G2_DisplayNameChangesWithoutRenamingThePort()
        {
            SpikeGraph graph = GraphDatabase.CreateGraph<SpikeGraph>(GraphPath);
            var marker = new SpikeLaneMarkerNode();
            var sink = new SpikeEventSinkNode();
            graph.AddNode(marker);
            graph.AddNode(sink);
            graph.Connect(marker.GetOutputPortByName("Out"), sink.GetInputPortByName("Float"));

            marker.Lanes = 24;
            marker.DefineNode();
            IPort port = marker.GetOutputPortByName("Out");
            Assert.That(port, Is.Not.Null, "the port keeps its name");
            Assert.That(port.DisplayName, Is.EqualTo("Out ×24"));
            Assert.That(sink.GetInputPortByName("Float").IsConnected, Is.True, "the wire survives the redefinition");

            marker.Lanes = 1;
            marker.DefineNode();
            Assert.That(marker.GetOutputPortByName("Out").DisplayName, Is.EqualTo("Out"));
            Assert.That(sink.GetInputPortByName("Float").IsConnected, Is.True);

            marker.Lanes = 8;
            marker.DefineNode();
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.SaveAssets();
            SpikeGraph reloaded = GraphDatabase.LoadGraph<SpikeGraph>(GraphPath);
            foreach (INode node in reloaded.GetNodes())
            {
                if (node is SpikeEventSinkNode reloadedSink)
                    Assert.That(reloadedSink.GetInputPortByName("Float").IsConnected, Is.True, "the wire is saved");
            }
        }

        [Test]
        public void G3_BracesInATextOptionSurviveSaveAndReload()
        {
            SpikeGraph graph = GraphDatabase.CreateGraph<SpikeGraph>(GraphPath);
            var marker = new SpikeLaneMarkerNode();
            graph.AddNode(marker);
            Assert.That(marker.GetNodeOptionByName("Name").TrySetValue("spectrum.{i:00}.height"), Is.True);
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.SaveAssets();
            SpikeGraph reloaded = GraphDatabase.LoadGraph<SpikeGraph>(GraphPath);
            foreach (INode node in reloaded.GetNodes())
            {
                Assert.That(node.GetNodeOptionByName("Name").TryGetValue(out string name), Is.True);
                Assert.That(name, Is.EqualTo("spectrum.{i:00}.height"));
            }
        }
    }
}
