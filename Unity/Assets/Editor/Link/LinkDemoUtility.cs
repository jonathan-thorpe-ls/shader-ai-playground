using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sonosthesia.Link.Demos.Editor
{
    /// <summary>
    /// Helpers of the Link scene builders. The section's own: they call no other section's
    /// builder (the repository's rule: areas stay apart).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LinkDemoUtility
    {
        /// <summary>The section's scene folder (the repository's rule: scenes by section).</summary>
        public const string SceneRoot = "Assets/Scenes/Link";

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
            camera.backgroundColor = new Color(0.03f, 0.035f, 0.05f);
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

        /// <summary>The scene's root with its connection: the first hub found on the network, unless changed in the Inspector.</summary>
        public static LinkConnection Connection(LinkConnection.HubChoice choice = LinkConnection.HubChoice.FirstFound, string address = "127.0.0.1:47400")
        {
            GameObject root = new("Link");
            LinkConnection connection = root.AddComponent<LinkConnection>();
            connection.Hub = choice;
            connection.Address = address;
            return connection;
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
        public static TextMesh Label(string text, Vector3 position, float size = 0.25f, TextAnchor anchor = TextAnchor.UpperLeft, Transform parent = null)
        {
            GameObject label = new("Label");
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

        /// <summary>The status text, held by the camera at its top left so that it never meets the scene.</summary>
        public static TextMesh Caption(Camera camera)
        {
            const float distance = 2f;
            float halfHeight = distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfWidth = halfHeight * 16f / 9f;
            TextMesh label = Label("", Vector3.zero, 0.0075f, TextAnchor.UpperLeft, camera.transform);
            label.name = "Status Text";
            label.transform.localPosition = new Vector3(-halfWidth * 0.96f, halfHeight * 0.95f, distance);
            label.transform.localRotation = Quaternion.identity;
            return label;
        }

        /// <summary>Breaks a caption into lines of at most <paramref name="width"/> characters, at spaces.</summary>
        public static string Wrap(string text, int width = 110)
        {
            System.Text.StringBuilder builder = new();
            foreach (string paragraph in text.Split('\n'))
            {
                if (builder.Length > 0) builder.Append('\n');
                int line = 0;
                foreach (string word in paragraph.Split(' '))
                {
                    if (line > 0 && line + 1 + word.Length > width)
                    {
                        builder.Append('\n');
                        line = 0;
                    }
                    else if (line > 0)
                    {
                        builder.Append(' ');
                        line++;
                    }
                    builder.Append(word);
                    line += word.Length;
                }
            }
            return builder.ToString();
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

        public static bool IsBlack(int key) => (key % 12) is 1 or 3 or 6 or 8 or 10;

        /// <summary>A keyboard of <paramref name="count"/> keys from <paramref name="lowest"/>; the renderers, lowest first.</summary>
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
