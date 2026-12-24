using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.VFX;
using UnityEditor.VFX.UI;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals.Graphs
{
    /// <summary>
    /// Opens a Visual Effect Graph from code (Design §7): a constant becomes an exposed property with the
    /// same default, an event with a payload is added, a block or an operator from an HLSL file is added.
    /// Unity's graph classes are internal. This assembly bears one of the names Unity's editor assembly
    /// makes its internals visible to, so the classes are used as they are, with no reflection and
    /// nothing compiled into Unity's assembly; when a version of Unity moves them, this folder fails to
    /// compile and nothing else does.
    /// <para>
    /// Nodes are found by type, by the title of their context and by their order, and a node that is not
    /// there is an error: a sample that Unity has changed is not opened wrongly in silence.
    /// </para>
    /// </summary>
    public sealed class VfxGraphEdit
    {
        /// <summary>A context, a block or an operator of the graph.</summary>
        public readonly struct Node
        {
            internal readonly VFXModel Model;
            internal Node(VFXModel model) => Model = model;
        }

        /// <summary>A value that can be linked to inputs.</summary>
        public readonly struct Value
        {
            internal readonly VFXSlot Slot;
            internal Value(VFXSlot slot) => Slot = slot;
        }

        private readonly VFXGraph _graph;
        private readonly string _path;
        private float _nextY;

        private VfxGraphEdit(VFXGraph graph, string path)
        {
            _graph = graph;
            _path = path;
        }

        internal static VFXGraph LoadGraph(string assetPath)
        {
            var asset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(assetPath);
            if (asset == null) throw new ArgumentException($"{assetPath} is no visual effect.");
            return asset.GetResource().GetGraph();
        }

        /// <summary>Edits the graph at a path, saves it and imports it. Throws when the result does not compile.</summary>
        public static void Edit(string assetPath, Action<VfxGraphEdit> edit)
        {
            VFXGraph graph = LoadGraph(assetPath);
            var editor = new VfxGraphEdit(graph, assetPath);
            edit(editor);
            foreach (VFXParameter parameter in graph.children.OfType<VFXParameter>())
                parameter.ValidateNodes();
            graph.BuildParameterInfo();
            graph.visualEffectResource.WriteAssetWithSubAssets();
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            string[] errors = Errors(assetPath);
            if (errors.Length > 0) throw new InvalidOperationException($"{assetPath} does not compile:\n{string.Join("\n", errors)}");
        }

        /// <summary>Errors of the compiled shaders of an effect; empty when it compiled.</summary>
        public static string[] Errors(string assetPath)
        {
            var errors = new List<string>();
            foreach (UnityEngine.Object part in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (part is ComputeShader compute)
                {
                    // A kernel is compiled when it is first asked about, not when the effect is imported.
                    compute.IsSupported(0);
                    errors.AddRange(ShaderUtil.GetComputeShaderMessages(compute)
                        .Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).Select(m => $"{part.name}: {m.message} ({m.file}:{m.line})"));
                }
                else if (part is Shader shader)
                    errors.AddRange(ShaderUtil.GetShaderMessages(shader)
                        .Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).Select(m => $"{part.name}: {m.message} ({m.file}:{m.line})"));
            }
            return errors.ToArray();
        }

        // ---- finding ----------------------------------------------------------------------------

        /// <summary>A context by its type's name (<c>VFXBasicInitialize</c>) and, where there are several, its title.</summary>
        public Node Context(string type, string label = null) => new(Only(
            _graph.children.OfType<VFXContext>().Where(c => c.GetType().Name == type && (label == null || c.label == label)), $"{type} '{label}'"));

        /// <summary>A block of a context by its type's name, the first unless <paramref name="nth"/> says otherwise.</summary>
        public Node Block(Node context, string type, int nth = 0) => new(
            ((VFXContext)context.Model).children.Where(b => b.GetType().Name == type).ElementAtOrDefault(nth)
            ?? throw Missing($"block {type} #{nth}"));

        /// <summary>
        /// A node by its place in Unity's file, for operators, which have no name. The type is checked, so a graph
        /// that Unity has changed is an error. Nodes this class adds come after all of Unity's.
        /// </summary>
        public Node At(int index, string type)
        {
            VFXModel model = _graph.children.ElementAtOrDefault(index);
            return model != null && model.GetType().Name == type ? new Node(model)
                : throw Missing($"a {type} at {index} (there is {(model != null ? model.GetType().Name : "nothing")})");
        }

        /// <summary>The operator that feeds an input.</summary>
        public Node Feeding(Node node, string input)
        {
            VFXSlot source = Input(node, input).LinkedSlots.FirstOrDefault() ?? throw Missing($"a link into {input}");
            return new Node((VFXModel)source.owner);
        }

        // ---- values -----------------------------------------------------------------------------

        /// <summary>
        /// Turns the constant of an input into an exposed property with the same value, and returns it.
        /// </summary>
        public Value Expose(Node node, string input, string name, string tooltip)
        {
            VFXSlot slot = Input(node, input);
            if (slot.HasLink(true)) throw new InvalidOperationException($"{_path}: '{input}' is linked: it has no constant to expose.");
            Value value = Property(name, slot.property.type, slot.value, tooltip);
            Link(value, node, input);
            return value;
        }

        /// <summary>Adds an exposed property.</summary>
        public Value Property(string name, Type type, object value, string tooltip)
        {
            if (_graph.children.OfType<VFXParameter>().Any(p => p.exposedName == name))
                throw new InvalidOperationException($"{_path} has a property '{name}' already.");
            var parameter = ScriptableObject.CreateInstance<VFXParameter>();
            parameter.Init(type);
            Add(parameter);
            parameter.SetSettingValue("m_ExposedName", name);
            parameter.SetSettingValue("m_Exposed", true);
            parameter.category = "Sonosthesia";
            parameter.tooltip = tooltip;
            parameter.order = _graph.children.OfType<VFXParameter>().Max(p => p.order) + 1;
            if (value != null) parameter.value = value;
            return new Value(parameter.outputSlots[0]);
        }

        /// <summary>Exposes a property the graph has and keeps to itself, as it is.</summary>
        public void Expose(string property)
        {
            VFXParameter parameter = Only(_graph.children.OfType<VFXParameter>().Where(p => p.exposedName == property), $"property '{property}'");
            parameter.SetSettingValue("m_Exposed", true);
        }

        /// <summary>An output of a property the graph has, by its path, such as <c>sphere.transform.position</c>.</summary>
        public Value Existing(string property, string path = null)
        {
            VFXParameter parameter = Only(_graph.children.OfType<VFXParameter>().Where(p => p.exposedName == property), $"property '{property}'");
            // A node of a property is shown where it is used; ask for one, so that the link is drawn.
            VFXSlot slot = parameter.outputSlots[0];
            foreach (string part in (path ?? "").Split('.', StringSplitOptions.RemoveEmptyEntries))
                slot = slot.children.FirstOrDefault(s => s.name == part) ?? throw Missing($"'{path}' of {property}");
            return new Value(slot);
        }

        /// <summary>Seconds since the last step.</summary>
        public Value DeltaTime() => BuiltIn(VFXDynamicBuiltInParameter.BuiltInFlag.VfxDeltaTime);

        /// <summary>Seconds since the effect began.</summary>
        public Value TotalTime() => BuiltIn(VFXDynamicBuiltInParameter.BuiltInFlag.VfxTotalTime);

        /// <summary>
        /// Everything Unity's graph moves with the total time moves with <c>time × own + phase</c>. With own at 1 and the
        /// phase at 0 nothing changes. Only for noise and flicker: where the time carries a position, own leaving 1
        /// would run back through all of it.
        /// </summary>
        public void Retime(Value own, Value phase)
        {
            var fed = new List<VFXSlot>();
            foreach (VFXDynamicBuiltInParameter clock in _graph.children.OfType<VFXDynamicBuiltInParameter>())
                if (((int)(VFXDynamicBuiltInParameter.BuiltInFlag)clock.GetSettingValue("m_BuiltInParameters") & (int)VFXDynamicBuiltInParameter.BuiltInFlag.VfxTotalTime) != 0)
                    fed.AddRange(clock.outputSlots.Where(s => s.name.Replace(" ", "").EndsWith("TotalTime", StringComparison.OrdinalIgnoreCase)).SelectMany(s => s.LinkedSlots).ToArray());
            if (fed.Count == 0) throw Missing("anything the total time feeds");
            Value time = TotalTime();
            VFXSlot scaled = Operation<UnityEditor.VFX.Operator.Multiply>(time.Slot, own.Slot);
            VFXSlot moved = Operation<UnityEditor.VFX.Operator.Add>(scaled, phase.Slot);
            foreach (VFXSlot input in fed)
            {
                input.UnlinkAll();
                Must(input.Link(moved), "the time");
            }
        }

        private VFXSlot Operation<T>(VFXSlot a, VFXSlot b) where T : VFXOperatorNumericCascadedUnified
        {
            var operation = ScriptableObject.CreateInstance<T>();
            Add(operation);
            operation.SetOperandType(0, typeof(float));
            operation.SetOperandType(1, typeof(float));
            Must(operation.inputSlots[0].Link(a), "an operation");
            Must(operation.inputSlots[1].Link(b), "an operation");
            return operation.outputSlots[0];
        }

        /// <summary>A block that acts under a condition of Unity's acts too while a value is above nothing.</summary>
        public void AlsoWhile(Node block, Value amount)
        {
            VFXSlot active = ((VFXBlock)block.Model).activationSlot;
            VFXSlot fed = active.LinkedSlots.FirstOrDefault() ?? throw Missing("a condition on the block");
            var compare = ScriptableObject.CreateInstance<UnityEditor.VFX.Operator.Condition>();
            Add(compare);
            compare.SetSettingValue("condition", VFXCondition.Greater);
            Must(compare.inputSlots[0].Link(amount.Slot), "a comparison");
            compare.inputSlots[1].value = 0.01f;
            var either = ScriptableObject.CreateInstance<UnityEditor.VFX.Operator.LogicalOr>();
            Add(either);
            active.UnlinkAll();
            Must(either.inputSlots[0].Link(fed), "a condition");
            Must(either.inputSlots[1].Link(compare.outputSlots[0]), "a condition");
            Must(active.Link(either.outputSlots[0]), "the block's condition");
        }

        /// <summary>The matrix from the world to the effect, for what is given in the world.</summary>
        public Value WorldToLocal() => BuiltIn(VFXDynamicBuiltInParameter.BuiltInFlag.WorldToLocal);

        private Value BuiltIn(VFXDynamicBuiltInParameter.BuiltInFlag flag)
        {
            var node = ScriptableObject.CreateInstance<VFXDynamicBuiltInParameter>();
            Add(node);
            node.SetSettingValue("m_BuiltInParameters", flag);
            return new Value(node.outputSlots[0]);
        }

        /// <summary>An attribute of the event that spawned the particle.</summary>
        public Value Source(string attribute)
        {
            var node = ScriptableObject.CreateInstance<VFXAttributeParameter>();
            Add(node);
            node.SetSettingValue("attribute", attribute);
            node.SetSettingValue("location", VFXAttributeLocation.Source);
            return new Value(node.outputSlots[0]);
        }

        /// <summary>
        /// Puts a multiplication between an input and what fed it. With <paramref name="factor"/> at 1 nothing changes.
        /// </summary>
        public void Multiply(Node node, string input, Value factor) =>
            Between(node, input, factor, ScriptableObject.CreateInstance<UnityEditor.VFX.Operator.Multiply>());

        /// <summary>Puts an addition between an input and what fed it. With <paramref name="term"/> at 0 nothing changes.</summary>
        public void AddTo(Node node, string input, Value term) =>
            Between(node, input, term, ScriptableObject.CreateInstance<UnityEditor.VFX.Operator.Add>());

        private void Between(Node node, string input, Value other, VFXOperatorNumericCascadedUnified operation)
        {
            VFXSlot slot = Input(node, input);
            VFXSlot fed = slot.LinkedSlots.FirstOrDefault();
            Add(operation);
            Type type = slot.property.type;
            operation.SetOperandType(0, type);
            operation.SetOperandType(1, typeof(float));
            if (fed != null)
            {
                slot.UnlinkAll();
                Must(operation.inputSlots[0].Link(fed), $"{input} into an operation");
            }
            else operation.inputSlots[0].value = slot.value;
            Must(operation.inputSlots[1].Link(other.Slot), "a factor or a term");
            Must(slot.Link(operation.outputSlots[0]), input);
        }

        /// <summary>Links a value to an input, in place of what fed it.</summary>
        public void Link(Value value, Node node, string input)
        {
            VFXSlot slot = Input(node, input);
            slot.UnlinkAll();
            Must(slot.Link(value.Slot), input);
        }

        // ---- events and blocks -------------------------------------------------------------------

        /// <summary>Adds a float attribute the graph does not have, such as <c>strength</c>. It reads 0 where nobody writes it.</summary>
        public void FloatAttribute(string name, string description)
        {
            if (!_graph.TryAddCustomAttribute(name, VFXValueType.Float, description, false, out _))
                throw new InvalidOperationException($"{_path}: the attribute '{name}' was refused.");
        }

        /// <summary>Adds an event and links it to a context: straight into an Initialize, several in one frame each keep their payload.</summary>
        public void Event(string name, Node context)
        {
            var added = ScriptableObject.CreateInstance<VFXBasicEvent>();
            Add(added);
            added.SetSettingValue("eventName", name);
            added.LinkTo((VFXContext)context.Model);
        }

        /// <summary>
        /// Adds a block that runs a function of an HLSL file, at an index or at the end of the context, and
        /// links its inputs, named as the function's parameters.
        /// </summary>
        public Node Hlsl(Node context, string file, string function, int index, params (string input, Value value)[] inputs)
        {
            var include = AssetDatabase.LoadAssetAtPath<ShaderInclude>(file);
            if (include == null) throw new ArgumentException($"{file} is no shader include.");
            var block = ScriptableObject.CreateInstance<UnityEditor.VFX.Block.CustomHLSL>();
            block.SetSettingValue("m_BlockName", ObjectNames.NicifyVariableName(function));
            block.SetSettingValue("m_ShaderFile", include);
            var choice = new MultipleValuesChoice<string> { values = new List<string> { function } };
            choice.SetSelection(function);
            block.SetSettingValue("m_AvailableFunction", choice);
            ((VFXContext)context.Model).AddChild(block, index);
            block.Invalidate(VFXModel.InvalidationCause.kSettingChanged);
            var node = new Node(block);
            foreach ((string input, Value value) in inputs) // Unity names a parameter with a prefix of its own.
                Link(value, node, UnityEditor.VFX.Block.CustomHLSL.parameterPrefix + input);
            return node;
        }

        // ---- helpers ------------------------------------------------------------------------------

        private void Add(VFXModel model)
        {
            // Beside the graph, on its left, one under the other: an opened copy shows what was added.
            float left = _graph.children.Min(m => m.position.x);
            model.position = new Vector2(left - (_nextY == 0f ? 400f : 0f), _nextY);
            _nextY += 120f;
            _graph.AddChild(model);
        }

        private VFXSlot Input(Node node, string path)
        {
            var container = (IVFXSlotContainer)node.Model;
            string[] parts = path.Split('.');
            VFXSlot slot = container.inputSlots.FirstOrDefault(s => s.name == parts[0]);
            for (int i = 1; i < parts.Length && slot != null; i++)
                slot = slot.children.FirstOrDefault(s => s.name == parts[i]);
            return slot ?? throw Missing($"input '{path}' of {node.Model.GetType().Name} (it has {string.Join(", ", container.inputSlots.Select(s => s.name))})");
        }

        private T Only<T>(IEnumerable<T> found, string what)
        {
            T[] all = found.ToArray();
            return all.Length == 1 ? all[0] : throw Missing($"exactly one {what} (there are {all.Length})");
        }

        private void Must(bool linked, string what)
        {
            if (!linked) throw new InvalidOperationException($"{_path}: Visual Effect Graph refused to link {what}.");
        }

        private Exception Missing(string what) =>
            new InvalidOperationException($"{_path} does not have {what}: Unity has changed the sample, or it is opened already.");
    }
}
