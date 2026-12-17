using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>
    /// Default fields, then the shapes the host's geometry has (or why this one does not
    /// show), and the control slots.
    /// </summary>
    [CustomEditor(typeof(ShapeKeyDeformer))]
    [CanEditMultipleObjects]
    public sealed class ShapeKeyDeformerEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);

            root.Add(GeometryParameterFoldout.Create(
                (ShapeKeyDeformer)target,
                "A value set for the weight replaces the Weight field, clamped to the Weight Range; position, " +
                "width and speed replace the mask's, until the component is disabled. With a Weight Source the " +
                "source's own slots move the mask."));

            root.schedule.Execute(UpdateStatus).Every(500);
            UpdateStatus();
            return root;

            void UpdateStatus()
            {
                if (target == null) return;
                ShapeKeyDeformer deformer = (ShapeKeyDeformer)target;
                if (deformer.Target is not ProceduralMeshRenderer host)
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
                string problem = deformer.ProblemFor(host, host.Resource);
                if (problem != null)
                {
                    Show(problem, HelpBoxMessageType.Warning);
                    return;
                }
                Show(Describe(host.Shapes.Shapes), HelpBoxMessageType.Info);
            }

            void Show(string text, HelpBoxMessageType type)
            {
                status.text = text;
                status.messageType = type;
            }
        }

        private static string Describe(ShapeSetData shapes)
        {
            StringBuilder text = new("Shapes: ");
            for (int index = 0; index < shapes.Count; index++)
            {
                if (index > 0)
                    text.Append(", ");
                text.Append($"{shapes.Names[index]} (moves {shapes.Moving[index]} points, up to {shapes.Largest[index]:0.###} m)");
            }
            return text.Append('.').ToString();
        }
    }
}
