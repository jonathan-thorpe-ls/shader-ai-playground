using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>
    /// Default fields, then the channel the effect resolves to on its host (or why it
    /// does not), and the control slots it exposes.
    /// </summary>
    [CustomEditor(typeof(ChannelEffectComponent), true)]
    [CanEditMultipleObjects]
    public sealed class ChannelEffectEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);

            Foldout slots = new() { text = "Control Slots", value = false };
            foreach (Sonosthesia.Signals.ControlSlotDefinition slot in
                     ((ChannelEffectComponent)target).ControlSlotDefinitions)
            {
                Label label = new($"{slot.Name}  ({slot.Info})");
                label.selection.isSelectable = true;
                slots.Add(label);
            }
            slots.Add(new HelpBox(
                "Route a control graph output to one of these slots. A routed value overrides " +
                "the field above while this component is enabled; the serialized value is unchanged.",
                HelpBoxMessageType.None));
            root.Add(slots);

            root.schedule.Execute(UpdateStatus).Every(500);
            UpdateStatus();
            return root;

            void UpdateStatus()
            {
                if (target == null) return;
                ChannelEffectComponent effect = (ChannelEffectComponent)target;
                if (effect.Target is not ProceduralMeshRenderer host)
                {
                    Show("No host found. Put this component on a Procedural Mesh Renderer or one of its children.",
                        HelpBoxMessageType.Warning);
                    return;
                }
                if (!host.IsGenerated)
                {
                    Show("The host has not generated its geometry.", HelpBoxMessageType.Info);
                    return;
                }
                string problem = ChannelPipeline.Problem(
                    host.ChannelLayout, effect, host.PathDeformation != null, host.RegionDeformation != null);
                if (problem != null)
                {
                    Show(problem + " Declare dynamic channels under Channels on the host.",
                        HelpBoxMessageType.Warning);
                    return;
                }
                host.ChannelLayout.TryFind(effect.Channel, out ChannelDescriptor channel);
                Show($"Writes {channel}.", HelpBoxMessageType.Info);
            }

            void Show(string text, HelpBoxMessageType type)
            {
                status.text = text;
                status.messageType = type;
            }
        }
    }
}
