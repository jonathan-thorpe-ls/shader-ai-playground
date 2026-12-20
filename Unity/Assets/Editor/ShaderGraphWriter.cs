using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ReactiveGeometry.Editor
{
    /// <summary>
    /// Builds a URP Lit Shader Graph from code, so a demo's graph is reproducible and
    /// its file is always in the format this Shader Graph version writes. Shader Graph
    /// has no public authoring API: this drives its internal types by reflection and
    /// fails with the missing type or member named if a later version moves them.
    /// </summary>
    internal sealed class ShaderGraphWriter
    {
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private const string GraphNamespace = "UnityEditor.ShaderGraph.";
        private const string TargetNamespace = "UnityEditor.Rendering.Universal.ShaderGraph.";

        private static readonly string[] VertexBlocks = { "Position", "Normal", "Tangent" };
        private static readonly string[] SurfaceBlocks =
            { "BaseColor", "NormalTS", "Metallic", "Smoothness", "Emission", "Occlusion" };

        private readonly Assembly _assembly;
        private readonly Type _graphType;
        private readonly Type _nodeType;
        private readonly Type _slotType;
        private readonly Type _blockType;
        private readonly Type _surfaceFields;
        private readonly object _graph;
        private readonly object _target;

        /// <param name="menuPath">Where the shader appears in a material's shader menu.</param>
        public ShaderGraphWriter(string menuPath)
        {
            _assembly = Find("Unity.ShaderGraph.Editor", GraphNamespace + "GraphData");
            Assembly universal = Find("Unity.RenderPipelines.Universal.Editor", TargetNamespace + "UniversalTarget");
            _graphType = GraphType("GraphData");
            _nodeType = GraphType("AbstractMaterialNode");
            _slotType = GraphType("MaterialSlot");
            _blockType = GraphType("BlockNode");
            Type descriptorType = GraphType("BlockFieldDescriptor");
            Type targetType = GraphType("Target");
            Type blockFields = GraphType("BlockFields");
            Type vertexFields = Nested(blockFields, "VertexDescription");
            _surfaceFields = Nested(blockFields, "SurfaceDescription");

            object target = Activator.CreateInstance(Required(universal, TargetNamespace + "UniversalTarget"), true);
            _target = target;
            bool lit = (bool)Call(target, "TrySetActiveSubTarget",
                Required(universal, TargetNamespace + "UniversalLitSubTarget"));
            if (!lit)
                throw new InvalidOperationException("The Universal target has no Lit sub-target.");

            Array blocks = Array.CreateInstance(descriptorType, VertexBlocks.Length + SurfaceBlocks.Length);
            for (int index = 0; index < VertexBlocks.Length; index++)
                blocks.SetValue(StaticField(vertexFields, VertexBlocks[index]), index);
            for (int index = 0; index < SurfaceBlocks.Length; index++)
                blocks.SetValue(StaticField(_surfaceFields, SurfaceBlocks[index]), VertexBlocks.Length + index);
            Array targets = Array.CreateInstance(targetType, 1);
            targets.SetValue(target, 0);

            _graph = Activator.CreateInstance(_graphType, true);
            Call(_graph, "AddContexts");
            Call(_graph, "InitializeOutputs", targets, blocks);
            Type category = GraphType("CategoryData");
            Call(_graph, "AddCategory", Method(category, "DefaultCategory", 1).Invoke(null, new object[] { null }));
            Property(_graphType, "path").SetValue(_graph, menuPath);
        }

        /// <summary>
        /// Which faces the Universal target draws: <c>Front</c> (the default), <c>Back</c> or
        /// <c>Both</c> (Reactive Geometry Phase 9, R8: open surfaces seen from both sides).
        /// </summary>
        public void RenderFace(string face)
        {
            PropertyInfo info = Property(_target.GetType(), "renderFace");
            info.SetValue(_target, Enum.Parse(info.PropertyType, face));
        }

        /// <summary>Adds a node of a Shader Graph node type, such as <c>LerpNode</c>, at a graph position.</summary>
        public object Node(string typeName, float x, float y)
        {
            object node = Activator.CreateInstance(GraphType(typeName), true);
            PropertyInfo drawState = Property(_nodeType, "drawState");
            object state = drawState.GetValue(node);
            Property(state.GetType(), "expanded").SetValue(state, true);
            Property(state.GetType(), "position").SetValue(state, new Rect(x, y, 0f, 0f));
            drawState.SetValue(node, state);
            Call(_graph, "AddNode", node, true);
            return node;
        }

        /// <summary>Sets a property of a node, such as a UV node's <c>uvChannel</c>. Enums take their integer value.</summary>
        public void Set(object node, string property, object value)
        {
            PropertyInfo info = Property(node.GetType(), property);
            if (!info.CanWrite)
            {
                // A read-only property (the Position node's space): its serialized field, m_<Name>.
                FieldInfo field = BackingField(node.GetType(), "m_" + char.ToUpperInvariant(property[0]) + property.Substring(1));
                field.SetValue(node, field.FieldType.IsEnum ? Enum.ToObject(field.FieldType, value) : value);
                return;
            }
            info.SetValue(node, info.PropertyType.IsEnum ? Enum.ToObject(info.PropertyType, value) : value);
        }

        /// <summary>Adds a colour property to the blackboard and a node that reads it.</summary>
        public object Color(string displayName, string referenceName, Color value, bool hdr, float x, float y)
        {
            object input = Input("ColorShaderProperty", displayName, referenceName, value);
            if (hdr)
            {
                PropertyInfo mode = Property(input.GetType(), "colorMode");
                mode.SetValue(input, Enum.Parse(mode.PropertyType, "HDR"));
            }
            return PropertyNode(input, x, y);
        }

        /// <summary>Adds a float property to the blackboard and a node that reads it.</summary>
        public object Float(string displayName, string referenceName, float value, float x, float y) =>
            PropertyNode(Input("Vector1ShaderProperty", displayName, referenceName, value), x, y);

        /// <summary>One of the Lit surface blocks: BaseColor, Smoothness, Emission and so on.</summary>
        public object SurfaceBlock(string name)
        {
            object wanted = StaticField(_surfaceFields, name);
            MethodInfo getNodes = Method(_graphType, "GetNodes", 0).MakeGenericMethod(_blockType);
            PropertyInfo descriptor = Property(_blockType, "descriptor");
            foreach (object block in (IEnumerable)getNodes.Invoke(_graph, null))
            {
                if (ReferenceEquals(descriptor.GetValue(block), wanted))
                    return block;
            }
            throw new InvalidOperationException($"The graph has no surface block '{name}'.");
        }

        /// <summary>
        /// Connects an output to an input, by the slot names the node shows. A null
        /// name means the node's only output or input (property nodes and blocks).
        /// </summary>
        public void Connect(object from, string output, object to, string input)
        {
            object edge = Call(_graph, "Connect",
                Call(from, "GetSlotReference", SlotId(from, output, false)),
                Call(to, "GetSlotReference", SlotId(to, input, true)));
            if (edge == null)
                throw new InvalidOperationException(
                    $"Shader Graph refused {from.GetType().Name}.{output ?? "output"} to " +
                    $"{to.GetType().Name}.{input ?? "input"}.");
        }

        // ---- Ports and helpers (model importer phase 2, M9b). A helper emits a small cluster
        // of stock nodes, laid out from (x, y) towards the right, and returns its output. They
        // are code that writes nodes, not sub-graph assets.

        /// <summary>An output of a node: the node and the slot name, null for its only output.</summary>
        public readonly struct Port
        {
            public readonly object Node;
            public readonly string Slot;

            public Port(object node, string slot = null)
            {
                Node = node;
                Slot = slot;
            }
        }

        /// <summary>Connects a port to an input, by the slot name the node shows.</summary>
        public void Connect(Port from, object to, string input) => Connect(from.Node, from.Slot, to, input);

        /// <summary>A float property on the blackboard, as a port.</summary>
        public Port FloatPort(string displayName, string referenceName, float value, float x, float y) =>
            new(Float(displayName, referenceName, value, x, y));

        /// <summary>A colour property on the blackboard, as a port.</summary>
        public Port ColorPort(string displayName, string referenceName, Color value, bool hdr, float x, float y) =>
            new(Color(displayName, referenceName, value, hdr, x, y));

        /// <summary>A constant: a Float node with its value set.</summary>
        public Port Constant(float value, float x, float y)
        {
            object node = Node("Vector1Node", x, y);
            SetInput(node, "X", value);
            return new Port(node, "Out");
        }

        /// <summary>Sets the value an unconnected input holds, in every component.</summary>
        public void SetInput(object node, string input, float value)
        {
            object slot = FindSlot(node, input, true);
            PropertyInfo property = Property(slot.GetType(), "value");
            Type type = property.PropertyType;
            object boxed;
            if (type == typeof(float)) boxed = value;
            else if (type == typeof(Vector2)) boxed = new Vector2(value, value);
            else if (type == typeof(Vector3)) boxed = new Vector3(value, value, value);
            else if (type == typeof(Vector4)) boxed = new Vector4(value, value, value, value);
            else if (type == typeof(Matrix4x4))
            {
                Matrix4x4 matrix = default;
                for (int index = 0; index < 16; index++)
                    matrix[index] = value;
                boxed = matrix;
            }
            else
                throw new InvalidOperationException($"{node.GetType().Name}.{input} holds a {type.Name}, not a number.");
            property.SetValue(slot, boxed);
        }

        /// <summary>A node of <paramref name="typeName"/> fed by the given ports, returning its output <paramref name="output"/>.</summary>
        public Port Op(string typeName, float x, float y, string output, params (string input, Port from)[] inputs)
        {
            object node = Node(typeName, x, y);
            foreach ((string input, Port from) in inputs)
                Connect(from, node, input);
            return new Port(node, output);
        }

        private Port Binary(string typeName, Port a, Port b, float x, float y) =>
            Op(typeName, x, y, "Out", ("A", a), ("B", b));

        public Port Add(Port a, Port b, float x, float y) => Binary("AddNode", a, b, x, y);
        public Port Subtract(Port a, Port b, float x, float y) => Binary("SubtractNode", a, b, x, y);
        public Port Multiply(Port a, Port b, float x, float y) => Binary("MultiplyNode", a, b, x, y);
        public Port Lerp(Port a, Port b, Port t, float x, float y) => Op("LerpNode", x, y, "Out", ("A", a), ("B", b), ("T", t));
        public Port OneMinus(Port value, float x, float y) => Op("OneMinusNode", x, y, "Out", ("In", value));
        public Port Smoothstep(Port edge1, Port edge2, Port value, float x, float y) =>
            Op("SmoothstepNode", x, y, "Out", ("Edge1", edge1), ("Edge2", edge2), ("In", value));

        /// <summary>One component (R, G, B or A) of a texture coordinate set: a static channel slot.</summary>
        public Port StaticChannel(int uvChannel, string component, float x, float y)
        {
            object uv = Node("UVNode", x, y);
            Set(uv, "uvChannel", uvChannel);
            return Op("SplitNode", x + 200f, y, component, ("In", new Port(uv, "Out")));
        }

        /// <summary>One component (R, G, B or A) of the vertex colour: a dynamic channel slot.</summary>
        public Port DynamicChannel(string component, float x, float y) =>
            Op("SplitNode", x + 200f, y, component, ("In", new Port(Node("VertexColorNode", x, y), "Out")));

        /// <summary>The position in object space: patterns that stay on the model as it moves.</summary>
        public Port ObjectPosition(float x, float y)
        {
            object node = Node("PositionNode", x, y);
            Set(node, "space", 0);
            return new Port(node, "Out");
        }

        /// <summary>
        /// A front over a field in 0 to 1: coverage is 1 where the field is below the position
        /// (reached) and 0 ahead of it, easing over the width; the rim, 4c(1 - c), is a bright
        /// line on its edge. The per-pixel twin of the Front weight.
        /// </summary>
        public Port Front(Port field, Port position, Port width, out Port rim, float x, float y)
        {
            Port start = Subtract(position, width, x, y);
            Port eased = Smoothstep(start, position, field, x + 200f, y);
            Port coverage = OneMinus(eased, x + 400f, y);
            rim = Multiply(Multiply(coverage, eased, x + 600f, y + 120f), Constant(4f, x + 400f, y + 240f), x + 800f, y + 120f);
            return coverage;
        }

        /// <summary>
        /// Rings of equal field value: (0.5 + 0.5 sin(2π (cycles × field − phase)))^sharpness.
        /// A sharpness of 1 gives broad waves, larger values thin rings.
        /// </summary>
        public Port Rings(Port field, Port cycles, Port phase, Port sharpness, float x, float y)
        {
            Port turns = Subtract(Multiply(field, cycles, x, y), phase, x + 200f, y);
            Port sine = Op("SineNode", x + 600f, y, "Out", ("In", Multiply(turns, Constant(2f * Mathf.PI, x + 200f, y + 120f), x + 400f, y)));
            Port half = Constant(0.5f, x + 600f, y + 120f);
            Port crest = Add(Multiply(sine, half, x + 800f, y), half, x + 1000f, y);
            return Op("PowerNode", x + 1200f, y, "Out", ("A", crest), ("B", sharpness));
        }

        public enum PatternKind
        {
            /// <summary>Cells, as crystals or scales: Voronoi distance.</summary>
            Cells,
            /// <summary>A cloud: gradient noise.</summary>
            Cloud
        }

        /// <summary>A pattern with no texture asset, from stock nodes, over 2D coordinates.</summary>
        public Port Pattern(PatternKind kind, Port coordinates, Port scale, float x, float y) =>
            kind == PatternKind.Cells
                ? Op("VoronoiNode", x, y, "Out", ("UV", coordinates), ("CellDensity", scale))
                : Op("GradientNoiseNode", x, y, "Out", ("UV", coordinates), ("Scale", scale));

        /// <summary>
        /// Coordinates that slide along the surface: the field (such as SurfaceDistance) plus an
        /// offset as the first, <paramref name="across"/> (such as an object-space height) as the
        /// second. Feed them to <see cref="Pattern"/> and drive the offset.
        /// </summary>
        public Port Scroll(Port along, Port offset, Port across, float x, float y) =>
            Op("CombineNode", x + 200f, y, "RG", ("R", Add(along, offset, x, y)), ("G", across));

        /// <summary>
        /// Light through thin parts: colour × strength where the thickness (0 to 1 by its range)
        /// is below the reach, fading to nothing at it.
        /// </summary>
        public Port Translucency(Port thickness, Port reach, Port color, Port strength, float x, float y)
        {
            Port thin = OneMinus(Smoothstep(Constant(0f, x, y + 120f), reach, thickness, x + 200f, y), x + 400f, y);
            return Multiply(Multiply(color, strength, x + 400f, y + 160f), thin, x + 600f, y);
        }

        /// <summary>A highlight on ridges: colour where the sharpness passes the threshold, easing over the softness.</summary>
        public Port EdgeGlow(Port sharpness, Port threshold, Port softness, Port color, float x, float y)
        {
            Port edge = Smoothstep(threshold, Add(threshold, softness, x, y + 120f), sharpness, x + 200f, y);
            return Multiply(color, edge, x + 400f, y);
        }

        /// <summary>Writes the graph, imports it and returns its shader; throws on shader errors.</summary>
        public Shader Write(string assetPath)
        {
            Method(GraphType("FileUtilities"), "WriteShaderGraphToDisk", 2).Invoke(null, new[] { assetPath, _graph });
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(assetPath);
            if (shader == null)
                throw new InvalidOperationException($"{assetPath} imported without a shader.");
            string[] errors = ShaderUtil.GetShaderMessages(shader)
                .Where(message => message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                .Select(message => message.message)
                .ToArray();
            if (errors.Length > 0)
                throw new InvalidOperationException($"{assetPath} has shader errors:\n" + string.Join("\n", errors));
            return shader;
        }

        private object Input(string typeName, string displayName, string referenceName, object value)
        {
            Type type = Required(_assembly, GraphNamespace + "Internal." + typeName);
            object input = Activator.CreateInstance(type, true);
            Property(type, "displayName").SetValue(input, displayName);
            Property(type, "overrideReferenceName").SetValue(input, referenceName);
            Property(type, "value").SetValue(input, value);
            Call(_graph, "AddGraphInput", input, -1);
            return input;
        }

        private object PropertyNode(object input, float x, float y)
        {
            object node = Node("PropertyNode", x, y);
            // Setting the property gives the node its output slot.
            Property(node.GetType(), "property").SetValue(node, input);
            return node;
        }

        private int SlotId(object node, string name, bool input) =>
            (int)Property(_slotType, "id").GetValue(FindSlot(node, name, input));

        private object FindSlot(object node, string name, bool input)
        {
            IList slots = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(_slotType));
            Method(_nodeType, input ? "GetInputSlots" : "GetOutputSlots", 1)
                .MakeGenericMethod(_slotType).Invoke(node, new object[] { slots });
            MethodInfo displayName = Method(_slotType, "RawDisplayName", 0);
            if (name == null && slots.Count == 1)
                return slots[0];
            List<string> names = new();
            foreach (object slot in slots)
            {
                string slotName = (string)displayName.Invoke(slot, null);
                if (slotName == name)
                    return slot;
                names.Add(slotName);
            }
            throw new InvalidOperationException(
                $"{node.GetType().Name} has no {(input ? "input" : "output")} '{name}'. It has: {string.Join(", ", names)}.");
        }

        private static FieldInfo BackingField(Type type, string name)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField(name, Any | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
            }
            throw new InvalidOperationException($"{type.Name} has no writable property or field for {name}.");
        }

        private Type GraphType(string name) => Required(_assembly, GraphNamespace + name);

        /// <summary>The assembly that holds a type, found through that type (no scan of loaded assemblies).</summary>
        private static Assembly Find(string assemblyName, string typeName) =>
            (Type.GetType($"{typeName}, {assemblyName}")
             ?? throw new InvalidOperationException($"{assemblyName} is not loaded or has no {typeName}; is its package installed?"))
            .Assembly;

        private static Type Required(Assembly assembly, string name) =>
            assembly.GetType(name) ?? throw new InvalidOperationException($"{assembly.GetName().Name} has no type {name}.");

        private static Type Nested(Type type, string name) =>
            type.GetNestedType(name, Any) ?? throw new InvalidOperationException($"{type.Name} has no nested type {name}.");

        private static object StaticField(Type type, string name) =>
            (type.GetField(name, Any) ?? throw new InvalidOperationException($"{type.Name} has no field {name}."))
            .GetValue(null);

        private static PropertyInfo Property(Type type, string name) =>
            type.GetProperty(name, Any) ?? throw new InvalidOperationException($"{type.Name} has no property {name}.");

        private static MethodInfo Method(Type type, string name, int parameterCount) =>
            type.GetMethods(Any).FirstOrDefault(method =>
                method.Name == name && method.GetParameters().Length == parameterCount)
            ?? throw new InvalidOperationException(
                $"{type.Name} has no method {name} with {parameterCount} parameter(s).");

        private static object Call(object target, string name, params object[] arguments)
        {
            return Method(target.GetType(), name, arguments.Length).Invoke(target, arguments);
        }
    }
}
