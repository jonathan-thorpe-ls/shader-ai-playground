using System;
using System.IO;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// What the Reactive Geometry scene builders share (Phase 7, plan §5.3): a new scene, the
    /// camera and light of the demo rigs, hosts, panels, serialized values set by property path,
    /// and saving at the scene's present path with its GUID kept. The scene folder is the one
    /// constant of <see cref="ReactiveGeometryDemoCatalogue.SceneRoot"/>.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryDemoUtility
    {
        public const string SceneRoot = ReactiveGeometryDemoCatalogue.SceneRoot;
        public const string PanelSettingsPath = SceneRoot + "/TestScenePanelSettings.asset";
        public const string MenuRoot = "Sonosthesia/Reactive Geometry/";

        /// <summary>The background of every demo camera.</summary>
        public static readonly Color Background = new(0.025f, 0.03f, 0.045f, 1f);

        public static string ScenePath(string relativePath) => $"{SceneRoot}/{relativePath}.unity";

        /// <summary>
        /// Asks to save modified scenes before a builder replaces the open scene. Menu entry
        /// points call it; code that calls a builder directly decides for itself.
        /// </summary>
        public static bool ConfirmReplaceOpenScenes() =>
            EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();

        /// <summary>A new empty scene, replacing the open ones.</summary>
        public static Scene NewScene() =>
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        public static GameObject Root(string name) => new(name);

        public static GameObject Child(Transform parent, string name, Vector3 localPosition = default)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.SetParent(parent, false);
            gameObject.transform.localPosition = localPosition;
            return gameObject;
        }

        /// <summary>
        /// The camera of the Phase 1 to 3 rigs: <i>Main Camera</i>, tagged so, clearing to
        /// <see cref="Background"/>, with an <see cref="AudioListener"/> where the saved scene had
        /// one, then URP's camera data (no post-processing, no anti-aliasing).
        /// </summary>
        public static Camera Camera(
            Transform parent, Vector3 localPosition, Quaternion localRotation, bool audioListener)
        {
            GameObject gameObject = Child(parent, "Main Camera", localPosition);
            gameObject.transform.localRotation = localRotation;
            gameObject.tag = "MainCamera";
            var camera = gameObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            if (audioListener)
                gameObject.AddComponent<AudioListener>();
            gameObject.AddComponent<UniversalAdditionalCameraData>();
            return camera;
        }

        /// <summary>
        /// The camera of the Phase 4 to 6 scenes, as they were saved: <i>Main Camera</i> at the
        /// scene root, tagged so, with Unity's defaults (clearing to the skybox) and no URP camera
        /// data, and an <see cref="AudioListener"/> where the saved scene had one.
        /// </summary>
        public static Camera SceneCamera(Vector3 position, Quaternion rotation, bool audioListener)
        {
            GameObject gameObject = Child(null, "Main Camera", position);
            gameObject.transform.localRotation = rotation;
            gameObject.tag = "MainCamera";
            var camera = gameObject.AddComponent<Camera>();
            if (audioListener)
                gameObject.AddComponent<AudioListener>();
            return camera;
        }

        /// <summary>The demo light: <i>Directional Light</i>, white, no shadows.</summary>
        public static Light DirectionalLight(Transform parent, Quaternion localRotation, float intensity)
        {
            GameObject gameObject = Child(parent, "Directional Light");
            gameObject.transform.localRotation = localRotation;
            var light = gameObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            return light;
        }

        /// <summary>
        /// Adds a host to <paramref name="gameObject"/> with <paramref name="generator"/>. Call it
        /// on an inactive object, set what else the host needs, then activate the object: the
        /// host generates once, when it is enabled with everything set.
        /// </summary>
        public static ProceduralMeshRenderer Host(GameObject gameObject, GeometryGeneratorSettings generator)
        {
            if (gameObject.activeSelf)
                throw new InvalidOperationException($"{gameObject.name}: add the host to an inactive object.");
            var host = gameObject.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(generator);
            return host;
        }

        /// <summary>
        /// The rig of the Phase 1 to 3 scenes: a root named after the scene holding the camera,
        /// the light and an icosphere host of radius 1, in that order. Returns the host's object,
        /// <b>inactive</b>: add its other components (overlay, panel, controller, in that order),
        /// then activate it.
        /// </summary>
        public static GameObject IcosphereRig(
            string rootName, string hostName, float cameraDistance, Quaternion lightRotation,
            int frequency, bool simulation, bool audioListener)
        {
            Transform root = Root(rootName).transform;
            Camera(root, new Vector3(0f, 0f, -cameraDistance), Quaternion.identity, audioListener);
            DirectionalLight(root, lightRotation, 1.25f);
            GameObject hostObject = Child(root, hostName);
            hostObject.SetActive(false);
            ProceduralMeshRenderer host = Host(hostObject,
                new IcosphereGeneratorSettings { frequency = frequency, radius = 1f });
            host.SimulationEnabled = simulation;
            return hostObject;
        }

        /// <summary>A UI Toolkit panel with the shared panel settings and the given tree.</summary>
        public static UIDocument Panel(GameObject gameObject, string uxmlPath)
        {
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = Load<PanelSettings>(PanelSettingsPath);
            document.visualTreeAsset = Load<VisualTreeAsset>(uxmlPath);
            return document;
        }

        public static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
                throw new FileNotFoundException($"No {typeof(T).Name} at {path}.");
            return asset;
        }

        /// <summary>
        /// Sets serialized values of <paramref name="target"/> by property path, as pairs of path
        /// and value: <c>bool</c>, <c>int</c>, <c>float</c>, <c>string</c>, <c>Vector3</c>,
        /// <c>Color</c>, an enum value (set by name) or an object reference.
        /// </summary>
        public static void Set(Object target, params (string Path, object Value)[] values)
        {
            using var serialized = new SerializedObject(target);
            foreach ((string path, object value) in values)
            {
                SerializedProperty property = serialized.FindProperty(path)
                    ?? throw new ArgumentException($"{target.GetType().Name} has no serialized '{path}'.");
                switch (value)
                {
                    case bool b: property.boolValue = b; break;
                    case int i: property.intValue = i; break;
                    case float f: property.floatValue = f; break;
                    case string s: property.stringValue = s; break;
                    case Vector3 v: property.vector3Value = v; break;
                    case Color c: property.colorValue = c; break;
                    case Enum e:
                        int index = Array.IndexOf(property.enumNames, e.ToString());
                        if (index < 0)
                            throw new ArgumentException($"{target.GetType().Name}.{path} has no value {e}.");
                        property.enumValueIndex = index;
                        break;
                    case Object o: property.objectReferenceValue = o; break;
                    case null: property.objectReferenceValue = null; break;
                    default:
                        throw new ArgumentException($"{target.GetType().Name}.{path}: {value.GetType().Name} is not supported.");
                }
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Sets an enum by the name of its value, for an enum the builder cannot name (a private one).</summary>
        public static void SetEnumName(Object target, string path, string valueName)
        {
            using var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(path)
                ?? throw new ArgumentException($"{target.GetType().Name} has no serialized '{path}'.");
            int index = Array.IndexOf(property.enumNames, valueName);
            if (index < 0)
                throw new ArgumentException($"{target.GetType().Name}.{path} has no value {valueName}.");
            property.enumValueIndex = index;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Saves <paramref name="scene"/> at the scene's present path. The GUID in the
        /// <c>.meta</c> is kept: if Unity wrote another one, the old one is put back, so that
        /// whatever refers to the scene still finds it.
        /// </summary>
        public static void Save(Scene scene, string relativePath)
        {
            string path = ScenePath(relativePath);
            string guidBefore = File.Exists(path + ".meta") ? AssetDatabase.AssetPathToGUID(path) : null;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!EditorSceneManager.SaveScene(scene, path))
                throw new IOException($"Could not save {path}.");

            string guidAfter = AssetDatabase.AssetPathToGUID(path);
            if (guidBefore != null && guidAfter != guidBefore)
            {
                string meta = File.ReadAllText(path + ".meta");
                File.WriteAllText(path + ".meta",
                    Regex.Replace(meta, @"^guid: \w+", "guid: " + guidBefore, RegexOptions.Multiline));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                Debug.LogWarning($"{path}: Unity gave the scene a new GUID; the old one was restored.");
            }
        }
    }
}
