using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    [CustomEditor(typeof(ProceduralMeshRenderer))]
    public sealed class ProceduralMeshRendererEditor : UnityEditor.Editor
    {
        private static readonly (string Label, Func<GeometryGeneratorSettings> Create)[] Generators =
        {
            ("Icosphere", () => new IcosphereGeneratorSettings()),
            ("Parametric", () => new ParametricGeneratorSettings()),
            ("Branch Tree", () => new BranchTreeGeneratorSettings())
        };

        private static readonly string[] ParametricFieldNames =
        {
            "uSegments", "vSegments", "width", "depth", "height", "radius",
            "tubeRadius", "minorRadius", "frequency", "phase", "twist",
            "knotP", "knotQ", "curveLength", "lissajousFrequency"
        };

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            SerializedProperty generator = serializedObject.FindProperty("generator");

            List<string> labels = Generators.Select(g => g.Label).ToList();
            PopupField<string> generatorType = new("Generator", labels, CurrentGeneratorIndex());
            root.Add(generatorType);

            VisualElement generatorFields = new();
            generatorFields.style.marginLeft = 12;
            root.Add(generatorFields);
            Dictionary<string, PropertyField> parametricFields = new();

            root.Add(new PropertyField(serializedObject.FindProperty("autoGenerate")));
            root.Add(new PropertyField(serializedObject.FindProperty("color")));

            Foldout pathStage = new() { text = "Path Deformation" };
            pathStage.Add(new HelpBox(
                "Tubes and branch trees are path-bound: path deformers on this object, its " +
                "children or targeting it act on every path; thick branches respond less and " +
                "children follow their parent's live frame. Topological changes require " +
                "regeneration.",
                HelpBoxMessageType.Info));
            pathStage.Add(new PropertyField(serializedObject.FindProperty("pathDeformationEnabled")));
            pathStage.Add(new PropertyField(serializedObject.FindProperty("drawRestPaths")));
            root.Add(pathStage);

            Foldout simulationStage = new() { text = "Simulation" };
            simulationStage.Add(new PropertyField(serializedObject.FindProperty("simulationEnabled")));
            simulationStage.Add(new PropertyField(serializedObject.FindProperty("simulationParameters")));
            simulationStage.Add(new PropertyField(serializedObject.FindProperty("fieldSettings")));
            root.Add(simulationStage);

            root.Add(new HelpBox(
                "Parametric settings are bounded at 256 by 128 segments. " +
                "Geometry regeneration allocates and rebuilds GPU topology; " +
                "keep deformation at runtime allocation-free.",
                HelpBoxMessageType.Info));

            HelpBox error = new(string.Empty, HelpBoxMessageType.Error);
            root.Add(error);
            Label counts = new();
            counts.style.marginTop = 4;
            root.Add(counts);

            VisualElement actions = new();
            actions.Add(new Button(() =>
            {
                ProceduralMeshRenderer component = (ProceduralMeshRenderer)target;
                Undo.RecordObject(component, "Regenerate Procedural Geometry");
                try
                {
                    component.Generate();
                }
                catch (GeometryGenerationException)
                {
                    // Shown in the Inspector through GenerationError.
                }
                EditorUtility.SetDirty(component);
                UpdateCounts();
            })
            {
                text = "Regenerate Geometry"
            });
            actions.Add(new Button(() =>
            {
                ProceduralMeshRenderer component = (ProceduralMeshRenderer)target;
                if (component.PathDeformation != null)
                    component.ResetPathDeformation();
            })
            {
                text = "Reset Paths"
            });
            actions.Add(new Button(() => ((ProceduralMeshRenderer)target).RefreshDeformers())
            {
                text = "Refresh Deformers"
            });
            root.Add(actions);

            generatorType.RegisterValueChangedCallback(change =>
            {
                int index = labels.IndexOf(change.newValue);
                if (index < 0 || index == CurrentGeneratorIndex()) return;
                serializedObject.Update();
                generator.managedReferenceValue = Generators[index].Create();
                serializedObject.ApplyModifiedProperties();
                RebuildGenerator();
            });
            RebuildGenerator();
            root.Bind(serializedObject);
            root.TrackSerializedObjectValue(serializedObject, _ => UpdateVisibility());
            UpdateVisibility();
            root.schedule.Execute(UpdateCounts).Every(500);
            return root;

            int CurrentGeneratorIndex()
            {
                GeometryGeneratorSettings current = ((ProceduralMeshRenderer)target).GeneratorSettings;
                return Math.Max(0, Array.FindIndex(
                    Generators, g => g.Create().GetType() == current.GetType()));
            }

            void RebuildGenerator()
            {
                generatorFields.Clear();
                parametricFields.Clear();
                serializedObject.Update();
                SerializedProperty property = serializedObject.FindProperty("generator");
                if (property.managedReferenceValue == null) return;
                SerializedProperty end = property.GetEndProperty();
                SerializedProperty child = property.Copy();
                bool enter = true;
                while (child.NextVisible(enter) && !SerializedProperty.EqualContents(child, end))
                {
                    enter = false;
                    if (child.name == "settings" && property.managedReferenceValue is ParametricGeneratorSettings)
                    {
                        Foldout foldout = new() { text = "Parametric Settings" };
                        foreach (string name in ParametricFieldNames)
                        {
                            PropertyField field = new(child.FindPropertyRelative(name));
                            parametricFields.Add(name, field);
                            foldout.Add(field);
                        }
                        generatorFields.Add(foldout);
                        continue;
                    }
                    generatorFields.Add(new PropertyField(child.Copy()));
                }
                generatorFields.Bind(serializedObject);
                UpdateVisibility();
            }

            void UpdateVisibility()
            {
                if (target == null) return;
                GeometryGeneratorSettings current = ((ProceduralMeshRenderer)target).GeneratorSettings;
                bool pathBound = current.IsPathBound;
                SetVisible(pathStage, pathBound);
                SetVisible(simulationStage, !pathBound);
                if (current is not ParametricGeneratorSettings parametric) return;
                HashSet<string> visible = VisibleParametricSettings(parametric.type);
                foreach (KeyValuePair<string, PropertyField> field in parametricFields)
                    SetVisible(field.Value, visible.Contains(field.Key));
            }

            void UpdateCounts()
            {
                if (target == null) return;
                ProceduralMeshRenderer component = (ProceduralMeshRenderer)target;
                error.text = component.GenerationError ?? string.Empty;
                SetVisible(error, !string.IsNullOrEmpty(component.GenerationError));
                string paths = component.PathSampleCount > 0
                    ? component.BranchCount > 0
                        ? $", {component.BranchCount} branches, {component.PathSampleCount} path samples"
                        : $", {component.PathSampleCount} path samples"
                    : string.Empty;
                counts.text = component.IsGenerated
                    ? $"{component.VertexCount:n0} vertices, " +
                      $"{component.TriangleCount:n0} triangles{paths}"
                    : "Geometry not generated.";
            }
        }

        private static HashSet<string> VisibleParametricSettings(
            ParametricGeometryType type)
        {
            HashSet<string> fields = new()
            {
                "uSegments",
                "vSegments"
            };

            switch (type)
            {
                case ParametricGeometryType.Plane:
                    fields.UnionWith(new[] { "width", "depth" });
                    break;
                case ParametricGeometryType.Sine:
                    fields.UnionWith(new[]
                    {
                        "width",
                        "depth",
                        "height",
                        "frequency",
                        "phase"
                    });
                    break;
                case ParametricGeometryType.Saddle:
                    fields.UnionWith(new[] { "width", "depth", "height" });
                    break;
                case ParametricGeometryType.Twist:
                    fields.UnionWith(new[] { "width", "depth", "twist" });
                    break;
                case ParametricGeometryType.Cylinder:
                    fields.UnionWith(new[] { "radius", "depth" });
                    break;
                case ParametricGeometryType.Torus:
                    fields.UnionWith(new[] { "radius", "minorRadius" });
                    break;
                case ParametricGeometryType.Mobius:
                    fields.UnionWith(new[] { "width", "radius" });
                    break;
                case ParametricGeometryType.LineTube:
                    fields.UnionWith(new[] { "tubeRadius", "curveLength" });
                    break;
                case ParametricGeometryType.CircleTube:
                    fields.UnionWith(new[] { "tubeRadius", "radius" });
                    break;
                case ParametricGeometryType.HelixTube:
                    fields.UnionWith(new[]
                    {
                        "tubeRadius",
                        "radius",
                        "curveLength"
                    });
                    break;
                case ParametricGeometryType.LissajousTube:
                    fields.UnionWith(new[]
                    {
                        "tubeRadius",
                        "radius",
                        "phase",
                        "lissajousFrequency"
                    });
                    break;
                case ParametricGeometryType.TorusKnotTube:
                    fields.UnionWith(new[]
                    {
                        "tubeRadius",
                        "radius",
                        "minorRadius",
                        "knotP",
                        "knotQ"
                    });
                    break;
            }

            return fields;
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            element.style.display = visible
                ? DisplayStyle.Flex
                : DisplayStyle.None;
        }
    }
}
