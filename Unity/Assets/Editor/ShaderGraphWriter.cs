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

        private int SlotId(object node, string name, bool input)
        {
            IList slots = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(_slotType));
            Method(_nodeType, input ? "GetInputSlots" : "GetOutputSlots", 1)
                .MakeGenericMethod(_slotType).Invoke(node, new object[] { slots });
            MethodInfo displayName = Method(_slotType, "RawDisplayName", 0);
            PropertyInfo id = Property(_slotType, "id");
            if (name == null && slots.Count == 1)
                return (int)id.GetValue(slots[0]);
            List<string> names = new();
            foreach (object slot in slots)
            {
                string slotName = (string)displayName.Invoke(slot, null);
                if (slotName == name)
                    return (int)id.GetValue(slot);
                names.Add(slotName);
            }
            throw new InvalidOperationException(
                $"{node.GetType().Name} has no {(input ? "input" : "output")} '{name}'. It has: {string.Join(", ", names)}.");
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
