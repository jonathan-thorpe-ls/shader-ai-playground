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

            root.Add(GeometryParameterFoldout.Create(
                (RegionMotionDeformer)target,
                "A value set from outside overrides " +
                "the field above while this component is enabled; the serialized value is unchanged."));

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
