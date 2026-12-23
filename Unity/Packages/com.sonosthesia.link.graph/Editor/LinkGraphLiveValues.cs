using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Unity.GraphToolkit.Editor;
using GtGraph = Unity.GraphToolkit.Editor.Graph;
using Unity.GraphToolkit.Editor.GraphVisualization;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Link.Graph.Editor
{
    /// <summary>
    /// Live values (plan §5.10): in Play Mode, beside each output port of an open mapping graph,
    /// the value it has for the newest stream of the <see cref="LinkGraphMap"/> that runs that
    /// graph (the one selected, else the first found), through the port previews of Graph
    /// Toolkit (spike S3). Polled ten times a second; cleared when Play Mode ends.
    /// </summary>
    [InitializeOnLoad]
    [NoAutoStaticsCleanup]
    public static class LinkGraphLiveValues
    {
        private const double Interval = 0.1;
        private static double s_next;
        private static readonly Dictionary<Hash128, Context> s_created = new();
        private static readonly HashSet<Hash128> s_shown = new();

        static LinkGraphLiveValues()
        {
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingPlayMode) ClearAll();
            };
        }

        private static void Update()
        {
            if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < s_next) return;
            s_next = EditorApplication.timeSinceStartup + Interval;
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (window is not IGraphWindow { Graph: LinkMappingGraph graph }) continue;
                LinkGraphMap map = MapOf(graph);
                if (map != null) Apply(graph, map);
            }
        }

        /// <summary>The map that runs the graph: the one selected when it does, else the first found.</summary>
        public static LinkGraphMap MapOf(GtGraph graph)
        {
            string path = GraphDatabase.GetGraphAssetPath(graph);
            if (string.IsNullOrEmpty(path)) return null;
            if (Selection.activeGameObject != null)
                foreach (LinkGraphMap m in Selection.activeGameObject.GetComponents<LinkGraphMap>())
                    if (Runs(m, path)) return m;
            foreach (LinkGraphMap m in UnityEngine.Object.FindObjectsByType<LinkGraphMap>(FindObjectsInactive.Exclude))
                if (Runs(m, path)) return m;
            return null;
        }

        private static bool Runs(LinkGraphMap m, string path) =>
            m != null && m.isActiveAndEnabled && m.GraphAsset != null && AssetDatabase.GetAssetPath(m.GraphAsset) == path;

        /// <summary>Shows the map's values at the graph's output ports; the number of ports given a value.</summary>
        public static int Apply(GtGraph graph, LinkGraphMap map)
        {
            Context context = ContextOf(graph);
            if (context == null) return 0;
            context.PortPreviewEnabled = true;
            s_shown.Add(graph.ID);
            int shown = 0;
            foreach (KeyValuePair<INode, string> kv in LinkGraphConvert.Ids(graph))
                foreach (IPort port in kv.Key.GetOutputPorts())
                {
                    PortReference reference = context.GetPortReference(port.ID);
                    if (map != null && map.TryGetPort($"{kv.Value}.{port.Name}", out ReadOnlySpan<float> value))
                    {
                        reference.SetPreview(Format(value));
                        shown++;
                    }
                    else reference.ClearPreview();
                }
            return shown;
        }

        /// <summary>The preview shown at a port, or null; for tests.</summary>
        public static string PreviewOf(GtGraph graph, IPort port)
        {
            Context context = Registry.GetActiveContext(graph.ID);
            if ((context == null || !context.IsValid) && s_created.TryGetValue(graph.ID, out Context made)) context = made;
            return context != null && context.IsValid && context.GetPortReference(port.ID).TryGetPreview(out string p) ? p : null;
        }

        public static void Clear(GtGraph graph)
        {
            Context context = Registry.GetActiveContext(graph.ID);
            if (context != null && context.IsValid)
                foreach (INode n in graph.GetNodes())
                    foreach (IPort port in n.GetOutputPorts())
                        context.GetPortReference(port.ID).ClearPreview();
            if (s_created.Remove(graph.ID, out Context made)) made.Dispose();
            s_shown.Remove(graph.ID);
        }

        private static void ClearAll()
        {
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (window is IGraphWindow { Graph: LinkMappingGraph graph }) Clear(graph);
            foreach (Context c in s_created.Values) c.Dispose();
            s_created.Clear();
            s_shown.Clear();
        }

        private static Context ContextOf(GtGraph graph)
        {
            Context context = Registry.GetActiveContext(graph.ID);
            if (context != null && context.IsValid) return context;
            if (s_created.TryGetValue(graph.ID, out context) && context.IsValid) return context;
            context = Registry.CreateVisualizationContext(graph.ID);
            if (context != null) s_created[graph.ID] = context;
            return context;
        }

        public static string Format(ReadOnlySpan<float> value)
        {
            if (value.Length == 1) return value[0].ToString("0.000", CultureInfo.InvariantCulture);
            StringBuilder s = new("(");
            for (int i = 0; i < value.Length; i++)
            {
                if (i > 0) s.Append(", ");
                s.Append(value[i].ToString("0.00", CultureInfo.InvariantCulture));
            }
            return s.Append(')').ToString();
        }
    }
}
