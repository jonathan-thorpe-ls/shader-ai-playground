using Sonosthesia.Channels;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos.Editor
{
    /// <summary>
    /// What the Virtual Instrument builders and tests share: the section's scene folder (named in
    /// one constant, as the repository guide asks), the factory tables the patches play, and small
    /// helpers to make the assets of a scene.
    /// </summary>
    public static class VirtualInstrumentDemoUtility
    {
        public const string SceneRoot = "Assets/Scenes/VirtualInstrument";
        public const string Phase1Root = SceneRoot + "/Phase1";
        public const string Phase2Root = SceneRoot + "/Phase2";
        public const string Phase3Root = SceneRoot + "/Phase3";
        public const string Phase4Root = SceneRoot + "/Phase4";
        public const string FactoryTables = "Packages/com.sonosthesia.sound/Factory/Wavetables/FactoryWavetables.asset";

        /// <summary>Makes the folders of a path that do not exist.</summary>
        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }

        /// <summary>Saves an object made in memory as an asset at a path, keeping the asset's GUID when it exists.</summary>
        public static T Save<T>(T made, string path) where T : ScriptableObject
        {
            EnsureFolder(path.Substring(0, path.LastIndexOf('/')));
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(made, path);
                return made;
            }
            string name = existing.name;
            EditorUtility.CopySerialized(made, existing);
            existing.name = name;
            Object.DestroyImmediate(made);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssetIfDirty(existing);
            return existing;
        }

        /// <summary>A URP Lit material in a folder, made or updated.</summary>
        public static Material Lit(string folder, string name, Color color, float smoothness = 0.4f)
        {
            EnsureFolder(folder);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            string path = $"{folder}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>A physics material in a folder, made or updated.</summary>
        public static PhysicsMaterial Bouncy(string folder, string name, float bounciness)
        {
            EnsureFolder(folder);
            string path = $"{folder}/{name}.asset";
            PhysicsMaterial material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                material = new PhysicsMaterial(name);
                AssetDatabase.CreateAsset(material, path);
            }
            material.bounciness = bounciness;
            material.bounceCombine = PhysicsMaterialCombine.Maximum;
            material.dynamicFriction = 0.3f;
            material.staticFriction = 0.3f;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>A primitive, with or without its collider.</summary>
        public static GameObject Shape(PrimitiveType type, string name, Material material, Transform parent, bool collider = false)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            if (!collider) Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.GetComponent<Renderer>().sharedMaterial = material;
            if (parent != null) shape.transform.SetParent(parent, false);
            return shape;
        }

        /// <summary>A hub on a game clock, the scene's default, with the rows given.</summary>
        public static ControlChannelHub Hub(Transform parent, params ChannelDeclaration[] rows)
        {
            GameObject made = new("Channel Hub");
            made.transform.SetParent(parent, false);
            ControlChannelHub hub = made.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Game, true, rows);
            return hub;
        }

        /// <summary>A camera that looks at a point, with the scene's audio listener.</summary>
        public static Camera Camera(Transform parent, Vector3 position, Vector3 lookAt)
        {
            GameObject made = new("Camera") { tag = "MainCamera" };
            made.transform.SetParent(parent, false);
            made.transform.position = position;
            made.transform.LookAt(lookAt);
            Camera camera = made.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.08f, 0.08f, 0.1f);
            camera.nearClipPlane = 0.02f;
            camera.fieldOfView = 40f;
            made.AddComponent<AudioListener>();
            return camera;
        }

        /// <summary>A directional light.</summary>
        public static Light Sun(Transform parent)
        {
            GameObject made = new("Light");
            made.transform.SetParent(parent, false);
            made.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light light = made.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            return light;
        }
    }
}
