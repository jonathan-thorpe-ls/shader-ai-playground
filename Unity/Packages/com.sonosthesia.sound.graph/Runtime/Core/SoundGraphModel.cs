// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.2, M2).

using System;
using System.Collections.Generic;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>A number a node holds: the value of an input that nothing feeds, or an option.</summary>
    [Serializable]
    public struct NodeValue
    {
        public string name;
        public float value;
    }

    /// <summary>A text a node holds: a parameter's name, a table's name, an envelope's points.</summary>
    [Serializable]
    public struct NodeText
    {
        public string name, text;
    }

    /// <summary>One node: a type of <see cref="SoundNodeCatalogue"/>, and what differs from its defaults.</summary>
    [Serializable]
    public sealed class SoundGraphNode
    {
        /// <summary>Unique in its graph; what messages and wires name.</summary>
        public string id;
        /// <summary>The id of a <see cref="SoundNodeInfo"/>.</summary>
        public string type;
        public List<NodeValue> values = new List<NodeValue>();
        public List<NodeText> texts = new List<NodeText>();

        public SoundGraphNode Set(string name, float value)
        {
            for (int i = 0; i < values.Count; i++)
                if (values[i].name == name)
                {
                    values[i] = new NodeValue { name = name, value = value };
                    return this;
                }
            values.Add(new NodeValue { name = name, value = value });
            return this;
        }

        public SoundGraphNode Set(string name, string text)
        {
            texts.RemoveAll(t => t.name == name);
            texts.Add(new NodeText { name = name, text = text });
            return this;
        }

        public bool TryGet(string name, out float value)
        {
            foreach (NodeValue v in values)
                if (v.name == name)
                {
                    value = v.value;
                    return true;
                }
            value = 0f;
            return false;
        }

        public bool TryGet(string name, out string text)
        {
            foreach (NodeText t in texts)
                if (t.name == name)
                {
                    text = t.text;
                    return true;
                }
            text = null;
            return false;
        }

        public string Text(string name) => TryGet(name, out string text) ? text : null;

        /// <summary>One of its outputs, for <see cref="SoundGraphModel.Connect"/>.</summary>
        public SoundGraphPort this[string port] => new SoundGraphPort { node = id, port = port };
    }

    /// <summary>A port of a node, by name.</summary>
    [Serializable]
    public struct SoundGraphPort
    {
        public string node, port;
        public override string ToString() => node + "." + port;
    }

    /// <summary>A wire from an output to an input. An input takes one; an output feeds any number.</summary>
    [Serializable]
    public struct SoundGraphWire
    {
        public SoundGraphPort from, to;
    }

    /// <summary>
    /// A sound graph as data: what the Graph Toolkit window, a script and a test all make, and
    /// <see cref="SoundGraphBuilder"/> checks and compiles. It holds no rule of its own.
    /// </summary>
    [Serializable]
    public sealed class SoundGraphModel
    {
        public string name = "Graph";
        public List<SoundGraphNode> nodes = new List<SoundGraphNode>();
        public List<SoundGraphWire> wires = new List<SoundGraphWire>();

        /// <summary>Adds a node of a type; without an id it takes the type's name, numbered if that is taken.</summary>
        public SoundGraphNode Add(string type, string id = null)
        {
            if (id == null)
            {
                id = type;
                for (int n = 2; Find(id) != null; n++) id = type + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            var node = new SoundGraphNode { id = id, type = type };
            nodes.Add(node);
            return node;
        }

        public SoundGraphNode Find(string id) => nodes.Find(n => n.id == id);

        /// <summary>Feeds an input from an output, in place of what fed it.</summary>
        public SoundGraphModel Connect(SoundGraphPort from, SoundGraphPort to)
        {
            Disconnect(to);
            wires.Add(new SoundGraphWire { from = from, to = to });
            return this;
        }

        public bool Disconnect(SoundGraphPort to) => wires.RemoveAll(w => w.to.node == to.node && w.to.port == to.port) > 0;

        public SoundGraphModel Clone()
        {
            var copy = new SoundGraphModel { name = name, wires = new List<SoundGraphWire>(wires) };
            foreach (SoundGraphNode n in nodes)
                copy.nodes.Add(new SoundGraphNode { id = n.id, type = n.type, values = new List<NodeValue>(n.values), texts = new List<NodeText>(n.texts) });
            return copy;
        }
    }
}
