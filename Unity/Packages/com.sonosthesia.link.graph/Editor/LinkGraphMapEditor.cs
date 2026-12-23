using System.IO;
using Sonosthesia.Channels;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Link.Graph.Editor
{
    /// <summary>
    /// The Inspector of <see cref="LinkGraphMap"/> (plan §5.10): its graph's errors against the two
    /// channels, what it counted, the newest stream while it plays, and a new graph made for its
    /// two channels.
    /// </summary>
    [CustomEditor(typeof(LinkGraphMap))]
    public sealed class LinkGraphMapEditor : UnityEditor.Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            LinkGraphMap map = (LinkGraphMap)target;

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(map.GraphAsset == null))
                    if (GUILayout.Button(new GUIContent("Open Graph", "Open the graph asset in its editor.")))
                        AssetDatabase.OpenAsset(map.GraphAsset);
                using (new EditorGUI.DisabledScope(!map.IsBound))
                    if (GUILayout.Button(new GUIContent("New Graph For These Channels", map.IsBound
                            ? "Make a mapping graph for the schemas of the input and the output, and use it."
                            : "The map must be bound to its hub's two channels: enable it under a Control Channel Hub that declares them.")))
                        NewGraph(map);
            }

            if (map.GraphErrors.Count > 0)
            {
                EditorGUILayout.LabelField("The graph's errors and warnings", EditorStyles.boldLabel);
                foreach (LinkGraphError e in map.GraphErrors)
                    EditorGUILayout.HelpBox($"{e.Code}: {e.Line}", e.IsWarning ? MessageType.Warning : MessageType.Error);
            }
            foreach (string p in map.Problems)
                if (!p.StartsWith("The graph has", System.StringComparison.Ordinal))
                    EditorGUILayout.HelpBox(p, MessageType.Error);

            EditorGUILayout.LabelField("Counted", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Begun {map.Begun}, ended {map.Ended}, let go {map.LetGo}, tails cut {map.TailCut}, holding {map.Holding}");
            if (Application.isPlaying && map.TryGetNewest(out double age, out bool ended))
            {
                EditorGUILayout.LabelField("Newest stream", $"age {age:0.000} s{(ended ? ", ended" : "")}");
                if (map.Compiled != null)
                    foreach (LinkGraphPortSlot port in map.Compiled.Ports)
                        if (port.Name.StartsWith("destination.", System.StringComparison.Ordinal) || port.Name.StartsWith("source.", System.StringComparison.Ordinal))
                            continue;
                        else if (map.TryGetPort(port.Name, out System.ReadOnlySpan<float> value))
                            EditorGUILayout.LabelField(port.Name, LinkGraphLiveValues.Format(value));
            }
        }

        private void NewGraph(LinkGraphMap map)
        {
            ChannelSchema from = map.GetInput(0).Schema, to = map.GetOutput(0).Schema;
            string folder = LinkMappingGraphs.SelectedFolder();
            string path = EditorUtility.SaveFilePanelInProject("New Mapping Graph", $"{map.Input} to {map.Output}", LinkMappingGraph.Extension,
                $"A mapping graph from {from.Name} to {to.Name}.", folder);
            if (string.IsNullOrEmpty(path)) return;
            LinkMappingGraphs.Create(path, from, to);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(path);
            serializedObject.Update();
            serializedObject.FindProperty("graph").objectReferenceValue = asset;
            serializedObject.ApplyModifiedProperties();
            Debug.Log($"Made {path} for {Path.GetFileName(path)}: {from.Name} to {to.Name}");
        }
    }
}
