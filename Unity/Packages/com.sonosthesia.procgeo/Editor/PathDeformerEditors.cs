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

    [CustomEditor(typeof(VertexAttributeOffsetDeformer))]
    public sealed class VertexAttributeOffsetDeformerEditor : AttributeWeightedVertexDeformerEditor
    {
        protected override string[] Properties =>
            new[] { "deformationEnabled", "amount", "direction", "directionAttribute", "axis", "weightSource", "weight" };
    }

    [CustomEditor(typeof(VertexAttributeWaveDeformer))]
    public sealed class VertexAttributeWaveDeformerEditor : AttributeWeightedVertexDeformerEditor
    {
        protected override string[] Properties =>
            new[]
            {
                "deformationEnabled", "phaseAttribute", "phaseRange", "amplitude", "cycles", "speed",
                "weightSource", "weight"
            };
    }

    [CustomEditor(typeof(VertexAttributeNoiseDeformer))]
    public sealed class VertexAttributeNoiseDeformerEditor : AttributeWeightedVertexDeformerEditor
    {
        protected override string[] Properties =>
            new[] { "deformationEnabled", "amplitude", "frequency", "speed", "seed", "weightSource", "weight" };
    }

    /// <summary>The attribute-weighted vertex deformers: what stops one acting, or that it acts.</summary>
    public abstract class AttributeWeightedVertexDeformerEditor : PathDeformerEditorBase
    {
        protected override bool IsPathDeformer => false;

        protected override string Status(out bool warning)
        {
            warning = false;
            AttributeWeightedVertexDeformer deformer = (AttributeWeightedVertexDeformer)target;
            if (deformer.Target is not ProceduralMeshRenderer host)
            {
                warning = true;
                return "No host found. Put this component on a Procedural Mesh Renderer or one of its children.";
            }
            if (!host.IsGenerated)
                return "The host has not generated its geometry.";
            if (host.PathDeformation == null && host.SurfaceDeformation == null)
            {
                warning = true;
                return "The host runs neither paths nor the surface stage, so vertex deformers do not run. " +
                       "Turn on Use Surface (or paths) in the generator settings.";
            }
            string problem = deformer.Problem(host.Resource);
            if (problem != null)
            {
                warning = true;
                return problem;
            }
            return "Acts on this host. Offsets are clamped to the stage's maximum displacement " +
                   "(generator settings), which also pads the bounds; normals are recomputed only in " +
                   "the Recomputed normal mode.";
        }
    }

    public abstract class PathDeformerEditorBase : UnityEditor.Editor
    {
        protected virtual bool IsPathDeformer => true;
        protected abstract string[] Properties { get; }

        /// <summary>A line shown under the help box and refreshed twice a second, or null for none.</summary>
        protected virtual string Status(out bool warning)
        {
            warning = false;
            return null;
        }

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            root.Add(new HelpBox(
                IsPathDeformer
                    ? "Path deformer: adds to every path of the host (tube, cable or branch graph) before " +
                      "attachment and skinning. Per-sample response scales it on branches."
                    : "Vertex deformer: runs after path skinning and uses the committed live normal basis.",
                HelpBoxMessageType.Info));
            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            if (Status(out _) != null)
            {
                root.Add(status);
                root.schedule.Execute(UpdateStatus).Every(500);
                UpdateStatus();
            }
            if (serializedObject.FindProperty("target") != null)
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

            root.Add(GeometryParameterFoldout.Create(
                (SpatialDeformerComponent)target,
                "A value set from outside overrides " +
                "the field above while this component is enabled; the serialized value is unchanged."));

            Button refresh = new(() =>
            {
                if (((SpatialDeformerComponent)target).Target is ProceduralMeshRenderer mesh)
                    mesh.RefreshDeformers();
            })
            {
                text = "Refresh Deformer Registration"
            };
            root.Add(refresh);
            Button reset = new(() =>
            {
                if (((SpatialDeformerComponent)target).Target is ProceduralMeshRenderer mesh && mesh.PathDeformation != null)
                    mesh.ResetPathDeformation();
            })
            {
                text = "Reset Path Base Pose"
            };
            root.Add(reset);
            root.Bind(serializedObject);
            return root;

            void UpdateStatus()
            {
                if (target == null) return;
                status.text = Status(out bool warning) ?? string.Empty;
                status.messageType = warning ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info;
            }

            void AddField(string propertyName)
            {
                SerializedProperty property =
                    serializedObject.FindProperty(propertyName);
                if (property != null)
                {
                    root.Add(new PropertyField(property));
                    return;
                }
                // A renamed field would otherwise leave the Inspector without a word.
                string missing = $"{target.GetType().Name} has no serialized field \"{propertyName}\", which {GetType().Name} shows.";
                Debug.LogError(missing, target);
                root.Add(new HelpBox(missing, HelpBoxMessageType.Error));
            }
        }
    }
}
