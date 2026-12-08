using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>
    /// Default fields, then whether the host has regions to move (or why not), and the
    /// control slots.
    /// </summary>
    [CustomEditor(typeof(RegionMotionDeformer))]
    [CanEditMultipleObjects]
    public sealed class RegionMotionDeformerEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);

            Foldout slots = new() { text = "Control Slots", value = false };
            foreach (Sonosthesia.Signals.ControlSlotDefinition slot in
                     ((RegionMotionDeformer)target).ControlSlotDefinitions)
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
                RegionMotionDeformer deformer = (RegionMotionDeformer)target;
                string problem = deformer.Problem();
                if (problem != null)
                {
                    status.text = problem;
                    status.messageType = HelpBoxMessageType.Warning;
                    return;
                }
                status.messageType = HelpBoxMessageType.Info;
                status.text = deformer.Target is ProceduralMeshRenderer host && host.IsGenerated
                    ? $"Moves the {host.RegionCount} regions of '{host.name}'."
                    : "The host has not generated its geometry.";
            }
        }
    }
}
