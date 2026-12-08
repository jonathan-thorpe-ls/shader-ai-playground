using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    [CustomEditor(typeof(PathDebugOverlay))]
    public sealed class PathDebugOverlayEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            PathDebugOverlay overlay = (PathDebugOverlay)target;
            VisualElement root = new();
            root.Add(new PropertyField(serializedObject.FindProperty("restColor")));
            root.Add(new PropertyField(serializedObject.FindProperty("liveColor")));
            root.Add(new PropertyField(serializedObject.FindProperty("pointSize")));
            root.Add(new PropertyField(serializedObject.FindProperty("liveSnapshotVisible")));
            root.Add(new Button(overlay.Refresh) { text = "Refresh Rest/Live Overlays" });
            root.Add(new Button(overlay.CaptureLiveSnapshot) { text = "Capture Live Snapshot Once" });
            root.Add(new Button(() => overlay.SetRestVisible(!overlay.RestVisible))
            {
                text = "Toggle Rest Paths"
            });
            root.Add(new Button(() => overlay.SetLiveVisible(!overlay.LiveVisible))
            {
                text = "Toggle Live Snapshot"
            });
            root.Bind(serializedObject);
            return root;
        }
    }
}
