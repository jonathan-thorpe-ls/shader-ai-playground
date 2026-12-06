using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace Sonosthesia.Signals.Timeline.Editor
{
    /// <summary>
    /// Channel list for a Control Curve clip: add, duplicate, rename, retype,
    /// reorder, enable and remove channels, and edit each component's curve by
    /// name. Slots are allocated automatically and shown read-only, because
    /// Timeline's Curves view labels curves by slot.
    /// </summary>
    [CustomEditor(typeof(ControlCurveClip))]
    public sealed class ControlCurveClipInspector : UnityEditor.Editor
    {
        private VisualElement _root;
        private VisualElement _list;
        private Label _footer;
        private HelpBox _problems;
        private string _signature;

        private ControlCurveClip Asset => (ControlCurveClip)target;

        public override VisualElement CreateInspectorGUI()
        {
            _root = new VisualElement();
            _list = new VisualElement();
            _root.Add(_list);

            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 4 } };
            buttons.Add(new Button(Add) { text = "Add Channel", tooltip = "Add a Float channel with a unique name." });
            buttons.Add(new Button(ShowGraphMenu)
            {
                text = "Add From Graph ▾",
                tooltip = "Add channels for the continuous inputs of the graph on the bound Control Signal Target."
            });
            _root.Add(buttons);

            _footer = new Label { style = { marginTop = 4, unityFontStyleAndWeight = FontStyle.Italic } };
            _root.Add(_footer);
            _problems = new HelpBox(string.Empty, HelpBoxMessageType.Warning);
            _root.Add(_problems);

            Rebuild();
            _root.RegisterCallback<AttachToPanelEvent>(_ => Undo.undoRedoPerformed += Rebuild);
            _root.RegisterCallback<DetachFromPanelEvent>(_ => Undo.undoRedoPerformed -= Rebuild);
            // Channels can change from the track Inspector, scripts or undo: rebuild when they do.
            _root.schedule.Execute(() =>
            {
                if (target != null && Signature() != _signature)
                    Rebuild();
            }).Every(300);
            return _root;
        }

        private TimelineClip Clip => ControlCurveClipUtility.FindTimelineClip(Asset);

        private string Signature()
        {
            var text = new StringBuilder();
            TimelineClip clip = Clip;
            foreach (ControlCurveChannel channel in Asset.Channels)
            {
                text.Append(channel.Name).Append('|').Append(channel.Type).Append('|').Append(channel.Slot).Append('|')
                    .Append(channel.Enabled).Append('|').Append(clip != null && ControlCurveClipUtility.HasCurves(clip, channel)).Append(';');
            }
            return text.ToString();
        }

        private void Rebuild()
        {
            if (_root == null || target == null)
                return;
            _signature = Signature();
            _list.Clear();
            TimelineClip clip = Clip;
            if (clip == null)
            {
                _list.Add(new HelpBox("Open this clip's Timeline to edit its channels.", HelpBoxMessageType.Info));
                _footer.text = string.Empty;
                _problems.style.display = DisplayStyle.None;
                return;
            }

            var graphInputs = ControlCurveClipUtility.BoundGraphInputs(clip.GetParentTrack())
                .ToDictionary(input => input.Name, input => input.ValueType, StringComparer.Ordinal);
            var problems = new List<string>();
            string invalid = Asset.Validate();
            if (invalid != null)
                problems.Add(invalid);

            IReadOnlyList<ControlCurveChannel> channels = Asset.Channels;
            for (int index = 0; index < channels.Count; index++)
                _list.Add(Row(clip, channels[index], index, channels.Count, graphInputs, problems));
            if (channels.Count == 0)
                _list.Add(new Label("No channels. Add one, or add the bound graph's inputs."));

            _footer.text = $"{Asset.FreeSlotCount} of {ControlCurveBehaviour.SlotCount} slots free. " +
                           "Timeline's Curves view lists curves by slot; see each channel's slot label.";
            _problems.text = string.Join("\n", problems);
            _problems.style.display = problems.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private VisualElement Row(
            TimelineClip clip, ControlCurveChannel channel, int index, int count,
            Dictionary<string, int> graphInputs, List<string> problems)
        {
            string channelName = channel.Name;
            var box = new VisualElement
            {
                style =
                {
                    marginBottom = 4, paddingLeft = 4, paddingRight = 4, paddingTop = 2, paddingBottom = 2,
                    borderLeftWidth = 2, borderLeftColor = new Color(0.82f, 0.54f, 0.22f),
                    backgroundColor = new Color(0f, 0f, 0f, 0.08f)
                }
            };

            var header = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            var enabled = new Toggle { value = channel.Enabled, tooltip = "Enabled" };
            enabled.RegisterValueChangedCallback(change => Run(() => ControlCurveClipUtility.SetEnabled(clip, channelName, change.newValue)));
            header.Add(enabled);

            var name = new TextField { value = channelName, isDelayed = true, style = { flexGrow = 1, minWidth = 80 } };
            name.RegisterValueChangedCallback(change =>
            {
                string newName = change.newValue?.Trim();
                if (string.IsNullOrEmpty(newName) || newName == channelName)
                {
                    name.SetValueWithoutNotify(channelName);
                    return;
                }
                Run(() => ControlCurveClipUtility.RenameChannel(clip, channelName, newName));
            });
            header.Add(name);
            header.Add(new Button(() => ShowNameMenu(clip, channel)) { text = "▾", tooltip = "Pick a name from the bound graph or the track" });

            var type = new EnumField(channel.Type) { style = { width = 90 } };
            type.RegisterValueChangedCallback(change =>
            {
                var newType = (ControlValueTypeOption)change.newValue;
                if (ControlCurveClipUtility.HasCurves(clip, channel)
                    && !EditorUtility.DisplayDialog("Change channel type",
                        $"Changing '{channelName}' to {newType} replaces its curves with flat curves.", "Change", "Cancel"))
                {
                    type.SetValueWithoutNotify(change.previousValue);
                    return;
                }
                Run(() => ControlCurveClipUtility.ChangeChannelType(clip, channelName, newType));
            });
            header.Add(type);
            header.Add(new Label(ControlCurveClipUtility.SlotRangeLabel(channel))
            {
                tooltip = "Where this channel's curves appear in Timeline's Curves view.",
                style = { width = 80, unityTextAlign = TextAnchor.MiddleRight, opacity = 0.7f }
            });
            box.Add(header);

            // Status: graph match, track conflicts, curves.
            var status = new List<string>();
            if (graphInputs.Count > 0)
            {
                if (!graphInputs.TryGetValue(channelName, out int graphType))
                    status.Add("no graph input with this name");
                else if (graphType != (int)channel.Type)
                {
                    string mismatch = $"'{channelName}' is {channel.Type} but the graph input is {ControlValueTypes.NameOf(graphType)}.";
                    status.Add("type differs from the graph input");
                    problems.Add(mismatch);
                }
            }
            string conflict = ControlCurveClipUtility.TrackConflict(clip, channel);
            if (conflict != null)
            {
                status.Add("type conflict on the track");
                problems.Add(conflict);
            }
            if (!ControlCurveClipUtility.HasCurves(clip, channel))
                status.Add("no curve: plays its rest value");
            if (status.Count > 0)
                box.Add(new Label("⚠ " + string.Join("; ", status)) { style = { fontSize = 10, opacity = 0.8f } });

            // Components: a named curve, or the rest value when there is no curve.
            for (int component = 0; component < channel.Width; component++)
                box.Add(ComponentField(clip, channel, component));

            var actions = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.FlexEnd } };
            actions.Add(new Button(() => Run(() => ControlCurveClipUtility.MoveChannel(clip, index, index - 1))) { text = "↑", tooltip = "Move up" });
            actions[actions.childCount - 1].SetEnabled(index > 0);
            actions.Add(new Button(() => Run(() => ControlCurveClipUtility.MoveChannel(clip, index, index + 1))) { text = "↓", tooltip = "Move down" });
            actions[actions.childCount - 1].SetEnabled(index < count - 1);
            actions.Add(new Button(() => Run(() => ControlCurveClipUtility.DuplicateChannel(clip, channelName))) { text = "Duplicate" });
            actions.Add(new Button(() => Run(() => ControlCurveClipUtility.RemoveChannel(clip, channelName))) { text = "Remove" });
            box.Add(actions);
            return box;
        }

        private VisualElement ComponentField(TimelineClip clip, ControlCurveChannel channel, int component)
        {
            string channelName = channel.Name;
            string label = $"{ControlCurveClipUtility.ComponentLabel(channel.Type, component)}  ({ControlCurveClipUtility.SlotLabel(channel.Slot + component)})";
            AnimationCurve curve = ControlCurveClipUtility.GetCurve(clip, channelName, component);
            if (curve != null)
            {
                var field = new CurveField(label) { value = curve, tooltip = "Edit here or in Timeline's Curves view." };
                field.RegisterValueChangedCallback(change =>
                    Run(() => ControlCurveClipUtility.SetCurveWithUndo(clip, channelName, component, change.newValue), rebuild: false));
                return field;
            }
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            var rest = new FloatField(label) { value = Asset.GetRestValue(channel, component), style = { flexGrow = 1 } };
            rest.tooltip = "Rest value: played while this component has no curve.";
            rest.RegisterValueChangedCallback(change =>
                Run(() => ControlCurveClipUtility.SetRestValue(clip, channelName, component, change.newValue), rebuild: false));
            row.Add(rest);
            row.Add(new Button(() => Run(() =>
                ControlCurveClipUtility.SetCurveWithUndo(clip, channelName, component,
                    new AnimationCurve(new Keyframe(0f, Asset.GetRestValue(channel, component))))))
            {
                text = "Add Curve"
            });
            return row;
        }

        private void Add()
        {
            TimelineClip clip = Clip;
            if (clip != null)
                Run(() => ControlCurveClipUtility.AddDefaultChannel(clip));
        }

        private void ShowGraphMenu()
        {
            TimelineClip clip = Clip;
            if (clip == null)
                return;
            List<ControlGraphInput> inputs = ControlCurveClipUtility.BoundGraphInputs(clip.GetParentTrack());
            var menu = new GenericMenu();
            if (inputs.Count == 0)
                menu.AddDisabledItem(new GUIContent("No bound target graph (open the Timeline from its director)"));
            List<ControlGraphInput> missing = inputs.Where(input => Asset.FindChannel(input.Name) == null).ToList();
            if (missing.Count > 1)
            {
                menu.AddItem(new GUIContent($"All missing inputs ({missing.Count})"), false,
                    () => Run(() => ControlCurveClipUtility.AddChannelsFromInputs(clip, missing)));
                menu.AddSeparator(string.Empty);
            }
            foreach (ControlGraphInput input in inputs)
            {
                var content = new GUIContent($"{input.Name} ({ControlValueTypes.NameOf(input.ValueType)})");
                if (Asset.FindChannel(input.Name) != null)
                    menu.AddDisabledItem(content, true);
                else
                {
                    ControlGraphInput captured = input;
                    menu.AddItem(content, false, () => Run(() => ControlCurveClipUtility.AddChannelsFromInputs(clip, new[] { captured })));
                }
            }
            menu.ShowAsContext();
        }

        private void ShowNameMenu(TimelineClip clip, ControlCurveChannel channel)
        {
            string channelName = channel.Name;
            var menu = new GenericMenu();
            var names = new SortedSet<string>(StringComparer.Ordinal);
            foreach (ControlGraphInput input in ControlCurveClipUtility.BoundGraphInputs(clip.GetParentTrack()))
            {
                if (input.ValueType == (int)channel.Type)
                    names.Add(input.Name);
            }
            foreach (ControlCurveClipUtility.TrackChannel trackChannel in ControlCurveClipUtility.CollectTrackChannels(clip.GetParentTrack()))
            {
                if (trackChannel.Type == channel.Type)
                    names.Add(trackChannel.Name);
            }
            if (names.Count == 0)
                menu.AddDisabledItem(new GUIContent($"No {channel.Type} names in the graph or track"));
            foreach (string name in names)
            {
                bool used = name != channelName && Asset.FindChannel(name) != null;
                if (used)
                    menu.AddDisabledItem(new GUIContent(name));
                else
                    menu.AddItem(new GUIContent(name), name == channelName,
                        () => Run(() => ControlCurveClipUtility.RenameChannel(clip, channelName, name)));
            }
            menu.ShowAsContext();
        }

        private void Run(Action action, bool rebuild = true)
        {
            try
            {
                action();
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                EditorUtility.DisplayDialog("Control Curve Clip", exception.Message, "OK");
            }
            if (rebuild)
                Rebuild();
            else
                _signature = Signature();
        }
    }
}
