using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Channels.Editor
{
    /// <summary>
    /// The Inspector of every source without one of its own (Design §15): its settings, what keeps
    /// it from writing, and its counters. Problems of the scene around it (no provider, no volume)
    /// are found when it first writes, so in Play Mode. Element names are public so that a test
    /// can build it from code and read it.
    /// </summary>
    [CustomEditor(typeof(ChannelSource), true, isFallback = true)]
    public sealed class ChannelSourceEditor : UnityEditor.Editor
    {
        public const string ProblemsName = "source-problems";
        public const string StatusName = "source-status";

        private VisualElement _problems;
        private Label _status;

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            _problems = new VisualElement { name = ProblemsName };
            _problems.style.marginTop = 6;
            root.Add(_problems);
            _status = new Label { name = StatusName };
            _status.style.marginTop = 4;
            _status.style.whiteSpace = WhiteSpace.Normal;
            root.Add(_status);
            RefreshNow();
            root.schedule.Execute(() =>
            {
                if (Application.isPlaying) RefreshNow();
            }).Every(200);
            root.TrackSerializedObjectValue(serializedObject, _ => RefreshNow());
            return root;
        }

        public void RefreshNow()
        {
            ChannelSource source = target as ChannelSource;
            if (source == null || _problems == null) return;
            _problems.Clear();
            foreach (string problem in source.Problems)
                _problems.Add(new HelpBox(problem, HelpBoxMessageType.Warning));
            _status.text = source.isActiveAndEnabled ? source.Status ?? string.Empty : "Disabled.";
        }
    }
}
