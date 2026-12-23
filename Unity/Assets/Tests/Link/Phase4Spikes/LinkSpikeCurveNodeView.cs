using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.Phase4.Spikes
{
    /// <summary>
    /// S3 (b), (c): a node interface of its own for <see cref="LinkSpikeCurveNode"/>, through the
    /// public <see cref="NodeView{T}"/> of Graph Toolkit 6000.7. It adds the Editor's curve field,
    /// which writes the node's keys option (as text) inside an undo record, and a label that polls
    /// <see cref="LinkSpikeLiveValues"/> on the view's scheduler, as a live value would be shown.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class LinkSpikeCurveNodeView : NodeView<LinkSpikeCurveNode>
    {
        public const string CurveFieldName = "link-spike-curve";
        public const string LiveLabelName = "link-spike-live";

        /// <summary>Views built and not yet detached, so a spike can find them.</summary>
        public static readonly List<LinkSpikeCurveNodeView> Built = new();

        public static int BuiltCalls, AttachedCalls, DetachedCalls, LiveRefreshes;

        public CurveField CurveField { get; private set; }
        public Label LiveLabel { get; private set; }

        public override void OnViewBuilt()
        {
            BuiltCalls++;
            Built.Add(this);
            CurveField = new CurveField("Shape") { name = CurveFieldName };
            CurveField.value = LinkSpikeKeys.Read(Node.Keys);
            CurveField.RegisterValueChangedCallback(evt => WriteKeys(evt.newValue));
            CurveField.style.minWidth = 160;
            CurveField.style.height = 40;
            LiveLabel = new Label("live: -") { name = LiveLabelName };
            View.Root.Add(CurveField);
            View.Root.Add(LiveLabel);
            // A value that changes outside the graph (Play Mode), read from a static registry.
            LiveLabel.schedule.Execute(Refresh).Every(30);
        }

        public override void OnViewAttached()
        {
            AttachedCalls++;
            // An undo changes the option under the field: the field reads it again.
            UnityEditor.Undo.undoRedoPerformed -= Reload;
            UnityEditor.Undo.undoRedoPerformed += Reload;
        }

        public override void OnViewDetached()
        {
            DetachedCalls++;
            UnityEditor.Undo.undoRedoPerformed -= Reload;
            Built.Remove(this);
        }

        private void Reload() => CurveField?.SetValueWithoutNotify(LinkSpikeKeys.Read(Node.Keys));

        private void Refresh()
        {
            if (LinkSpikeLiveValues.TryGet(Node.ID, out float value))
            {
                LiveLabel.text = $"live: {value:0.000}";
                LiveRefreshes++;
            }
        }

        /// <summary>The edit the field makes: the keys as text, in one undo record of the graph.</summary>
        public void WriteKeys(AnimationCurve curve)
        {
            Graph graph = Node.Graph;
            graph.UndoBeginRecordGraph("Edit Spike Curve", new Node[] { Node });
            Node.GetNodeOptionByName(LinkSpikeCurveNode.KeysOption).TrySetValue(LinkSpikeKeys.Write(curve));
            graph.UndoEndRecordGraph();
        }
    }

    /// <summary>Values a scene would publish for the graph's nodes, by node id.</summary>
    [NoAutoStaticsCleanup]
    public static class LinkSpikeLiveValues
    {
        private static readonly Dictionary<Hash128, float> s_values = new();

        public static void Set(Hash128 node, float value) => s_values[node] = value;
        public static bool TryGet(Hash128 node, out float value) => s_values.TryGetValue(node, out value);
        public static void Clear() => s_values.Clear();
    }
}
