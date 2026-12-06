using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace Sonosthesia.Signals.Timeline.Editor
{
    /// <summary>
    /// Channels across all clips of a Control Curve track: which clips have
    /// each channel, type conflicts, graph matches, and track-wide add, rename
    /// and remove. Channels match by name across clips, so a rename here keeps
    /// the clips sharing one signal.
    /// </summary>
    [CustomEditor(typeof(ControlCurveTrack))]
    public sealed class ControlCurveTrackInspector : UnityEditor.Editor
    {
        private VisualElement _root;
        private VisualElement _list;
        private string _signature;

        private ControlCurveTrack Track => (ControlCurveTrack)target;

        public override VisualElement CreateInspectorGUI()
        {
            _root = new VisualElement();
            _root.Add(new Label("Channels across clips") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 2 } });
            _list = new VisualElement();
            _root.Add(_list);

            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 4 } };
            buttons.Add(new Button(AddToAll) { text = "Add Channel To All Clips" });
            buttons.Add(new Button(ShowGraphMenu) { text = "Add From Graph ▾", tooltip = "Add a bound graph input to every clip that lacks it." });
            _root.Add(buttons);

            Rebuild();
            _root.RegisterCallback<AttachToPanelEvent>(_ => Undo.undoRedoPerformed += Rebuild);
            _root.RegisterCallback<DetachFromPanelEvent>(_ => Undo.undoRedoPerformed -= Rebuild);
            _root.schedule.Execute(() =>
            {
                if (target != null && Signature() != _signature)
                    Rebuild();
            }).Every(500);
            return _root;
        }

        private string Signature()
        {
            var text = new StringBuilder();
            foreach (TimelineClip clip in ControlCurveClipUtility.CurveClips(Track))
            {
                text.Append(clip.displayName).Append(':');
                foreach (ControlCurveChannel channel in ((ControlCurveClip)clip.asset).Channels)
                    text.Append(channel.Name).Append('/').Append(channel.Type).Append(',');
                text.Append(';');
            }
            return text.ToString();
        }

        private void Rebuild()
        {
            if (_root == null || target == null)
                return;
            _signature = Signature();
            _list.Clear();
            List<ControlCurveClipUtility.TrackChannel> channels = ControlCurveClipUtility.CollectTrackChannels(Track);
            var graph = ControlCurveClipUtility.BoundGraphInputs(Track)
                .ToDictionary(input => input.Name, input => input.ValueType, StringComparer.Ordinal);
            int clipCount = ControlCurveClipUtility.CurveClips(Track).Count();

            if (channels.Count == 0)
                _list.Add(new Label(clipCount == 0 ? "No clips." : "No channels yet."));

            foreach (ControlCurveClipUtility.TrackChannel channel in channels)
            {
                var row = new VisualElement
                {
                    style =
                    {
                        flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 2,
                        backgroundColor = new Color(0f, 0f, 0f, 0.08f), paddingLeft = 4
                    }
                };
                string channelName = channel.Name;
                var name = new TextField { value = channelName, isDelayed = true, style = { flexGrow = 1, minWidth = 80 } };
                name.tooltip = "Renames the channel in every clip.";
                name.RegisterValueChangedCallback(change =>
                {
                    string newName = change.newValue?.Trim();
                    if (string.IsNullOrEmpty(newName) || newName == channelName)
                    {
                        name.SetValueWithoutNotify(channelName);
                        return;
                    }
                    Run(() => ControlCurveClipUtility.RenameChannelEverywhere(Track, channelName, newName));
                });
                row.Add(name);
                row.Add(new Label(channel.TypeConflict ? $"⚠ mixed types" : channel.Type.ToString()) { style = { width = 90 } });
                row.Add(new Label($"{channel.Clips.Count}/{clipCount} clips")
                {
                    tooltip = string.Join("\n", channel.Clips.Select(clip => clip.displayName)),
                    style = { width = 70 }
                });
                string graphStatus = graph.Count == 0 ? string.Empty
                    : !graph.TryGetValue(channelName, out int graphType) ? "not in graph"
                    : graphType != (int)channel.Type ? $"graph: {ControlValueTypes.NameOf(graphType)}"
                    : "✓ graph";
                row.Add(new Label(graphStatus) { style = { width = 80 } });
                var addAll = new Button(() => Run(() =>
                    ControlCurveClipUtility.AddChannelToAllClips(Track, channelName, channel.Type))) { text = "Add To All" };
                addAll.SetEnabled(channel.Clips.Count < clipCount && !channel.TypeConflict);
                row.Add(addAll);
                row.Add(new Button(() =>
                {
                    if (EditorUtility.DisplayDialog("Remove channel", $"Remove '{channelName}' and its curves from every clip?", "Remove", "Cancel"))
                        Run(() => ControlCurveClipUtility.RemoveChannelEverywhere(Track, channelName));
                }) { text = "Remove" });
                _list.Add(row);
            }

            List<string> problems = new();
            Track.CollectChannels(new List<ControlInputDescriptor>(), problems);
            if (problems.Count > 0)
                _list.Add(new HelpBox(string.Join("\n", problems), HelpBoxMessageType.Warning));
        }

        private void AddToAll()
        {
            List<ControlCurveClipUtility.TrackChannel> channels = ControlCurveClipUtility.CollectTrackChannels(Track);
            string name = ControlCurveClipUtility.DefaultChannelName;
            for (int suffix = 1; channels.Any(channel => channel.Name == name); suffix++)
                name = $"{ControlCurveClipUtility.DefaultChannelName} {suffix}";
            string chosen = name;
            Run(() => ControlCurveClipUtility.AddChannelToAllClips(Track, chosen, ControlValueTypeOption.Float));
        }

        private void ShowGraphMenu()
        {
            var menu = new GenericMenu();
            List<ControlGraphInput> inputs = ControlCurveClipUtility.BoundGraphInputs(Track);
            if (inputs.Count == 0)
                menu.AddDisabledItem(new GUIContent("No bound target graph (open the Timeline from its director)"));
            foreach (ControlGraphInput input in inputs)
            {
                ControlGraphInput captured = input;
                menu.AddItem(new GUIContent($"{input.Name} ({ControlValueTypes.NameOf(input.ValueType)})"), false,
                    () => Run(() => ControlCurveClipUtility.AddChannelToAllClips(
                        Track, captured.Name, (ControlValueTypeOption)captured.ValueType)));
            }
            menu.ShowAsContext();
        }

        private void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                EditorUtility.DisplayDialog("Control Curve Track", exception.Message, "OK");
            }
            Rebuild();
        }
    }
}
