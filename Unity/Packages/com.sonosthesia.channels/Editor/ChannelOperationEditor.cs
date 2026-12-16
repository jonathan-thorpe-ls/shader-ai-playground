using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Channels.Editor
{
    /// <summary>
    /// The Inspector of every operation (Design §15): its settings, then its problems, the hub
    /// that runs it and its place in that hub's step, and how many streams it follows. It follows
    /// the operation while playing. Element names are public so that a test can build it from
    /// code and read it.
    /// </summary>
    [CustomEditor(typeof(ChannelOperation), true)]
    public sealed class ChannelOperationEditor : UnityEditor.Editor
    {
        public const string ProblemsName = "operation-problems";
        public const string StatusName = "operation-status";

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
            ChannelOperation operation = target as ChannelOperation;
            if (operation == null || _problems == null) return;
            _problems.Clear();
            foreach (string problem in operation.Problems)
                _problems.Add(new HelpBox(problem, HelpBoxMessageType.Warning));
            _status.text = Status(operation);
        }

        /// <summary>"Runs on 'Hub' (step: pad, Map 'm', keys). Follows 3 streams; 0 not followed."</summary>
        public static string Status(ChannelOperation operation)
        {
            if (!operation.isActiveAndEnabled) return "Disabled.";
            if (operation.Hub == null) return "Not running: its channels do not resolve to one hub.";
            StringBuilder builder = new();
            builder.Append(operation.Runs ? "Runs on '" : "Does not run on '").Append(operation.Hub.name)
                .Append("' (step: ").Append(operation.Hub.DescribeOrder()).Append(").");
            if (operation is FollowOperation follow)
                builder.Append(" Follows ").Append(follow.FollowedCount).Append(" streams; ")
                    .Append(follow.NotFollowed).Append(" not followed.");
            return builder.ToString();
        }
    }
}
