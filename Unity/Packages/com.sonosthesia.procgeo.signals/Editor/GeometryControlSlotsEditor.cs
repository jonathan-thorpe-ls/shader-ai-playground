using Sonosthesia.Signals;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Signals.Editor
{
    /// <summary>The adapter's target, and the slots it exposes with their kinds, or its problem.</summary>
    [CustomEditor(typeof(GeometryControlSlots))]
    public sealed class GeometryControlSlotsEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            Foldout list = new() { text = "Slots", value = true };
            root.Add(list);
            HelpBox problem = new(string.Empty, HelpBoxMessageType.Warning);
            root.Add(problem);
            root.Add(new HelpBox(
                "Route a control graph output to one of these slots on a Control Signal Target. A routed " +
                "value overrides the component's serialized value until the route stops or this adapter " +
                "is disabled.",
                HelpBoxMessageType.None));

            void Refresh()
            {
                var slots = (GeometryControlSlots)target;
                list.Clear();
                foreach (ControlSlotDefinition slot in slots.Slots)
                {
                    Label label = new($"{slot.Name}  ({slot.Info})");
                    label.selection.isSelectable = true;
                    list.Add(label);
                }
                problem.text = slots.Problem ?? string.Empty;
                problem.style.display = slots.Problem == null ? DisplayStyle.None : DisplayStyle.Flex;
            }

            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            Refresh();
            return root;
        }
    }
}
