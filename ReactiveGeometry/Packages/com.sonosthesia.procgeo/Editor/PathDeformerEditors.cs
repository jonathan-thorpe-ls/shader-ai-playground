using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    [CustomEditor(typeof(PathOffsetDeformer))]
    public sealed class PathOffsetDeformerEditor : PathDeformerEditorBase
    {
        protected override string[] Properties =>
            new[] { "deformationEnabled", "offset" };
    }

    [CustomEditor(typeof(PathBendDeformer))]
    public sealed class PathBendDeformerEditor : PathDeformerEditorBase
    {
        protected override string[] Properties =>
            new[]
            {
                "deformationEnabled", "target", "pivot", "localPivot",
                "localAxis", "angle", "falloffStart", "falloffEnd"
            };
    }

    [CustomEditor(typeof(PathWaveDeformer))]
    public sealed class PathWaveDeformerEditor : PathDeformerEditorBase
    {
        protected override string[] Properties =>
            new[]
            {
                "deformationEnabled", "amplitude", "localDirection",
                "spatialFrequency", "speed", "phase"
            };
    }

    [CustomEditor(typeof(PathTwistDeformer))]
    public sealed class PathTwistDeformerEditor : PathDeformerEditorBase
    {
        protected override string[] Properties =>
            new[]
            {
                "deformationEnabled", "angle", "falloffStart", "falloffEnd"
            };
    }

    [CustomEditor(typeof(DynamicPathWaveDeformer))]
    public sealed class DynamicPathWaveDeformerEditor : PathDeformerEditorBase
    {
        protected override string[] Properties =>
            new[]
            {
                "deformationEnabled", "forceAmplitude", "localDirection",
                "spatialFrequency", "speed", "phase"
            };
    }

    [CustomEditor(typeof(PathNoiseDeformer))]
    public sealed class PathNoiseDeformerEditor : PathDeformerEditorBase
    {
        protected override string[] Properties =>
            new[]
            {
                "deformationEnabled", "amplitude",
                "spatialFrequency", "temporalSpeed", "phase", "seed",
                "octaves", "lacunarity", "gain", "localBasis"
            };
    }

    [CustomEditor(typeof(PathTurbulenceDeformer))]
    public sealed class PathTurbulenceDeformerEditor : PathDeformerEditorBase
    {
        protected override string[] Properties =>
            new[]
            {
                "deformationEnabled", "amplitude", "localWindDirection",
                "spatialFrequency", "temporalSpeed", "phase", "seed",
                "octaves", "lacunarity", "gain"
            };
    }

    [CustomEditor(typeof(PathAttractorDeformer))]
    public sealed class PathAttractorDeformerEditor : PathDeformerEditorBase
    {
        protected override string[] Properties =>
            new[]
            {
                "deformationEnabled", "attractor", "localTarget", "strength", "power"
            };
    }

    [CustomEditor(typeof(VertexNormalOffsetDeformer))]
    public sealed class VertexNormalOffsetDeformerEditor : PathDeformerEditorBase
    {
        protected override bool IsPathDeformer => false;
        protected override string[] Properties =>
            new[]
            {
                "deformationEnabled", "amplitude", "spatialFrequency",
                "speed", "phase"
            };
    }

    public abstract class PathDeformerEditorBase : UnityEditor.Editor
    {
        protected virtual bool IsPathDeformer => true;
        protected abstract string[] Properties { get; }

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            root.Add(new HelpBox(
                IsPathDeformer
                    ? "Path deformer: adds to every path of the host (tube, cable or branch graph) before " +
                      "attachment and skinning. Per-sample response scales it on branches."
                    : "Vertex deformer: runs after path skinning and uses the committed live normal basis.",
                HelpBoxMessageType.Info));
            AddField("target");
            foreach (string propertyName in Properties)
            {
                if (propertyName != "target")
                    AddField(propertyName);
            }
            Foldout spatial = new() { text = "Spatial Falloff" };
            SerializedProperty source =
                serializedObject.FindProperty("spatialSource");
            spatial.Add(new PropertyField(source));
            root.Add(spatial);
            AddField("drawFalloff");

            Foldout slots = new() { text = "Control Slots", value = false };
            foreach (Sonosthesia.Signals.ControlSlotDefinition slot in
                     ((SpatialDeformerComponent)target).ControlSlotDefinitions)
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

            Button refresh = new(() =>
                ((SpatialDeformerComponent)target).Target?.RefreshDeformers())
            {
                text = "Refresh Deformer Registration"
            };
            root.Add(refresh);
            Button reset = new(() =>
            {
                IPathDeformerHost host = ((SpatialDeformerComponent)target).Target;
                if (host is ProceduralMeshRenderer mesh && mesh.PathDeformation == null)
                    return;
                host?.ResetPathDeformation();
            })
            {
                text = "Reset Path Base Pose"
            };
            root.Add(reset);
            root.Bind(serializedObject);
            return root;

            void AddField(string propertyName)
            {
                SerializedProperty property =
                    serializedObject.FindProperty(propertyName);
                if (property != null)
                    root.Add(new PropertyField(property));
            }
        }
    }
}
