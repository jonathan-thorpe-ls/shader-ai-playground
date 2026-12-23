using System.Collections.Generic;
using Sonosthesia.Json;
using Unity.GraphToolkit.Editor;
using GtGraph = Unity.GraphToolkit.Editor.Graph;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.Graph.Editor
{
    /// <summary>
    /// Keys (Graphs.md §8.1) as the Editor's animation curves, and stops as its gradients, for the
    /// views of the nodes that hold them (spike S3: the curve and the gradient do not persist as
    /// options of Graph Toolkit, so the node keeps them as text and its view edits that text).
    /// </summary>
    public static class LinkGraphShapes
    {
        public static AnimationCurve Curve(string keysJson)
        {
            List<Keyframe> keys = new();
            if (JsonText.TryParse(keysJson ?? "", out object v, out _) && v is List<object> list)
                foreach (object k in list)
                    if (k is JsonObject o)
                        keys.Add(new Keyframe(F(o["t"]), F(o["v"]), F(o["in"]), F(o["out"])));
            return new AnimationCurve(keys.ToArray());
        }

        /// <summary>The curve's keys as JSON; each key keeps the join (<c>to</c>) the old keys had at its place.</summary>
        public static string Keys(AnimationCurve curve, string oldJson)
        {
            List<object> old = JsonText.TryParse(oldJson ?? "", out object v, out _) && v is List<object> l ? l : new List<object>();
            List<object> keys = new();
            Keyframe[] frames = curve.keys;
            for (int i = 0; i < frames.Length; i++)
            {
                string to = i < old.Count && old[i] is JsonObject o && o["to"] is string join ? join : "smooth";
                keys.Add(new JsonObject
                {
                    ["t"] = JsonText.Decimal(frames[i].time),
                    ["v"] = JsonText.Decimal(frames[i].value),
                    ["in"] = JsonText.Decimal(Finite(frames[i].inTangent)),
                    ["out"] = JsonText.Decimal(Finite(frames[i].outTangent)),
                    ["to"] = to
                });
            }
            return JsonText.Write(keys);
        }

        public static Gradient Gradient(string stopsJson)
        {
            List<GradientColorKey> colours = new();
            List<GradientAlphaKey> alphas = new();
            if (JsonText.TryParse(stopsJson ?? "", out object v, out _) && v is List<object> list)
                foreach (object s in list)
                    if (s is List<object> { Count: 5 } stop)
                    {
                        colours.Add(new GradientColorKey(new Color(F(stop[1]), F(stop[2]), F(stop[3])), F(stop[0])));
                        alphas.Add(new GradientAlphaKey(F(stop[4]), F(stop[0])));
                    }
            Gradient g = new() { mode = GradientMode.Blend };
            g.SetKeys(colours.ToArray(), alphas.ToArray());
            return g;
        }

        /// <summary>The gradient's stops: one at each time of a colour or an alpha key, as the gradient gives it there.</summary>
        public static string Stops(Gradient gradient)
        {
            SortedSet<float> times = new();
            foreach (GradientColorKey k in gradient.colorKeys) times.Add(k.time);
            foreach (GradientAlphaKey k in gradient.alphaKeys) times.Add(k.time);
            List<object> stops = new();
            foreach (float t in times)
            {
                if (stops.Count == 8) break;
                Color c = gradient.Evaluate(t);
                // A gradient keeps its times in 16 bits (0.5 comes back 0.5000076): four decimals are kept.
                stops.Add(new List<object> { JsonText.Decimal(Mathf.Round(t * 10000f) / 10000f), JsonText.Decimal(c.r), JsonText.Decimal(c.g), JsonText.Decimal(c.b), JsonText.Decimal(c.a) });
            }
            return JsonText.Write(stops);
        }

        private static float F(object v) => v is double d ? (float)d : 0f;
        private static float Finite(float f) => float.IsFinite(f) ? f : 0f;
    }

    /// <summary>A view with a field that edits a text option of its node, inside one undo record of the graph (spike S3).</summary>
    [NoAutoStaticsCleanup]
    public static class LinkGraphNodeViewText
    {
        public static void Write(Node node, string option, string text, string undo)
        {
            GtGraph graph = node.Graph;
            graph.UndoBeginRecordGraph(undo, new[] { node });
            node.GetNodeOptionByName(option).TrySetValue(text);
            graph.UndoEndRecordGraph();
        }

        public static string Read(Node node, string option) =>
            node.GetNodeOptionByName(option) is INodeOption o && o.TryGetValue(out string t) ? t ?? "" : "";
    }

    /// <summary>
    /// The lines under a node whose range is <i>declared</i> (Graphs.md §3.3): what was taken, in
    /// the warning's colour when nothing declares one. Written again whenever its graph is checked.
    /// </summary>
    public sealed class LinkDeclaredRanges : VisualElement
    {
        private static readonly string[] s_options = { "in", "out" };
        private static readonly Color s_warning = new(1f, 0.76f, 0.03f);
        private readonly Node _node;
        private readonly Label[] _lines = new Label[2];

        public LinkDeclaredRanges(Node node)
        {
            _node = node;
            name = "link-graph-declared";
            for (int i = 0; i < 2; i++)
            {
                _lines[i] = new Label { name = "declared-" + s_options[i] };
                _lines[i].style.marginLeft = 6;
                _lines[i].style.marginRight = 6;
                Add(_lines[i]);
            }
        }

        public void Attach()
        {
            LinkMappingGraph.Checked += Show;
            if (_node.Graph is { } graph) Show(graph, LinkGraphCheck.Of(graph));
        }

        public void Detach() => LinkMappingGraph.Checked -= Show;

        private void Show(GtGraph graph, LinkGraphCheck check)
        {
            string id = null;
            foreach (KeyValuePair<string, INode> n in check.Nodes)
                if (ReferenceEquals(n.Value, _node))
                    id = n.Key;
            if (id == null) return;
            for (int i = 0; i < 2; i++)
            {
                bool declared = _node.GetNodeOptionByName(s_options[i] + LinkCatalogueNode.DeclaredSuffix) is INodeOption o && o.TryGetValue(out bool d) && d;
                _lines[i].style.display = declared ? DisplayStyle.Flex : DisplayStyle.None;
                if (!declared) continue;
                _lines[i].text = $"{s_options[i]}: {check.DeclaredText(id, s_options[i], out bool assumed)}";
                _lines[i].style.color = assumed ? new StyleColor(s_warning) : new StyleColor(StyleKeyword.Null);
            }
        }
    }

    /// <summary>A Remap node with what its declared ranges took.</summary>
    public sealed class LinkRemapNodeView : NodeView<LinkRemapNode>
    {
        private LinkDeclaredRanges _ranges;

        public override void OnViewBuilt() => View.Root.Add(_ranges = new LinkDeclaredRanges(Node));
        public override void OnViewAttached() => _ranges?.Attach();
        public override void OnViewDetached() => _ranges?.Detach();
    }

    /// <summary>The curve's keys drawn and edited as an animation curve.</summary>
    public sealed class LinkCurveNodeView : NodeView<LinkCurveNode>
    {
        private CurveField _field;
        private LinkDeclaredRanges _ranges;

        public override void OnViewBuilt()
        {
            _field = new CurveField("keys") { name = "link-graph-keys" };
            _field.style.minWidth = 160;
            _field.style.height = 40;
            _field.SetValueWithoutNotify(LinkGraphShapes.Curve(LinkGraphNodeViewText.Read(Node, "keys")));
            _field.RegisterValueChangedCallback(e => LinkGraphNodeViewText.Write(Node, "keys",
                LinkGraphShapes.Keys(e.newValue, LinkGraphNodeViewText.Read(Node, "keys")), "Edit Curve Keys"));
            View.Root.Add(_field);
            View.Root.Add(_ranges = new LinkDeclaredRanges(Node));
        }

        public override void OnViewAttached()
        {
            Undo.undoRedoPerformed += Reload;
            _ranges?.Attach();
        }

        public override void OnViewDetached()
        {
            Undo.undoRedoPerformed -= Reload;
            _ranges?.Detach();
        }

        private void Reload() => _field?.SetValueWithoutNotify(LinkGraphShapes.Curve(LinkGraphNodeViewText.Read(Node, "keys")));
    }

    /// <summary>The envelope's keys drawn and edited as an animation curve.</summary>
    public sealed class LinkEnvelopeNodeView : NodeView<LinkEnvelopeNode>
    {
        private CurveField _field;

        public override void OnViewBuilt()
        {
            _field = new CurveField("keys") { name = "link-graph-keys" };
            _field.style.minWidth = 160;
            _field.style.height = 40;
            _field.SetValueWithoutNotify(LinkGraphShapes.Curve(LinkGraphNodeViewText.Read(Node, "keys")));
            _field.RegisterValueChangedCallback(e => LinkGraphNodeViewText.Write(Node, "keys",
                LinkGraphShapes.Keys(e.newValue, LinkGraphNodeViewText.Read(Node, "keys")), "Edit Envelope Keys"));
            View.Root.Add(_field);
        }

        public override void OnViewAttached() => Undo.undoRedoPerformed += Reload;
        public override void OnViewDetached() => Undo.undoRedoPerformed -= Reload;
        private void Reload() => _field?.SetValueWithoutNotify(LinkGraphShapes.Curve(LinkGraphNodeViewText.Read(Node, "keys")));
    }

    /// <summary>The gradient's stops drawn and edited as a gradient.</summary>
    public sealed class LinkGradientNodeView : NodeView<LinkGradientNode>
    {
        private GradientField _field;

        public override void OnViewBuilt()
        {
            _field = new GradientField("stops") { name = "link-graph-stops" };
            _field.style.minWidth = 160;
            _field.SetValueWithoutNotify(LinkGraphShapes.Gradient(LinkGraphNodeViewText.Read(Node, "stops")));
            _field.RegisterValueChangedCallback(e => LinkGraphNodeViewText.Write(Node, "stops", LinkGraphShapes.Stops(e.newValue), "Edit Gradient Stops"));
            View.Root.Add(_field);
        }

        public override void OnViewAttached() => Undo.undoRedoPerformed += Reload;
        public override void OnViewDetached() => Undo.undoRedoPerformed -= Reload;
        private void Reload() => _field?.SetValueWithoutNotify(LinkGraphShapes.Gradient(LinkGraphNodeViewText.Read(Node, "stops")));
    }
}
