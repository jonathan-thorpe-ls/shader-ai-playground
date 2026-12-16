using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    [CustomEditor(typeof(ProceduralMeshParameters))]
    public sealed class ProceduralMeshParametersEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            root.Add(GeometryParameterFoldout.Create(
                (ProceduralMeshParameters)target,
                "Set values go to the host's fields and simulation at run time; an event with a " +
                "positive payload fires one impulse of the impulse source. On disable the host " +
                "gets back the values it had when this component was enabled."));
            root.Add(new Button(() => ((ProceduralMeshParameters)target).ResetToAuthoringValues())
            {
                text = "Restore Authoring Values"
            });
            return root;
        }
    }
}
