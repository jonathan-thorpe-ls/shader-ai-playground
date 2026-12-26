// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M8), after LinkMappingGraph.cs.

using System;
using System.Collections.Generic;
using System.Linq;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using GtGraph = Unity.GraphToolkit.Editor.Graph;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// A sound graph as Graph Toolkit draws and stores it: the <c>.soundgraph</c> file. Whenever it
    /// changes it is built, and each message of the builder is put on the node or port it is about.
    /// Its importer makes a <see cref="Sonosthesia.Sound.Graph.Unity.SoundGraphAsset"/> of it. One with
    /// inputs or outputs of its own is a part, which other drawings hold as a node.
    /// </summary>
    [Graph(Extension, GraphOptions.Default | GraphOptions.SupportsSubgraphs)]
    [Serializable]
    [NoAutoStaticsCleanup]
    public sealed class SoundGraphDrawing : GtGraph
    {
        public const string Extension = "soundgraph";

        /// <summary>A drawing was changed and checked: what plays it and shows its values listen.</summary>
        public static event Action<SoundGraphDrawing, SoundGraphCheck> Checked;

        /// <summary>What an input or an output of a part can carry.</summary>
        protected override IEnumerable<Type> BuildAvailableVariableTypes(IReadOnlyCollection<Type> types) => new[] { typeof(Audio), typeof(float), typeof(Gate) };

        protected override void OnDefineSubgraphNodeOptions(Node.IOptionDefinitionContext context) =>
            context.AddOption(SoundCatalogueNode.IdOption, typeof(string)).WithDefaultValue("").Delayed().ShowInInspectorOnly()
                .WithTooltip("What messages and scripts call this part. Empty, it is called by its graph's name, numbered.").Build();

        public override void OnGraphChanged(GraphLogger logger)
        {
            SoundGraphCheck check = SoundGraphCheck.Of(this);
            foreach (SoundGraphCheck.Message m in check.Messages)
                if (m.isError) logger.LogError(m.text, m.context);
                else logger.LogWarning(m.text, m.context);
            Checked?.Invoke(this, check);
        }
    }

    /// <summary>A drawing read and built: its model, its program or none, and each message with what it sits on.</summary>
    public sealed class SoundGraphCheck
    {
        public readonly struct Message
        {
            public readonly bool isError;
            public readonly string text;
            /// <summary>The node or port; null for the whole graph.</summary>
            public readonly object context;

            public Message(bool isError, string text, object context)
            {
                this.isError = isError;
                this.text = text;
                this.context = context;
            }

            public override string ToString() => (isError ? "error: " : "warning: ") + text;
        }

        SoundGraphReader _read;

        public SoundGraphModel Model => _read.Model;
        /// <summary>Null for a part, which is built only where it is used.</summary>
        public SoundGraphBuild Build { get; private set; }
        /// <summary>The node each id of the model stands for.</summary>
        public Dictionary<string, INode> Nodes => _read.Nodes;
        /// <summary>Every output drawn, in the drawing or in a part of it, with the output of the model it shows.</summary>
        public IReadOnlyList<SoundGraphReader.Shown> Outputs => _read.Outputs;
        /// <summary>Whether it is a part of other drawings, and plays nothing by itself.</summary>
        public bool IsPart { get; private set; }
        /// <summary>On the drawing's own nodes; what is wrong in a part is told on the node of the part.</summary>
        public readonly List<Message> Messages = new List<Message>();
        /// <summary>What is wrong in a part, on the part's own nodes, for the window that shows it.</summary>
        public readonly List<Message> InParts = new List<Message>();
        /// <summary>The program, or null when something is wrong.</summary>
        public SoundProgram Program => _read.Problems.Count == 0 ? Build?.program : null;

        public static SoundGraphCheck Of(GtGraph graph)
        {
            var check = new SoundGraphCheck { _read = SoundGraphReader.Read(graph), IsPart = SoundGraphParts.IsPart(graph) };
            foreach (SoundGraphReader.Problem p in check._read.Problems) check.Tell(true, p.node, p.holder, null, null, p.text);
            IEnumerable<SoundGraphMessage> messages;
            if (check.IsPart) messages = SoundGraphBuilder.CheckNodes(check.Model);
            else messages = (check.Build = SoundGraphBuilder.Build(check.Model)).messages;
            foreach (SoundGraphMessage m in messages)
            {
                INode node = m.node != null && check.Nodes.TryGetValue(m.node, out INode n) ? n : null;
                // A part may hold more than one graph uses of it.
                if (!m.isError && node != null && check._read.Holder(m.node) != node) continue;
                if (!m.isError && m.node != null && m.node.IndexOf(SoundGraphReader.Held) >= 0) continue;
                check.Tell(m.isError, node, check._read.Holder(m.node), m.node, m.port, m.text);
            }
            if (check.IsPart) check.AskUsers(graph);
            return check;
        }

        void Tell(bool isError, INode node, INode holder, string id, string portName, string text)
        {
            Message there = On(isError, node, portName, text);
            if (holder == node)
            {
                Messages.Add(there);
                return;
            }
            InParts.Add(there);
            Messages.Add(new Message(isError, Sentence("in " + (id ?? "this part") + (portName == null ? "" : "." + portName) + ": " + text), holder));
        }

        static Message On(bool isError, INode node, string portName, string text)
        {
            IPort port = node == null || portName == null ? null : node.GetInputPortByName(portName) ?? node.GetOutputPortByName(portName);
            // An option has no place of its own to put a message on.
            if (node != null && port == null && portName != null) text = portName + ": " + text;
            return new Message(isError, Sentence(text), (object)port ?? node);
        }

        /// <summary>What the graphs in other windows find wrong in this part, where it only shows once it is used.</summary>
        void AskUsers(GtGraph part)
        {
            foreach (SoundGraphDrawing user in SoundGraphLive.Open())
            {
                if (user.ID == part.ID || SoundGraphParts.IsPart(user) || !SoundGraphParts.Uses(user, part)) continue;
                foreach (Message m in Of(user).InParts)
                {
                    INode node = m.context as INode ?? Nodes.Values.FirstOrDefault(n => m.context is IPort p && (n.GetInputPorts().Contains(p) || n.GetOutputPorts().Contains(p)));
                    if (node != null && node.Graph?.ID == part.ID && !Messages.Exists(x => x.text == m.text && x.context == m.context)) Messages.Add(m);
                }
            }
        }

        static string Sentence(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1) + (text.EndsWith(".") ? "" : ".");
    }
}
