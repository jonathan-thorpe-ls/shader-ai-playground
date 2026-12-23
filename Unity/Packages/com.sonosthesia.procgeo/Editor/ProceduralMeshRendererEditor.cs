using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo.Editor
{
    [CustomEditor(typeof(ProceduralMeshRenderer))]
    [NoAutoStaticsCleanup]
    public sealed class ProceduralMeshRendererEditor : UnityEditor.Editor
    {
        private const string NoGeneratorLabel = "None";

        // Every concrete settings type with a default constructor, from any assembly.
        private static readonly (string Label, Type Type)[] Generators =
            TypeCache.GetTypesDerivedFrom<GeometryGeneratorSettings>()
                .Where(type => !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null)
                .Select(type => (((GeometryGeneratorSettings)Activator.CreateInstance(type)).DisplayName, type))
                .OrderBy(entry => entry.Item1, StringComparer.Ordinal)
                .ToArray();

        private static readonly Dictionary<Type, Type> SectionTypes =
            TypeCache.GetTypesDerivedFrom<GeneratorSettingsSection>()
                .Where(type => !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null)
                .ToDictionary(
                    type => ((GeneratorSettingsSection)Activator.CreateInstance(type)).SettingsType,
                    type => type);

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            SerializedProperty generator = serializedObject.FindProperty("generator");

            List<string> labels = new() { NoGeneratorLabel };
            labels.AddRange(Generators.Select(g => g.Label));
            PopupField<string> generatorType = new("Generator", labels, CurrentGeneratorIndex());
            root.Add(generatorType);

            VisualElement generatorFields = new();
            generatorFields.style.marginLeft = 12;
            root.Add(generatorFields);
            GeneratorSettingsSection section = null;

            root.Add(new PropertyField(serializedObject.FindProperty("autoGenerate")));
            root.Add(new PropertyField(serializedObject.FindProperty("color")));
            root.Add(new PropertyField(serializedObject.FindProperty("material")));
            root.Add(new PropertyField(serializedObject.FindProperty("updateWhenOffscreen")));

            Foldout channelStage = new() { text = "Channels", value = false };
            channelStage.Add(new HelpBox(
                "A channel is a per-vertex value the material reads from a vertex attribute: " +
                "Vertex Color, or UV1 to UV3, in Shader Graph. Dynamic channels are declared here " +
                "and written every frame by channel effect components. Static channels come from " +
                "the generator. Changing the declarations regenerates the mesh.",
                HelpBoxMessageType.Info));
            channelStage.Add(new PropertyField(serializedObject.FindProperty("dynamicChannels")));
            Label channelSummary = new();
            channelSummary.style.whiteSpace = WhiteSpace.Normal;
            channelStage.Add(channelSummary);
            HelpBox channelProblems = new(string.Empty, HelpBoxMessageType.Warning);
            channelStage.Add(channelProblems);
            root.Add(channelStage);

            Foldout pathStage = new() { text = "Path Deformation" };
            pathStage.Add(new HelpBox(
                "This geometry is path-bound: path deformers on this object, its children " +
                "or targeting it act on every path; samples with a low response move less " +
                "and child paths follow their parent's live frame. Topological changes " +
                "require regeneration.",
                HelpBoxMessageType.Info));
            pathStage.Add(new PropertyField(serializedObject.FindProperty("pathDeformationEnabled")));
            pathStage.Add(new PropertyField(serializedObject.FindProperty("drawRestPaths")));
            root.Add(pathStage);

            Foldout regionStage = new() { text = "Region Deformation" };
            regionStage.Add(new HelpBox(
                "This geometry is region-bound: region deformers on this object, its children " +
                "or targeting it move each region as a rigid piece about its own centre. " +
                "Every frame is built from rest, so nothing accumulates.",
                HelpBoxMessageType.Info));
            root.Add(regionStage);

            Foldout surfaceStage = new() { text = "Surface Deformation" };
            surfaceStage.Add(new HelpBox(
                "This geometry runs the surface stage: vertex deformers on this object, its children " +
                "or targeting it move the rest surface. Every frame is built from rest, so nothing " +
                "accumulates. Its limits and normals are in the generator settings.",
                HelpBoxMessageType.Info));
            root.Add(surfaceStage);

            Foldout simulationStage = new() { text = "Simulation" };
            simulationStage.Add(new PropertyField(serializedObject.FindProperty("simulationEnabled")));
            simulationStage.Add(new PropertyField(serializedObject.FindProperty("simulationParameters")));
            simulationStage.Add(new PropertyField(serializedObject.FindProperty("fieldSettings")));
            root.Add(simulationStage);

            root.Add(new HelpBox(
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
                if (component.RegionDeformation != null)
                    component.ResetRegionDeformation();
                if (component.SurfaceDeformation != null)
                    component.ResetSurfaceDeformation();
            })
            {
                text = "Reset Deformation"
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
                generator.managedReferenceValue = index == 0
                    ? null
                    : Activator.CreateInstance(Generators[index - 1].Type);
                serializedObject.ApplyModifiedProperties();
                RebuildGenerator();
            });
            RebuildGenerator();
            root.Bind(serializedObject);
            root.TrackSerializedObjectValue(serializedObject, _ => UpdateVisibility());
            UpdateVisibility();
            root.schedule.Execute(UpdateCounts).Every(500);
            return root;

            // Index into labels: 0 is "None", generators follow.
            int CurrentGeneratorIndex()
            {
                GeometryGeneratorSettings current = ((ProceduralMeshRenderer)target).GeneratorSettings;
                if (current == null) return 0;
                return Array.FindIndex(Generators, g => g.Type == current.GetType()) + 1;
            }

            void RebuildGenerator()
            {
                generatorFields.Clear();
                section = null;
                serializedObject.Update();
                SerializedProperty property = serializedObject.FindProperty("generator");
                object value = property.managedReferenceValue;
                if (value == null)
                {
                    UpdateVisibility();
                    return;
                }
                if (SectionTypes.TryGetValue(value.GetType(), out Type sectionType))
                {
                    section = (GeneratorSettingsSection)Activator.CreateInstance(sectionType);
                    section.Build(generatorFields, property);
                }
                else
                {
                    GeneratorSettingsSection.AddDefaultFields(generatorFields, property);
                }
                generatorFields.Bind(serializedObject);
                UpdateVisibility();
            }

            void UpdateVisibility()
            {
                if (target == null) return;
                GeometryGeneratorSettings current = ((ProceduralMeshRenderer)target).GeneratorSettings;
                bool pathBound = current != null && current.IsPathBound;
                bool regionBound = current != null && !pathBound && current.IsRegionBound;
                bool surface = current != null && !pathBound && !regionBound && current.UsesSurfaceStage;
                SetVisible(pathStage, pathBound);
                SetVisible(regionStage, regionBound);
                SetVisible(surfaceStage, surface);
                SetVisible(simulationStage, current != null && !pathBound && !regionBound && !surface);
                if (current != null)
                    section?.Refresh(current);
            }

            void UpdateCounts()
            {
                if (target == null) return;
                ProceduralMeshRenderer component = (ProceduralMeshRenderer)target;
                error.text = component.GenerationError ?? string.Empty;
                SetVisible(error, !string.IsNullOrEmpty(component.GenerationError));
                string paths = component.PathSampleCount > 0
                    ? component.PathCount > 1
                        ? $", {component.PathCount} paths, {component.PathSampleCount} path samples"
                        : $", {component.PathSampleCount} path samples"
                    : string.Empty;
                if (component.RegionCount > 0)
                    paths = $", {component.RegionCount} regions";
                counts.text = component.IsGenerated
                    ? $"{component.VertexCount:n0} vertices, " +
                      $"{component.TriangleCount:n0} triangles{paths}"
                    : component.GeneratorSettings == null
                        ? "No generator selected."
                        : "Geometry not generated.";
                ChannelLayout channels = component.ChannelLayout;
                channelSummary.text = channels.IsEmpty
                    ? "No channels."
                    : string.Join("\n", channels.Channels.Select(channel => channel.ToString()));
                channelProblems.text = string.Join("\n", component.ChannelProblems);
                SetVisible(channelProblems, component.ChannelProblems.Count > 0);
            }
        }

        private static void SetVisible(VisualElement element, bool visible) =>
            GeneratorSettingsSection.SetVisible(element, visible);
    }
}
