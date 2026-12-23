using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using Unity.GraphToolkit.Editor.GraphVisualization;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Link.Phase4.Spikes
{
    /// <summary>
    /// Link Phase 4, spike S3 (plan §5.13): (a) does an <see cref="AnimationCurve"/> option persist
    /// through a save and a reload in 6000.7 (it did not in 6000.6.9 for Control Signals, P5 S3d), and
    /// a <see cref="Gradient"/> option; (b) can a node have an interface of its own
    /// (<see cref="NodeView{T}"/>) that shows a curve which edits the node, kept through a save and
    /// an undo; (c) can such a view show a value that changes outside the graph?
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class S3NodeInterfaceSpike
    {
        private static readonly AnimationCurve Bump = new(new Keyframe(0, 0, 0, 0), new Keyframe(0.2f, 1, 0, 0), new Keyframe(1, 0, 0, 0));

        [SetUp]
        public void SetUp()
        {
            LinkSpikeAssets.MakeFolder();
            LinkSpikeLiveValues.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            CloseGraphWindows();
            LinkSpikeLiveValues.Clear();
            LinkSpikeAssets.DeleteFolder();
        }

        private static void CloseGraphWindows()
        {
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (window is IGraphWindow graphWindow && (graphWindow.Graph == null || graphWindow.Graph is LinkSpikeGraph))
                    window.Close();
        }

        private static (LinkSpikeGraph graph, LinkSpikeCurveNode node) Make(string name)
        {
            LinkSpikeGraph graph = GraphDatabase.CreateGraph<LinkSpikeGraph>(LinkSpikeAssets.PathOf(name));
            LinkSpikeCurveNode node = new();
            graph.AddNode(node);
            node.Position = new Vector2(40, 40);
            return (graph, node);
        }

        [Test]
        public void S3a_CurveGradientAndKeysOptionsThroughSaveAndReload()
        {
            var (graph, node) = Make("options");
            bool curveSet = node.GetNodeOptionByName(LinkSpikeCurveNode.CurveOption).TrySetValue(Bump);
            Gradient gradient = new();
            gradient.SetKeys(new[] { new GradientColorKey(Color.red, 0), new GradientColorKey(Color.blue, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0.5f, 1) });
            bool gradientSet = node.GetNodeOptionByName(LinkSpikeCurveNode.GradientOption).TrySetValue(gradient);
            bool keysSet = node.GetNodeOptionByName(LinkSpikeCurveNode.KeysOption).TrySetValue(LinkSpikeKeys.Write(Bump));

            // In memory, before any save.
            node.GetNodeOptionByName(LinkSpikeCurveNode.CurveOption).TryGetValue(out AnimationCurve inMemory);
            Debug.Log($"[S3a] set: curve {curveSet}, gradient {gradientSet}, keys {keysSet}; " +
                      $"curve in memory: {inMemory?.length ?? -1} keys, value(0.2) {inMemory?.Evaluate(0.2f) ?? float.NaN}; " +
                      $"option types: {node.GetNodeOptionByName(LinkSpikeCurveNode.CurveOption).DataType}, " +
                      $"{node.GetNodeOptionByName(LinkSpikeCurveNode.GradientOption).DataType}");

            LinkSpikeGraph reloaded = LinkSpikeAssets.SaveAndReopenCopy(graph, "options-copy");
            LinkSpikeCurveNode back = LinkSpikeAssets.Only<LinkSpikeCurveNode>(reloaded);
            back.GetNodeOptionByName(LinkSpikeCurveNode.CurveOption).TryGetValue(out AnimationCurve curve);
            back.GetNodeOptionByName(LinkSpikeCurveNode.GradientOption).TryGetValue(out Gradient gradientBack);
            string keys = back.Keys;
            Debug.Log($"[S3a] reloaded: curve {curve?.length ?? -1} keys, value(0.2) {curve?.Evaluate(0.2f) ?? float.NaN}; " +
                      $"gradient {gradientBack?.colorKeys.Length ?? -1} colour keys, colour(0) {gradientBack?.Evaluate(0)}, " +
                      $"alpha(1) {gradientBack?.Evaluate(1).a}; keys text '{keys}'");

            // What 6000.7 does is the finding; these assertions record it. As in 6000.6.9 (Control
            // Signals P5 S3d), TrySetValue of an AnimationCurve or a Gradient option returns false and
            // the option keeps its default. If this starts failing, those options work: use them.
            Assert.That(keysSet, Is.True, "a text option is always the fallback");
            Assert.That(LinkSpikeKeys.Read(keys).Evaluate(0.2f), Is.EqualTo(1f).Within(1e-6f), "keys as text persist");
            Assert.That(curveSet, Is.False, "6000.7 refuses an AnimationCurve value (known limitation)");
            Assert.That(curve == null || curve.length != 3, Is.True, "the AnimationCurve option kept its default");
            Assert.That(gradientSet, Is.False, "6000.7 refuses a Gradient value (known limitation)");
            Assert.That(gradientBack == null || gradientBack.Evaluate(1).a > 0.99f, Is.True, "the Gradient option kept its default");
        }

        [Test]
        public void S3b_NodeViewOfTIsPublicAndFoundForTheNode()
        {
            Type view = typeof(NodeView<>);
            Assert.That(view.IsPublic, Is.True);
            Assert.That(view.GetGenericArguments()[0].GetGenericParameterConstraints(), Does.Contain(typeof(Node)));
            Assert.That(typeof(LinkSpikeCurveNodeView).GetMethod(nameof(NodeView<LinkSpikeCurveNode>.OnViewBuilt))!.IsVirtual, Is.True);
        }

        /// <summary>
        /// Opens the graph in the Graph Toolkit window and waits for the view to be built. Ignored
        /// when the window does not build views within the wait (a batch Editor draws no window).
        /// </summary>
        private static IEnumerator OpenAndWaitForView(string path, Action<LinkSpikeCurveNodeView> found)
        {
            LinkSpikeCurveNodeView.Built.Clear();
            UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
            Assert.That(asset, Is.Not.Null, path);
            bool opened = AssetDatabase.OpenAsset(asset);
            Debug.Log($"[S3] OpenAsset({path}) = {opened}, main asset type {asset.GetType().Name}");
            double until = EditorApplication.timeSinceStartup + 20;
            while (LinkSpikeCurveNodeView.Built.Count == 0 && EditorApplication.timeSinceStartup < until)
            {
                foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                    if (window is IGraphWindow)
                        window.Repaint();
                yield return null;
            }
            if (LinkSpikeCurveNodeView.Built.Count == 0)
                Assert.Ignore("The graph window built no node view within 20 s (no window in a batch Editor?)");
            found(LinkSpikeCurveNodeView.Built[0]);
        }

        [UnityTest]
        public IEnumerator S3c_TheViewsCurveFieldEditsTheNodeAndTheEditSurvivesSaveAndUndo()
        {
            var (graph, _) = Make("view");
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.SaveAssets();
            string path = LinkSpikeAssets.PathOf("view");

            LinkSpikeCurveNodeView view = null;
            yield return OpenAndWaitForView(path, v => view = v);
            Debug.Log($"[S3c] view built: calls built {LinkSpikeCurveNodeView.BuiltCalls}, attached {LinkSpikeCurveNodeView.AttachedCalls}; " +
                      $"root {view.View.Root.GetType().Name} in panel {view.View.Root.panel != null}; " +
                      $"curve field in panel {view.CurveField.panel != null}; window graph is the loaded one: " +
                      $"{ReferenceEquals(view.Node.Graph, GraphDatabase.LoadGraph<LinkSpikeGraph>(path))}");
            Assert.That(view.Node, Is.Not.Null);
            Assert.That(view.CurveField.value.Evaluate(0.5f), Is.EqualTo(0.5f).Within(1e-5f), "the field shows the node's keys");

            string before = view.Node.Keys;
            // The user's edit: the field's value changes and its callback writes the option.
            view.CurveField.value = Bump;
            yield return null;
            string after = view.Node.Keys;
            Debug.Log($"[S3c] keys before '{before}', after the field's edit '{after}'");
            Assert.That(after, Is.EqualTo(LinkSpikeKeys.Write(Bump)), "the field's ChangeEvent wrote the option");

            // Save, and read the file through a copy.
            LinkSpikeGraph saved = LinkSpikeAssets.SaveAndReopenCopy(view.Node.Graph, "view-copy");
            Assert.That(LinkSpikeAssets.Only<LinkSpikeCurveNode>(saved).Keys, Is.EqualTo(after), "the edit is in the saved file");

            // Undo the edit.
            Undo.PerformUndo();
            yield return null;
            LinkSpikeCurveNodeView current = LinkSpikeCurveNodeView.Built.Count > 0 ? LinkSpikeCurveNodeView.Built[^1] : view;
            string undone = current.Node.Keys;
            Debug.Log($"[S3c] after Undo: keys '{undone}' (node object kept: {ReferenceEquals(current.Node, view.Node)}, " +
                      $"views built in all {LinkSpikeCurveNodeView.BuiltCalls}); field shows value(0.2) {current.CurveField.value.Evaluate(0.2f)}");
            Assert.That(undone, Is.EqualTo(before), "Undo puts the keys back");
            Assert.That(current.CurveField.value.Evaluate(0.2f), Is.EqualTo(0.2f).Within(1e-5f),
                "the field read the option again on undoRedoPerformed");
            Undo.PerformRedo();
            yield return null;
            current = LinkSpikeCurveNodeView.Built.Count > 0 ? LinkSpikeCurveNodeView.Built[^1] : view;
            Debug.Log($"[S3c] after Redo: keys '{current.Node.Keys}'");
            Assert.That(current.Node.Keys, Is.EqualTo(after), "Redo brings the edit back");
        }

        [UnityTest]
        public IEnumerator S3d_TheViewShowsAValueThatChangesOutsideTheGraph()
        {
            var (graph, node) = Make("live");
            LinkSpikeRemapNode next = new();
            graph.AddNode(next);
            next.Position = new Vector2(400, 40);
            graph.Connect(node.GetOutputPortByName("value"), next.GetInputPortByName("value")); // a port with a wire, for the preview
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.SaveAssets();
            string path = LinkSpikeAssets.PathOf("live");

            LinkSpikeCurveNodeView view = null;
            yield return OpenAndWaitForView(path, v => view = v);
            Hash128 id = view.Node.ID;

            // (1) A label of the view polls a registry on the view's scheduler.
            foreach (float value in new[] { 0.25f, 0.75f })
            {
                LinkSpikeLiveValues.Set(id, value);
                string expected = $"live: {value:0.000}";
                double until = EditorApplication.timeSinceStartup + 5;
                while (view.LiveLabel.text != expected && EditorApplication.timeSinceStartup < until)
                {
                    view.LiveLabel.MarkDirtyRepaint();
                    yield return null;
                }
                Debug.Log($"[S3d] label '{view.LiveLabel.text}' for {value} (refreshes so far {LinkSpikeCurveNodeView.LiveRefreshes})");
                Assert.That(view.LiveLabel.text, Is.EqualTo(expected), "the scheduled poll showed the new value");
            }

            // (2) The public port preview of GraphVisualization, set from outside the view.
            Graph shown = view.Node.Graph;
            Context context = Registry.GetActiveContext(shown.ID);
            bool created = false;
            if (context == null || !context.IsValid)
            {
                context = Registry.CreateVisualizationContext(shown.ID);
                created = true;
            }
            Assert.That(context, Is.Not.Null);
            context.PortPreviewEnabled = true;
            IPort port = view.Node.GetOutputPortByName("value");
            PortReference reference = context.GetPortReference(port.ID);
            reference.SetPreview("0.420");
            yield return null;
            bool read = reference.TryGetPreview(out string preview);
            Debug.Log($"[S3d] visualization context created {created}, valid {context.IsValid}, graph loaded {context.IsGraphLoaded}; " +
                      $"port preview read back {read} '{preview}'");
            Assert.That(read && preview == "0.420", Is.True, "PortReference.SetPreview / TryGetPreview");
            reference.ClearPreview();
            if (created) context.Dispose();
        }
    }
}
