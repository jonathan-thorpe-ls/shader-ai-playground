using System.IO;
using Sonosthesia.ModelImporter;
using Sonosthesia.ProcGeo;
using Sonosthesia.ReactiveGeometry.TestScenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Sonosthesia.ReactiveGeometry.Editor
{
    /// <summary>Builds the model importer demo scenes under Assets/Scenes/ModelImporter.</summary>
    public static class ModelImporterDemoBuilder
    {
        public const string Folder = "Assets/Scenes/ModelImporter";
        public const string BlobScenePath = Folder + "/01_ImportedBlob.unity";
        public const string BlobModelPath = "Assets/Models/Blob.rglb";
        private const string PanelSettingsPath = "Assets/Scenes/ReactiveGeometry/TestScenePanelSettings.asset";

        [MenuItem("Sonosthesia/Model Importer/Create Imported Blob Demo")]
        public static void CreateImportedBlobDemo()
        {
            // The scene first: opening one unloads assets nothing refers to yet, which
            // would leave a model loaded before it destroyed.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ReactiveModelAsset model = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(BlobModelPath);
            if (model == null || !model.IsValid)
            {
                Debug.LogError(
                    $"{BlobModelPath} is missing or failed to import. Build it with Blender/build.py first.");
                return;
            }

            Bounds bounds = model.Content.bounds;

            GameObject camera = new("Main Camera") { tag = "MainCamera" };
            camera.transform.position = bounds.center + new Vector3(0f, 0.6f, -4.2f);
            camera.transform.LookAt(bounds.center);
            Camera lens = camera.AddComponent<Camera>();
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.05f, 0.06f, 0.08f);

            GameObject light = new("Directional Light");
            light.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            light.AddComponent<Light>().type = LightType.Directional;

            GameObject blob = new("Imported Blob");
            ProceduralMeshRenderer host = blob.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(new ImportedModelGeneratorSettings(model));

            // A graph pulse from the lowest point: the same point the recipe measured
            // DistanceFromRoot from, so the pulse follows that attribute.
            GeometryFieldSettings fields = GeometryFieldSettings.Default;
            fields.fieldsEnabled = true;
            fields.pulseEnabled = true;
            fields.pulseAmplitude = 3f;
            fields.graphSourceVertex = LowestPoint(model.Content);
            host.SetFieldSettings(fields);

            UIDocument document = blob.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            blob.AddComponent<ImportedModelDemoController>();

            Directory.CreateDirectory(Folder);
            EditorSceneManager.SaveScene(scene, BlobScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"Created {BlobScenePath}.");
        }

        private static int LowestPoint(ReactiveModelContent content)
        {
            int lowest = 0;
            for (int point = 1; point < content.PointCount; point++)
            {
                if (content.positions[point].y < content.positions[lowest].y)
                    lowest = point;
            }
            return lowest;
        }
    }
}
