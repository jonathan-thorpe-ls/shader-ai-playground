using System;
using NUnit.Framework;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Signals.Tests.Spikes
{
    // Phase 5 spike S3: can Graph Toolkit on this Unity version
    //  (a) rebuild a node's port types and port count from an option,
    //  (b) keep connections on unchanged ports across rebuild and save/reload,
    //  (c) use closed generic marker types as port data types,
    //  (d) persist an AnimationCurve node option?

    public abstract class SpikeEvent<T>
    {
    }

    public enum SpikeValueType
    {
        Float = 0,
        Vector3 = 1
    }

    /// <summary>
    /// A plain graph type for the typing spikes, so that the control graph
    /// importer does not compile (and reject) the spike nodes.
    /// </summary>
    [Graph("spikegraph")]
    [Serializable]
    public sealed class SpikeGraph : Graph
    {
    }

    [Serializable]
    [Node("Spike", null, "Spike Typed")]
    [UseWithGraph(typeof(SpikeGraph))]
    public sealed class SpikeTypedNode : Node
    {
        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            context.AddOption<SpikeValueType>("Type").WithDefaultValue(SpikeValueType.Float).Build();
            context.AddOption<int>("Count").WithDefaultValue(2).Build();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            SpikeValueType type =
                GetNodeOptionByName("Type") is INodeOption typeOption
                && typeOption.TryGetValue(out SpikeValueType value)
                    ? value
                    : SpikeValueType.Float;
            int count =
                GetNodeOptionByName("Count") is INodeOption countOption
                && countOption.TryGetValue(out int countValue)
                    ? Mathf.Clamp(countValue, 1, 16)
                    : 2;
            Type dataType = type == SpikeValueType.Float ? typeof(float) : typeof(Vector3);
            context.AddInputPort("In").WithDataType(dataType).Build();
            for (int index = 0; index < count; index++)
                context.AddOutputPort($"Out {index}").WithDataType(dataType).Build();
        }
    }

    [Serializable]
    [Node("Spike", null, "Spike Event Source")]
    [UseWithGraph(typeof(SpikeGraph))]
    public sealed class SpikeEventSourceNode : Node
    {
        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            context.AddOutputPort("Vector3 Event").WithDataType(typeof(SpikeEvent<Vector3>)).Build();
            context.AddOutputPort("Float Event").WithDataType(typeof(SpikeEvent<float>)).Build();
            context.AddOutputPort<float>("Float").Build();
        }
    }

    [Serializable]
    [Node("Spike", null, "Spike Event Sink")]
    [UseWithGraph(typeof(SpikeGraph))]
    public sealed class SpikeEventSinkNode : Node
    {
        protected override void OnDefineOptions(IOptionDefinitionContext context)
        {
            context.AddOption<AnimationCurve>("Curve").WithDefaultValue(AnimationCurve.Linear(0, 0, 1, 1)).Build();
        }

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            context.AddInputPort("Vector3 Event").WithDataType(typeof(SpikeEvent<Vector3>)).Build();
            context.AddInputPort<float>("Float").Build();
        }
    }

    public sealed class GraphToolkitTypingSpikeTests
    {
        private const string Root = "Assets/Phase5SpikeOutput";
        private const string GraphPath = Root + "/Spike.spikegraph";

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(Root))
                AssetDatabase.CreateFolder("Assets", "Phase5SpikeOutput");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Root);
        }

        [Test]
        public void S3a_OptionChangeRebuildsPortTypeAndCount()
        {
            SpikeGraph graph = GraphDatabase.CreateGraph<SpikeGraph>(GraphPath);
            var node = new SpikeTypedNode();
            graph.AddNode(node);
            Assert.That(node.OutputPortCount, Is.EqualTo(2), "default count");
            Assert.That(node.GetInputPortByName("In").DataType, Is.EqualTo(typeof(float)));

            node.GetNodeOptionByName("Count").TrySetValue(4);
            node.GetNodeOptionByName("Type").TrySetValue(SpikeValueType.Vector3);
            bool automatic = node.OutputPortCount == 4
                             && node.GetInputPortByName("In").DataType == typeof(Vector3);
            if (!automatic)
                node.DefineNode();
            Debug.Log($"[S3a] option change redefined ports automatically: {automatic}");

            Assert.That(node.OutputPortCount, Is.EqualTo(4));
            Assert.That(node.GetInputPortByName("In").DataType, Is.EqualTo(typeof(Vector3)));
            Assert.That(node.GetOutputPortByName("Out 3").DataType, Is.EqualTo(typeof(Vector3)));
        }

        [Test]
        public void S3b_ConnectionsOnUnchangedPortsSurviveCountChangeAndReload()
        {
            SpikeGraph graph = GraphDatabase.CreateGraph<SpikeGraph>(GraphPath);
            var dispatcher = new SpikeTypedNode();
            var sinkA = new SpikeEventSinkNode();
            var sinkB = new SpikeEventSinkNode();
            graph.AddNode(dispatcher);
            graph.AddNode(sinkA);
            graph.AddNode(sinkB);
            dispatcher.GetNodeOptionByName("Count").TrySetValue(4);
            dispatcher.DefineNode();
            graph.Connect(dispatcher.GetOutputPortByName("Out 0"), sinkA.GetInputPortByName("Float"));
            graph.Connect(dispatcher.GetOutputPortByName("Out 3"), sinkB.GetInputPortByName("Float"));

            dispatcher.GetNodeOptionByName("Count").TrySetValue(2);
            dispatcher.DefineNode();
            Assert.That(dispatcher.OutputPortCount, Is.EqualTo(2));
            Assert.That(sinkA.GetInputPortByName("Float").IsConnected, Is.True, "Out 0 kept");
            Debug.Log($"[S3b] removed port wire still connected: {sinkB.GetInputPortByName("Float").IsConnected}");

            dispatcher.GetNodeOptionByName("Count").TrySetValue(3);
            dispatcher.DefineNode();
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.SaveAssets();
            Hash128 dispatcherId = dispatcher.ID;

            SpikeGraph reloaded = GraphDatabase.LoadGraph<SpikeGraph>(GraphPath);
            INode reloadedDispatcher = null;
            foreach (INode candidate in reloaded.GetNodes())
                if (candidate is SpikeTypedNode && ((Node)candidate).ID == dispatcherId)
                    reloadedDispatcher = candidate;
            Assert.That(reloadedDispatcher, Is.Not.Null);
            Assert.That(reloadedDispatcher.OutputPortCount, Is.EqualTo(3), "count persisted");
            Assert.That(reloadedDispatcher.GetOutputPortByName("Out 0").IsConnected, Is.True,
                "connection persisted");
        }

        [Test]
        public void S3c_GenericMarkerPortTypesConnectOnlyToMatchingType()
        {
            SpikeGraph graph = GraphDatabase.CreateGraph<SpikeGraph>(GraphPath);
            var source = new SpikeEventSourceNode();
            var sink = new SpikeEventSinkNode();
            graph.AddNode(source);
            graph.AddNode(sink);

            IPort vectorEvent = source.GetOutputPortByName("Vector3 Event");
            IPort floatEvent = source.GetOutputPortByName("Float Event");
            IPort sinkEvent = sink.GetInputPortByName("Vector3 Event");
            Assert.That(vectorEvent.DataType, Is.EqualTo(typeof(SpikeEvent<Vector3>)));
            Assert.That(graph.IsConnectionAllowed(vectorEvent, sinkEvent), Is.True);
            bool mismatchAllowed = graph.IsConnectionAllowed(floatEvent, sinkEvent);
            bool eventToFloatAllowed =
                graph.IsConnectionAllowed(vectorEvent, sink.GetInputPortByName("Float"));
            Debug.Log($"[S3c] SpikeEvent<float> -> SpikeEvent<Vector3> allowed: {mismatchAllowed}; " +
                      $"SpikeEvent<Vector3> -> float allowed: {eventToFloatAllowed}");
            Assert.That(mismatchAllowed, Is.False);
            Assert.That(eventToFloatAllowed, Is.False);

            graph.Connect(vectorEvent, sinkEvent);
            GraphDatabase.SaveGraph(graph);
            SpikeGraph reloaded = GraphDatabase.LoadGraph<SpikeGraph>(GraphPath);
            foreach (INode node in reloaded.GetNodes())
                if (node is SpikeEventSinkNode reloadedSink)
                    Assert.That(reloadedSink.GetInputPortByName("Vector3 Event").IsConnected, Is.True);
        }

        [Test]
        public void S3d_AnimationCurveOptionDoesNotPersist_KnownLimitation()
        {
            SpikeGraph graph = GraphDatabase.CreateGraph<SpikeGraph>(GraphPath);
            var sink = new SpikeEventSinkNode();
            graph.AddNode(sink);
            var curve = new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.2f, 1), new Keyframe(1, 0));
            bool set = sink.GetNodeOptionByName("Curve").TrySetValue(curve);
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.SaveAssets();

            SpikeGraph reloaded = GraphDatabase.LoadGraph<SpikeGraph>(GraphPath);
            AnimationCurve loaded = null;
            foreach (INode node in reloaded.GetNodes())
                if (node is SpikeEventSinkNode reloadedSink)
                    reloadedSink.GetNodeOptionByName("Curve").TryGetValue(out loaded);
            int keys = loaded?.length ?? -1;
            float mid = loaded?.Evaluate(0.2f) ?? float.NaN;
            Debug.Log($"[S3d] set={set} reloaded keys={keys} value(0.2)={mid}");
            // Unity 6000.6.9f1: the option rejects the value and keeps its default.
            // If this starts failing, curve options persist and PulseEnvelopeShape
            // can be replaced by a direct node option.
            Assert.That(set, Is.False);
            Assert.That(keys, Is.Not.EqualTo(3));
        }
    }
}
