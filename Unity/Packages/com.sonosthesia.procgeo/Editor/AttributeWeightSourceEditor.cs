using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>
    /// Default fields, then what the weight resolves to on its host (the range it maps to
    /// 0 to 1, or why it is zero everywhere), and the control slots it exposes.
    /// </summary>
    [CustomEditor(typeof(AttributeWeightSource))]
    public sealed class AttributeWeightSourceEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);
            root.Add(GeometryParameterFoldout.Create(
                (AttributeWeightSource)target,
                "A value set from outside overrides the field above while this component is enabled. " +
                "Every deformer and channel effect that refers to this source follows it."));

            root.schedule.Execute(UpdateStatus).Every(500);
            UpdateStatus();
            return root;

            void UpdateStatus()
            {
                if (target == null) return;
                AttributeWeightSource source = (AttributeWeightSource)target;
                if (source.Target is not ProceduralMeshRenderer host || !host.IsGenerated)
                {
                    Show("No generated host found: the weight is resolved when its host has geometry.",
                        HelpBoxMessageType.Info);
                    return;
                }
                AttributeWeight weight = new();
                source.Configure(weight, 0f);
                string problem = weight.Problem(host.Resource, AttributeDomain.Vertex);
                if (problem != null)
                {
                    Show(problem, HelpBoxMessageType.Warning);
                    return;
                }
                if (weight.Shape == AttributeWeightShape.Uniform)
                {
                    Show("Uniform: the same weight on every vertex.", HelpBoxMessageType.Info);
                    return;
                }
                weight.TryResolve(host.Resource, AttributeDomain.Vertex, out AttributeSet.Entry entry);
                weight.ResolvedRange(entry, out float minimum, out float maximum);
                Show($"{weight.Shape} over {weight.Attribute.Value}, {minimum:0.###} to {maximum:0.###} mapped to 0 to 1.",
                    HelpBoxMessageType.Info);
            }

            void Show(string text, HelpBoxMessageType type)
            {
                status.text = text;
                status.messageType = type;
            }
        }
    }
}
