using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.VFX;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals.Graphs
{
    /// <summary>
    /// Writes a Visual Effect Graph as text: its contexts with their blocks, settings, slot values and
    /// links, its operators and its properties. For reading an effect before opening it, and for
    /// comparing an opened copy with Unity's.
    /// </summary>
    public static class VfxGraphDump
    {
        public static string Dump(string assetPath)
        {
            VFXGraph graph = VfxGraphEdit.LoadGraph(assetPath);
            var ids = new Dictionary<VFXModel, string>();
            int next = 0;
            foreach (VFXModel model in graph.children)
                ids[model] = $"{model.GetType().Name}#{next++}";
            var text = new StringBuilder();
            foreach (VFXModel model in graph.children)
            {
                text.Append(ids[model]);
                if (model is VFXParameter parameter)
                    text.Append($" '{parameter.exposedName}' exposed={parameter.exposed} type={parameter.type.Name} value={Show(parameter.value)}");
                text.AppendLine();
                if (model is VFXContext context)
                {
                    text.AppendLine($"  label='{context.label}' space={(context.spaceable ? context.space.ToString() : "-")} type={context.contextType}");
                    if (context.GetData() is VFXDataParticle data)
                        text.AppendLine($"  capacity={data.GetSettingValue("capacity")} stripCapacity={data.GetSettingValue("stripCapacity")} perStrip={data.GetSettingValue("particlePerStripCount")}");
                    for (int i = 0; i < context.inputFlowSlot.Length; i++)
                        foreach (VFXContextLink link in context.inputFlowSlot[i].link)
                            text.AppendLine($"  flow[{i}] <- {Name(ids, link.context)}[{link.slotIndex}]");
                }
                Body(text, ids, model, "  ");
                if (model is VFXContext parent)
                    for (int i = 0; i < parent.GetNbChildren(); i++)
                    {
                        VFXBlock block = parent[i];
                        text.AppendLine($"  [{i}] {block.GetType().Name} '{block.name}' enabled={block.enabled}{Condition(ids, block)}");
                        Body(text, ids, block, "      ");
                    }
            }
            return text.ToString();
        }

        private static string Condition(Dictionary<VFXModel, string> ids, VFXBlock block) =>
            block.activationSlot != null && block.activationSlot.HasLink()
                ? " while " + string.Join(", ", block.activationSlot.LinkedSlots.Select(s => $"{Name(ids, s.owner as VFXModel)}.{s.path}")) : "";

        private static void Body(StringBuilder text, Dictionary<VFXModel, string> ids, VFXModel model, string indent)
        {
            string settings = string.Join(", ", model.GetSettings(false).Select(s => $"{s.name}={Show(s.value)}"));
            if (settings.Length > 0) text.AppendLine($"{indent}settings: {settings}");
            if (model is not IVFXSlotContainer container) return;
            foreach (VFXSlot slot in container.inputSlots)
                Slot(text, ids, slot, indent, slot.name);
        }

        private static void Slot(StringBuilder text, Dictionary<VFXModel, string> ids, VFXSlot slot, string indent, string path)
        {
            string links = string.Join(", ", slot.LinkedSlots.Select(s => $"{Name(ids, s.owner as VFXModel)}.{s.path}"));
            if (slot.IsMasterSlot() || links.Length > 0)
                text.AppendLine($"{indent}{path}{(slot.IsMasterSlot() ? " = " + Show(slot.value) : "")}{(links.Length > 0 ? " <- " + links : "")}");
            foreach (VFXSlot child in slot.children)
                Slot(text, ids, child, indent, path + "." + child.name);
        }

        private static string Name(Dictionary<VFXModel, string> ids, VFXModel model)
        {
            if (model == null) return "?";
            if (ids.TryGetValue(model, out string id)) return model is VFXParameter p ? $"{id}'{p.exposedName}'" : id;
            return model.GetParent() != null ? $"{Name(ids, model.GetParent())}/{model.GetType().Name}" : model.GetType().Name;
        }

        private static string Show(object value)
        {
            switch (value)
            {
                case null: return "null";
                case float f: return f.ToString("R");
                case Vector3 v: return v.ToString("G9");
                case Vector2 v: return v.ToString("G9");
                case Color c: return c.ToString();
                case AnimationCurve curve: return "curve[" + string.Join(" ", curve.keys.Select(k => $"{k.time:0.###}:{k.value:0.###}")) + "]";
                case Gradient gradient: return "gradient[" + string.Join(" ", gradient.colorKeys.Select(k => $"{k.time:0.##}:{k.color}")) + "]";
                case string s: return "\"" + s.Replace("\n", "\\n") + "\"";
                case UnityEngine.Object o: return o != null ? $"<{o.name}>" : "null";
            }
            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum) return value.ToString();
            if (value is System.Collections.IEnumerable) return type.Name;
            return "{" + string.Join(", ", type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Select(f => $"{f.Name}={Show(f.GetValue(value))}")) + "}";
        }
    }
}
