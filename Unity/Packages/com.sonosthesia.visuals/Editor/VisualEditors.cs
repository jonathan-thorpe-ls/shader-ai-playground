using System;
using System.Collections.Generic;
using Sonosthesia.Signals;
using Sonosthesia.Visuals.Channels;
using Sonosthesia.Visuals.Signals;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Visuals.Editor
{
    /// <summary>The component's fields, then what is wrong, then what it is doing, renewed a few times a second.</summary>
    public abstract class VisualEditor : UnityEditor.Editor
    {
        protected abstract IReadOnlyList<string> Problems { get; }
        /// <summary>A line or several on the state, or null.</summary>
        protected abstract string State { get; }

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            HelpBox problems = new(string.Empty, HelpBoxMessageType.Warning) { name = "problems" };
            Label state = new() { name = "state" };
            state.selection.isSelectable = true;
            state.style.whiteSpace = WhiteSpace.Normal;
            state.style.marginTop = 4;
            root.Add(problems);
            root.Add(state);

            void Refresh()
            {
                if (target == null) return;
                string text = string.Join("\n", Problems);
                problems.text = text;
                problems.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                state.text = State ?? string.Empty;
            }

            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            root.schedule.Execute(Refresh).Every(250);
            Refresh();
            return root;
        }
    }

    [CustomEditor(typeof(VisualControls))]
    public sealed class VisualControlsEditor : VisualEditor
    {
        private VisualControls Controls => (VisualControls)target;
        protected override IReadOnlyList<string> Problems => Controls.Problems;

        protected override string State
        {
            get
            {
                if (!Application.isPlaying) return null;
                var lines = new List<string>();
                for (int i = 0; i < Controls.Controls.Count; i++)
                {
                    Vector4 value = Controls.ValueOf(i);
                    lines.Add(Controls.Controls[i].type == VisualControlType.Float
                        ? $"{Controls.Controls[i].name}  {value.x:0.###}"
                        : $"{Controls.Controls[i].name}  {value.x:0.##}, {value.y:0.##}, {value.z:0.##}");
                }
                return string.Join("\n", lines);
            }
        }
    }

    [CustomEditor(typeof(VisualEvents))]
    public sealed class VisualEventsEditor : VisualEditor
    {
        protected override IReadOnlyList<string> Problems => ((VisualEvents)target).Problems;
        protected override string State => Application.isPlaying ? $"Sent: {((VisualEvents)target).Sent}" : null;
    }

    [CustomEditor(typeof(VisualPoints))]
    public sealed class VisualPointsEditor : VisualEditor
    {
        private VisualPoints Points => (VisualPoints)target;
        protected override IReadOnlyList<string> Problems => Points.Problems;
        protected override string State => Application.isPlaying
            ? $"Points: {Points.LiveCount} live, {Points.Count - Points.LiveCount} fading, of {Points.Capacity}. Replaced: {Points.Replaced}"
            : null;
    }

    [CustomEditor(typeof(VisualControlSlots))]
    public sealed class VisualControlSlotsEditor : VisualEditor
    {
        protected override IReadOnlyList<string> Problems => ((VisualControlSlots)target).Problems;

        protected override string State
        {
            get
            {
                var lines = new List<string> { "Slots, for the routes of a Control Signal Target:" };
                foreach (ControlSlotDefinition slot in ((VisualControlSlots)target).Slots) lines.Add($"{slot.Name}  ({slot.Info})");
                return string.Join("\n", lines);
            }
        }
    }

    [CustomEditor(typeof(ChannelVisualTarget), true)]
    public sealed class ChannelVisualTargetEditor : VisualEditor
    {
        private ChannelVisualTarget Target => (ChannelVisualTarget)target;
        // A channel is resolved when the scene plays; before, there is no schema to check a field against.
        protected override IReadOnlyList<string> Problems => Application.isPlaying ? Target.Problems : Array.Empty<string>();

        protected override string State => Target.Channel == null
            ? null
            : $"{Target.Channel.Name} ({Target.Channel.Schema.Name}): {Target.Channel.InUse} streams of {Target.Channel.Capacity}";
    }
}
