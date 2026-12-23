using UnityEditor;

namespace Sonosthesia.Link.Graph.Editor
{
    /// <summary>The Inspector of <see cref="LinkFieldRanges"/>: its rows, and what is wrong with them.</summary>
    [CustomEditor(typeof(LinkFieldRanges))]
    public sealed class LinkFieldRangesEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            foreach (string p in ((LinkFieldRanges)target).Problems)
                EditorGUILayout.HelpBox(p, MessageType.Warning);
        }
    }
}
