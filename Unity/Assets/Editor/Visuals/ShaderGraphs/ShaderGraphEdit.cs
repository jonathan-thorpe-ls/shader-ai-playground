using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Graphing;
using UnityEditor.ShaderGraph;
using UnityEditor.ShaderGraph.Drawing;
using UnityEditor.ShaderGraph.Drawing.Controls;
using UnityEditor.ShaderGraph.Internal;
using UnityEngine;

namespace Sonosthesia.Visuals.Graphs
{
    /// <summary>
    /// Opens a Shader Graph from code, as <c>VfxGraphEdit</c> opens an effect: a constant becomes an exposed
    /// property with the same default, and a function of an HLSL file is added. The assembly bears one of the
    /// names Shader Graph makes its internals visible to.
    /// </summary>
    public sealed class ShaderGraphEdit
    {
        /// <summary>A node of the graph.</summary>
        public readonly struct Node
        {
            internal readonly AbstractMaterialNode Model;
            internal Node(AbstractMaterialNode model) => Model = model;
        }

        /// <summary>What an HLSL function takes or gives.</summary>
        public enum Port
        {
            Float,
            Vector2,
            Vector3,
            Color
        }

        private readonly GraphData _graph;
        private readonly string _path;
        private float _nextY;

        private ShaderGraphEdit(GraphData graph, string path)
        {
            _graph = graph;
            _path = path;
        }

        /// <summary>Edits the graph at a path, saves it and imports it. Throws when the shader has errors.</summary>
        public static void Edit(string assetPath, Action<ShaderGraphEdit> edit)
        {
            if (!FileUtilities.TryReadGraphDataFromDisk(assetPath, out GraphData graph))
                throw new ArgumentException($"{assetPath} is no shader graph.");
            graph.messageManager = new UnityEditor.Graphing.Util.MessageManager();
            graph.assetGuid = AssetDatabase.AssetPathToGUID(assetPath);
            graph.isSubGraph = assetPath.EndsWith(".shadersubgraph");
            graph.OnEnable();
            graph.ValidateGraph();
            edit(new ShaderGraphEdit(graph, assetPath));
            graph.ValidateGraph();
            FileUtilities.WriteShaderGraphToDisk(assetPath, graph);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            if (graph.isSubGraph) return; // Its errors show in the graph that uses it, which is opened after it.
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(assetPath);
            if (shader == null) throw new InvalidOperationException($"{assetPath} imported without a shader.");
            string[] errors = ShaderUtil.GetShaderMessages(shader)
                .Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).Select(m => m.message).ToArray();
            if (errors.Length > 0) throw new InvalidOperationException($"{assetPath} has errors:\n{string.Join("\n", errors)}");
        }

        /// <summary>A node by its name, such as the name of a sub graph.</summary>
        public Node Find(string name) => new(Only(_graph.GetNodes<AbstractMaterialNode>().Where(n => n.name == name), $"node '{name}' among {string.Join(", ", _graph.GetNodes<AbstractMaterialNode>().Select(n => n.name))}"));

        /// <summary>A node by its place in Unity's file, where several have one name. The type is checked, so a graph that Unity has changed is an error.</summary>
        public Node At(int index, string type)
        {
            AbstractMaterialNode node = _graph.GetNodes<AbstractMaterialNode>().ElementAtOrDefault(index);
            return node != null && node.GetType().Name == type ? new Node(node) : throw Missing($"a {type} at {index} (there is {node?.GetType().Name ?? "nothing"})");
        }

        /// <summary>
        /// Passes what an input of a node takes, a link or a constant, through a function of an HLSL file. Its first
        /// parameter is that value, its last the result.
        /// </summary>
        public Node Through(Node node, string input, Port type, string file, string function, params (string name, Port type, Node from, string output)[] more)
        {
            MaterialSlot slot = Slot(node, input, true);
            IEdge edge = _graph.GetEdges(slot.slotReference).FirstOrDefault();
            Node added = Hlsl(file, function, new[] { ("In", type) }.Concat(more.Select(m => (m.name, m.type))).ToArray(), new[] { ("Out", type) });
            MaterialSlot first = Slot(added, "In", true);
            if (edge != null) _graph.Connect(edge.outputSlot, first.slotReference);
            else if (first is Vector3MaterialSlot three && slot is Vector3MaterialSlot from) three.value = from.value;
            else if (first is Vector2MaterialSlot two && slot is Vector2MaterialSlot from2) two.value = from2.value;
            else if (first is Vector1MaterialSlot one && slot is Vector1MaterialSlot from1) one.value = from1.value;
            else throw new InvalidOperationException($"{_path}: the constant of '{input}', a {slot.GetType().Name}, cannot be passed on.");
            foreach ((string name, Port _, Node other, string output) in more) Connect(other, output, added, name);
            Connect(added, "Out", node, input);
            return added;
        }

        /// <summary>The place of the object in the world.</summary>
        public Node ObjectNode() => Place(new ObjectNode());

