using System.Collections.Generic;
using System.IO;
using Sonosthesia.Channels;
using Sonosthesia.Midi.Ports;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sonosthesia.Midi.Demos.Editor
{
    /// <summary>
    /// Helpers of the MIDI scene builders. The section's own: they call no other section's
    /// builder (the repository's rule: areas stay apart).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class MidiDemoUtility
    {
        /// <summary>The section's scene folder (the repository's rule: scenes by section).</summary>
        public const string SceneRoot = "Assets/Scenes/MIDI";

        public static string Folder(params string[] parts)
        {
            string path = SceneRoot;
            EnsureFolder(path);
            foreach (string part in parts)
            {
                string next = $"{path}/{part}";
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(path, part);
                path = next;
            }
            return path;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static Scene NewScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        /// <summary>A camera tagged MainCamera with an audio listener, and a sun.</summary>
        public static Camera Stage(Vector3 position, Vector3 euler, float fieldOfView = 50f)
        {
            GameObject eye = new("Main Camera") { tag = "MainCamera" };
            eye.transform.SetPositionAndRotation(position, Quaternion.Euler(euler));
            Camera camera = eye.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.035f, 0.04f, 0.055f);
            camera.fieldOfView = fieldOfView;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 100f;
            eye.AddComponent<AudioListener>();

            GameObject sun = new("Sun");
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.23f, 0.27f);
            return camera;
        }

        /// <summary>The scene's hub, marked scene default, with game time.</summary>
        public static ControlChannelHub Hub(params ChannelDeclaration[] rows)
        {
            GameObject root = new("Channels");
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Game, true, rows);
            return hub;
        }

        /// <summary>A URP Lit material in the folder's Materials folder, made or updated.</summary>
        public static Material Lit(string folder, string name, Color color, bool emissive = false, float smoothness = 0.4f)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            string materials = $"{folder}/Materials";
            if (!AssetDatabase.IsValidFolder(materials)) AssetDatabase.CreateFolder(folder, "Materials");
            string path = $"{materials}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            if (emissive)
            {
                // URP keeps _EMISSION only when the GI flags hold RealtimeDirectEmission; without it
                // the emission written through property blocks does not show.
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission
                                                   | MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
                material.SetColor("_EmissionColor", Color.black);
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>A primitive with its collider removed: for things that are only seen.</summary>
        public static GameObject Shape(PrimitiveType type, string name, Material material, Transform parent = null)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.GetComponent<Renderer>().sharedMaterial = material;
            if (parent != null) shape.transform.SetParent(parent, false);
            return shape;
        }

        /// <summary>A text in the world, with Unity's built-in font.</summary>
        public static TextMesh Label(string text, Vector3 position, float size = 0.25f, TextAnchor anchor = TextAnchor.MiddleLeft,
            Transform parent = null)
        {
            GameObject label = new($"Label {text}");
            if (parent != null) label.transform.SetParent(parent, false);
            label.transform.position = position;
            TextMesh mesh = label.AddComponent<TextMesh>();
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mesh.font = font;
            mesh.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            mesh.text = text;
            mesh.anchor = anchor;
            mesh.characterSize = size;
            mesh.fontSize = 48;
            mesh.color = new Color(0.85f, 0.87f, 0.9f);
            return mesh;
        }

        /// <summary>Saves a temporary object as a prefab asset (keeping the asset's GUID) and destroys it.</summary>
        public static GameObject Prefab(GameObject temporary, string folder, string name)
        {
            string prefabs = $"{folder}/Prefabs";
            if (!AssetDatabase.IsValidFolder(prefabs)) AssetDatabase.CreateFolder(folder, "Prefabs");
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(temporary, $"{prefabs}/{name}.prefab");
            Object.DestroyImmediate(temporary);
            return asset;
        }

        public static void Save(Scene scene, string path)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, path))
                throw new IOException($"Could not save {path}.");
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// The input of a scene: a switch that takes a local port when one is chosen and open,
        /// and otherwise the scene's pattern. The port names none, so the pattern plays until
        /// someone sets <c>Port Name</c> (or * for the first port).
        /// </summary>
        public static MidiInputSwitch Inputs(string patternName, List<MidiPatternStep> steps, float loop, out MidiPortInput port,
            out MidiPatternInput pattern)
        {
            GameObject root = new("MIDI In");
            GameObject portObject = new("Port");
            portObject.transform.SetParent(root.transform, false);
            port = portObject.AddComponent<MidiPortInput>();
            port.Configure("");
            GameObject patternObject = new("Pattern");
            patternObject.transform.SetParent(root.transform, false);
            pattern = patternObject.AddComponent<MidiPatternInput>();
            pattern.Configure(patternName, steps, loop);
            MidiInputSwitch inputSwitch = root.AddComponent<MidiInputSwitch>();
            inputSwitch.Configure(port, pattern);
            return inputSwitch;
        }

        /// <summary>The output of a scene: a monitor (what was sent, for the displays) in front of a local port that names none.</summary>
        public static MidiOutputMonitor Outputs(out MidiPortOutput port)
        {
            GameObject root = new("MIDI Out");
            GameObject portObject = new("Port");
            portObject.transform.SetParent(root.transform, false);
            port = portObject.AddComponent<MidiPortOutput>();
            port.Configure("");
            MidiOutputMonitor monitor = root.AddComponent<MidiOutputMonitor>();
            monitor.Configure(port);
            return monitor;
        }

        private static readonly bool[] Black = { false, true, false, true, false, false, true, false, true, false, true, false };

        public static bool IsBlack(int key) => Black[key % 12];

        /// <summary>
        /// A keyboard of <paramref name="count"/> keys from <paramref name="lowest"/>, its white keys
        /// spread from <paramref name="left"/> to <paramref name="right"/>; the renderers, lowest first.
        /// </summary>
        public static Renderer[] Keyboard(Transform parent, int lowest, int count, Vector3 left, Vector3 right, Material white, Material black)
        {
            int whites = 0;
            for (int key = lowest; key < lowest + count; key++)
                if (!IsBlack(key)) whites++;
            float step = (right.x - left.x) / Mathf.Max(1, whites - 1);
            Renderer[] keys = new Renderer[count];
            int whiteIndex = 0;
            for (int i = 0; i < count; i++)
            {
                int key = lowest + i;
                bool isBlack = IsBlack(key);
                GameObject shape = Shape(PrimitiveType.Cube, $"Key {key}", isBlack ? black : white, parent);
                if (isBlack)
                {
                    shape.transform.position = left + new Vector3((whiteIndex - 0.5f) * step, 0.1f, 0.25f);
                    shape.transform.localScale = new Vector3(step * 0.55f, 0.2f, 0.7f);
                }
                else
                {
                    shape.transform.position = left + new Vector3(whiteIndex * step, 0f, 0f);
                    shape.transform.localScale = new Vector3(step * 0.9f, 0.15f, 1.2f);
                    whiteIndex++;
                }
                keys[i] = shape.GetComponent<Renderer>();
            }
            return keys;
        }
    }
}
