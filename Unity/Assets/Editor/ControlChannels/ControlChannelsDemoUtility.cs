using System.IO;
using Sonosthesia.Channels;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sonosthesia.ControlChannels.Editor
{
    /// <summary>
    /// Helpers of the Control Channels scene builders (plan §5.9, D14). They do not call the
    /// Control Signals builders' helpers: this section's scenes use channels alone.
    /// </summary>
    public static class ControlChannelsDemoUtility
    {
        /// <summary>The section's scene folder (the repository's rule: scenes by section).</summary>
        public const string SceneRoot = "Assets/Scenes/ControlChannels";

        /// <summary>Makes a folder under <see cref="SceneRoot"/> if needed and returns its path.</summary>
        public static string Folder(params string[] parts)
        {
            string path = SceneRoot;
            EnsureFolder(path);
            foreach (string part in parts)
            {
                string next = $"{path}/{part}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(path, part);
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

        /// <summary>A URP Lit material, written to (or updated in) the phase's Materials folder.</summary>
        public static Material Lit(string folder, string name, Color color, bool emissive = false, float smoothness = 0.4f)
        {
            Material material = MaterialAsset(folder, name, "Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            if (emissive)
            {
                // URP validates a material each time it is loaded and keeps _EMISSION on only when
                // the GI flags hold RealtimeDirectEmission (BaseShaderGUI.SetMaterialKeywords). With
                // the indirect flag alone the keyword went at the next load, and the emission that
                // handlers and slots write through property blocks never showed.
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission
                                                   | MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
                material.SetColor("_EmissionColor", Color.black);
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>A material for lines and trails: vertex colours, alpha blended.</summary>
        public static Material Lines(string folder, string name)
        {
            Material material = MaterialAsset(folder, name, "Sprites/Default");
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>A material for particles: URP's unlit particles, additive.</summary>
        public static Material Particles(string folder, string name, Color color)
        {
            Material material = MaterialAsset(folder, name, "Universal Render Pipeline/Particles/Unlit");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material MaterialAsset(string folder, string name, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
                throw new System.InvalidOperationException($"Shader '{shaderName}' not found.");
            string materials = $"{folder}/Materials";
            if (!AssetDatabase.IsValidFolder(materials))
                AssetDatabase.CreateFolder(folder, "Materials");
            string path = $"{materials}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }
            return material;
        }

        /// <summary>A physics material asset in the phase's Materials folder.</summary>
        public static PhysicsMaterial Bouncy(string folder, string name, float bounciness)
        {
            string materials = $"{folder}/Materials";
            if (!AssetDatabase.IsValidFolder(materials))
                AssetDatabase.CreateFolder(folder, "Materials");
            string path = $"{materials}/{name}.asset";
            PhysicsMaterial material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                material = new PhysicsMaterial(name);
                AssetDatabase.CreateAsset(material, path);
            }
            material.bounciness = bounciness;
            material.bounceCombine = PhysicsMaterialCombine.Maximum;
            material.dynamicFriction = 0.4f;
            material.staticFriction = 0.4f;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Saves a temporary object as a prefab asset (keeping the asset's GUID) and destroys it.</summary>
        public static GameObject Prefab(GameObject temporary, string folder, string name)
        {
            string prefabs = $"{folder}/Prefabs";
            if (!AssetDatabase.IsValidFolder(prefabs))
                AssetDatabase.CreateFolder(folder, "Prefabs");
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(temporary, $"{prefabs}/{name}.prefab");
            Object.DestroyImmediate(temporary);
            return asset;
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
        public static TextMesh Label(string text, Vector3 position, float size = 0.25f, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            GameObject label = new($"Label {text}");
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

        public static void Save(Scene scene, string path)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, path))
                throw new IOException($"Could not save {path}.");
            AssetDatabase.SaveAssets();
        }
    }
}