        /// <summary>The position in the object's own space.</summary>
        public Node ObjectPosition()
        {
            var node = new PositionNode();
            PopupList spaces = node.spacePopup;
            spaces.selectedEntry = node.validSpaces.IndexOf(CoordinateSpace.Object);
            node.spacePopup = spaces;
            return Place(node);
        }

        /// <summary>An output block, such as <c>SurfaceDescription.Emission</c> or <c>VertexDescription.Position</c>.</summary>
        public Node Output(string descriptor) =>
            new(Only(_graph.GetNodes<BlockNode>().Where(b => $"{b.descriptor.tag}.{b.descriptor.name}" == descriptor), $"block {descriptor}"));

        /// <summary>Exposes the constant of an input as a property with the same default, and links it.</summary>
        public Node Expose(Node node, string input, string name, string reference)
        {
            MaterialSlot slot = Slot(node, input, true);
            AbstractShaderProperty property = slot switch
            {
                Vector1MaterialSlot one => new Vector1ShaderProperty { value = one.value },
                Vector2MaterialSlot two => new Vector2ShaderProperty { value = new Vector4(two.value.x, two.value.y) },
                _ => throw new InvalidOperationException($"{_path}: '{input}' is a {slot.GetType().Name}, which cannot be exposed.")
            };
            Node added = Property(property, name, reference);
            Connect(added, null, node, input);
            return added;
        }

        public Node Float(string name, string reference, float value) =>
            Property(new Vector1ShaderProperty { value = value }, name, reference);

        public Node Colour(string name, string reference, Color value) =>
            Property(new ColorShaderProperty { value = value, colorMode = ColorMode.HDR }, name, reference);

        /// <summary>The position in the world of the fragment, or of the vertex.</summary>
        public Node WorldPosition()
        {
            var node = new PositionNode();
            PopupList spaces = node.spacePopup;
            spaces.selectedEntry = node.validSpaces.IndexOf(CoordinateSpace.AbsoluteWorld);
            node.spacePopup = spaces;
            return Place(node);
        }

        public Node Uv() => Place(new UVNode());

        /// <summary>Adds a node that calls a function of an HLSL file. Inputs and outputs in the order of its parameters.</summary>
        public Node Hlsl(string file, string function, (string name, Port type)[] inputs, (string name, Port type)[] outputs)
        {
            string guid = AssetDatabase.AssetPathToGUID(file);
            if (string.IsNullOrEmpty(guid)) throw new ArgumentException($"{file} does not exist.");
            var node = new CustomFunctionNode { sourceType = HlslSourceType.File, functionName = function, functionSource = guid };
            int id = 0;
            foreach ((string name, Port type) in inputs) node.AddSlot(NewSlot(id++, name, type, SlotType.Input));
            foreach ((string name, Port type) in outputs) node.AddSlot(NewSlot(id++, name, type, SlotType.Output));
            return Place(node);
        }

        /// <summary>Connects an output, by name or the only one, to an input.</summary>
        public void Connect(Node from, string output, Node to, string input)
        {
            MaterialSlot source = Slot(from, output, false), target = Slot(to, input, true);
            if (_graph.Connect(source.slotReference, target.slotReference) == null)
                throw new InvalidOperationException($"{_path}: Shader Graph refused to connect {output} to {input}.");
        }

        private static MaterialSlot NewSlot(int id, string name, Port type, SlotType direction) => type switch
        {
            Port.Float => new Vector1MaterialSlot(id, name, name, direction, 0f),
            Port.Vector2 => new Vector2MaterialSlot(id, name, name, direction, Vector2.zero),
            _ => new Vector3MaterialSlot(id, name, name, direction, Vector3.zero)
        };

        private Node Property(AbstractShaderProperty property, string name, string reference)
        {
            property.displayName = name;
            property.overrideReferenceName = reference;
            _graph.AddGraphInput(property);
            var node = new PropertyNode();
            Place(node);
            node.property = property;
            return new Node(node);
        }

        private Node Place(AbstractMaterialNode node)
        {
            DrawState draw = node.drawState;
            draw.position = new Rect(-1400f + 300f * (_nextY % 2), -400f + 110f * _nextY++, 0f, 0f);
            node.drawState = draw;
            _graph.AddNode(node);
            return new Node(node);
        }

        private MaterialSlot Slot(Node node, string name, bool input)
        {
            var slots = new List<MaterialSlot>();
            if (input) node.Model.GetInputSlots(slots); else node.Model.GetOutputSlots(slots);
            if (name == null && slots.Count == 1) return slots[0];
            return slots.FirstOrDefault(s => s.RawDisplayName() == name)
                   ?? throw Missing($"{(input ? "input" : "output")} '{name}' of {node.Model.name} (it has {string.Join(", ", slots.Select(s => s.RawDisplayName()))})");
        }

        private T Only<T>(IEnumerable<T> found, string what)
        {
            T[] all = found.ToArray();
            return all.Length == 1 ? all[0] : throw Missing($"exactly one {what} (there are {all.Length})");
        }

        private Exception Missing(string what) =>
            new InvalidOperationException($"{_path} does not have {what}: Unity has changed the sample, or it is opened already.");
    }
}
