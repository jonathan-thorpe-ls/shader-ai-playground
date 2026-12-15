using System.Collections.Generic;
using System.IO;
using Sonosthesia.ModelImporter;
using Sonosthesia.ProcGeo;
using Sonosthesia.ReactiveGeometry.TestScenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;
using static Sonosthesia.ReactiveGeometry.Editor.ModelImporterPathDemoBuilder;

namespace Sonosthesia.ReactiveGeometry.Editor
{
    /// <summary>
    /// Builds the M6 demo: a ring of imported models around a camera that turns on the
    /// spot. Every model keeps its own normals (skinned, not recomputed) and skips its
    /// pipeline while out of view; a panel counts who updated and who did not.
    /// </summary>
    public static class ModelImporterPerformanceDemoBuilder
    {
        public const string ScenePath = ModelImporterDemoBuilder.Folder + "/06_ImportedGrove.unity";
        public const string CoralPath = "Assets/Models/Coral.rglb";
        public const string TentaclePath = "Assets/Models/AnimatedTentacle.rglb";
        public const string DemoName = "Grove Demo";
        public const string PivotName = "Camera Pivot";
        public const int ModelCount = 24;
        public const float Radius = 7f;
        public const float MaximumDisplacement = 0.25f;
        private const string PanelSettingsPath = "Assets/Scenes/ReactiveGeometry/TestScenePanelSettings.asset";

        [MenuItem("Sonosthesia/Model Importer/Create Imported Grove Demo")]
        public static void CreateImportedGroveDemo()
        {
            // The scene first: creating one unloads assets nothing refers to yet.
            Scene scene = NewScene(new Vector3(0f, 1.7f, 0f), new Vector3(0f, 1.4f, Radius));
            Camera lens = Camera.main;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.04f, 0.05f, 0.07f);
            lens.fieldOfView = 55f;
            GameObject pivot = new(PivotName);
            lens.transform.SetParent(pivot.transform, true);
            // No shadows: a model behind the camera that cast one into view would have to
            // be drawn, and so updated, and the count on the panel would be harder to read.
            GameObject.Find("Directional Light").GetComponent<Light>().shadows = LightShadows.None;

            ReactiveModelAsset coral = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(CoralPath);
            ReactiveModelAsset tentacle = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(TentaclePath);
            if (coral == null || !coral.IsValid || tentacle == null || !tentacle.IsValid)
            {
                Debug.LogError(
                    $"{CoralPath} or {TentaclePath} is missing or failed to import. Build them with Blender/build.py.");
                return;
            }

            List<ProceduralMeshRenderer> hosts = new();
            for (int index = 0; index < ModelCount; index++)
            {
                bool isCoral = index % 2 == 0;
                ReactiveModelAsset model = isCoral ? coral : tentacle;
                float angle = index * 360f / ModelCount;
                Bounds bounds = model.Content.bounds;
                float scale = (isCoral ? 2.6f : 3f) / Mathf.Max(bounds.size.y, 0.01f);

                GameObject modelObject = new($"{(isCoral ? "Coral" : "Tentacle")} {index + 1:00}");
                modelObject.transform.position =
                    Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, Radius) + Vector3.up * (-bounds.min.y * scale);
                modelObject.transform.rotation = Quaternion.Euler(0f, angle + index * 37f, 0f);
                modelObject.transform.localScale = Vector3.one * scale;

                ImportedModelGeneratorSettings settings = new(model);
                settings.pathDeformation.normals = PathNormalMode.Skinned;
                // The host pads its bounds by this much on every side, and a model is in view
                // when its bounds are. The default of 2 m would keep most of the ring in view.
                settings.pathDeformation.maximumDisplacement = MaximumDisplacement;
                ProceduralMeshRenderer host = modelObject.AddComponent<ProceduralMeshRenderer>();
                host.SetGeneratorSettings(settings);
                host.UpdateWhenOffscreen = false;
                host.SetColor(Color.HSVToRGB(index / (float)ModelCount, 0.5f, 0.9f));
                hosts.Add(host);

                // Every model moves in its own time, so one that was skipped while out of
                // view can be seen to have kept its place when it comes back.
                PathWaveDeformer wave = modelObject.AddComponent<PathWaveDeformer>();
                Set(wave, ("amplitude", isCoral ? 0.06f : 0.02f), ("localDirection", Vector3.right),
                    ("spatialFrequency", 2.5f), ("speed", 1.2f + 0.08f * index), ("phase", index * 0.7f));
                if (!isCoral)
                {
                    PathClipPlayer player = modelObject.AddComponent<PathClipPlayer>();
                    Set(player, ("clip", index % 4 == 1 ? "Curl" : "Swirl"), ("playing", true),
                        ("speed", 0.8f + 0.03f * index), ("weight", 1f), ("loop", true),
                        ("startTime", index * 0.37f % 3f));
                }
            }

            GameObject demoObject = new(DemoName);
            UIDocument document = demoObject.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            ImportedGroveDemo demo = demoObject.AddComponent<ImportedGroveDemo>();
            SerializedObject serialized = new(demo);
            SerializedProperty list = serialized.FindProperty("hosts");
            list.arraySize = hosts.Count;
            for (int index = 0; index < hosts.Count; index++)
                list.GetArrayElementAtIndex(index).objectReferenceValue = hosts[index];
            serialized.FindProperty("cameraPivot").objectReferenceValue = pivot.transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            Directory.CreateDirectory(ModelImporterDemoBuilder.Folder);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"Created {ScenePath}.");
        }
    }
}
