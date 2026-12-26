using System;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using Sonosthesia.VirtualInstrument.Demos.Editor;
using Sonosthesia.XR;
using Sonosthesia.XR.Channels;
using Sonosthesia.XR.Instrument;
using Sonosthesia.XR.Simulation;
using Sonosthesia.XR.Toolkit;
using Sonosthesia.XR.UI;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using Object = UnityEngine.Object;

namespace Sonosthesia.XRInteraction.Demos.Editor
{
    /// <summary>
    /// What the builders of this section share: its scene folder, named in one constant as the
    /// repository guide asks, the rig's prefab, the simulator, and small helpers.
    /// </summary>
    public static class XRDemoUtility
    {
        public const string SceneRoot = "Assets/Scenes/XRInteraction";
        public const string Phase1Root = SceneRoot + "/Phase1";
        public const string Shared = SceneRoot + "/Shared";
        public const string RigPath = Shared + "/XR Rig.prefab";
        /// <summary>Where Unity puts the Toolkit's samples: only what is used of them is here (Phase 1, D3).</summary>
        public const string Samples = "Assets/Samples/XR Interaction Toolkit/3.7.0";
        public const string ActionsPath = Samples + "/Starter Assets/XRI Default Input Actions.inputactions";
        public const string SimulatorPath = Samples + "/XR Interaction Simulator/XR Interaction Simulator.prefab";

        public static readonly Color Accent = new(1f, 0.62f, 0.15f);

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }

        /// <summary>A material of the section, made or updated.</summary>
        public static Material Material(string name, Color color, bool lit = true, float smoothness = 0.35f)
        {
            string folder = Shared + "/Materials", path = $"{folder}/{name}.mat";
            EnsureFolder(folder);
            Shader shader = Shader.Find("Universal Render Pipeline/" + (lit ? "Lit" : "Unlit"));
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.shader = shader;
            material.SetColor("_BaseColor", color);
            if (lit) material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>The brackets of what can be held: white, as each one's colour is set on it.</summary>
        public static Material Marks() => Material("Marks", Color.white, false);

        /// <summary>
        /// The settings of the panel, in the package: in the world, with a collider of the panel's own.
        /// Unity shows that last setting in the Inspector only.
        /// </summary>
        public static PanelSettings MakePanelSettings()
        {
            PanelSettings settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(XRPanel.DefaultSettings);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, XRPanel.DefaultSettings);
            }
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>("Packages/com.sonosthesia.xr/Runtime/UI/XRPanelTheme.tss");
            settings.renderMode = PanelRenderMode.WorldSpace;
            SerializedObject serialized = new(settings);
            SerializedProperty mode = serialized.FindProperty("m_ColliderUpdateMode");
            mode.enumValueIndex = System.Array.IndexOf(mode.enumNames, "Keep");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            return settings;
        }

        /// <summary>Makes the rig's prefab again, in place.</summary>
        public static GameObject BuildRig()
        {
            InputActionAsset actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            if (actions == null) throw new InvalidOperationException($"The Toolkit's starter actions are not at {ActionsPath}.");
            Object[] parts = AssetDatabase.LoadAllAssetsAtPath(ActionsPath);
            InputActionReference Reference(string map, string action)
            {
                foreach (Object part in parts)
                    // The importer keeps a second, hidden reference to each action for older projects.
                    if (part is InputActionReference reference && (part.hideFlags & HideFlags.HideInHierarchy) == 0
                        && reference.action != null && reference.action.name == action && reference.action.actionMap.name == map)
                        return reference;
                throw new InvalidOperationException($"No action {map}/{action} in {ActionsPath}.");
            }
            XROrigin rig = XRRigFactory.Make(new XRRigFactory.Parts
            {
                Actions = actions,
                Reference = Reference,
                Body = Material("Controller", new Color(0.16f, 0.17f, 0.2f)),
                Tip = Material("Fingertip", new Color(0.75f, 0.85f, 1f)),
                Ray = Material("Ray", new Color(0.7f, 0.85f, 1f), false),
            });
            Camera camera = rig.Camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.07f, 0.08f, 0.1f);
            RigTouch.Add(rig);
            EnsureFolder(Shared);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(rig.gameObject, RigPath);
            Object.DestroyImmediate(rig.gameObject);
            return prefab;
        }

        /// <summary>The rig, the workspace, the session, the Toolkit's simulator and the scripted devices.</summary>
        public static SimulationDirector Person(GameObject rigPrefab, XRShow show, Vector3 showHead, Vector3 showLooksAt, float back = 0.9f)
        {
            GameObject rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            XROrigin origin = rig.GetComponent<XROrigin>();

            GameObject workspace = new("XR Workspace");
            workspace.AddComponent<XRWorkspace>();
            workspace.AddComponent<XRDesktopKeys>();

            GameObject simulation = new("Simulation");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SimulatorPath);
            if (prefab == null) throw new InvalidOperationException($"The Toolkit's simulator is not at {SimulatorPath}.");
            GameObject simulator = (GameObject)PrefabUtility.InstantiatePrefab(prefab, simulation.transform);
            XRInteractionSimulator toolkit = simulator.GetComponent<XRInteractionSimulator>();
            toolkit.cameraTransform = origin.Camera.transform;
            foreach (XRRigHand hand in rig.GetComponentsInChildren<XRRigHand>(true))
            {
                // The simulator aims the ray at what is clicked from where the controller is. It asks
                // for hands too, and warns when there are none.
                if (hand.Side == XRSide.Left) toolkit.leftControllerTransform = toolkit.leftHandAimTransform = hand.transform;
                else toolkit.rightControllerTransform = toolkit.rightHandAimTransform = hand.transform;
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(toolkit);

            GameObject scripted = new("Scripted Devices");
            scripted.transform.SetParent(simulation.transform, false);
            ScriptedDevices devices = scripted.AddComponent<ScriptedDevices>();
            devices.Origin = origin;
            scripted.SetActive(false);

            GameObject view = new("Show View");
            view.transform.SetParent(simulation.transform, false);
            view.transform.position = showHead;
            view.transform.LookAt(showLooksAt);
            SimulationDirector director = simulation.AddComponent<SimulationDirector>();
            director.Configure(simulator, devices, show, view.transform);
            director.Stand(rig.transform, new Vector3(0f, 0f, -back));

            new GameObject("XR Session").AddComponent<XRSession>().Configure(simulation);
            return director;
        }

        public static GameObject Shape(PrimitiveType type, string name, Material material, Transform parent, Vector3 position, Vector3 scale, bool collider = true)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            if (!collider) Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.GetComponent<Renderer>().sharedMaterial = material;
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localScale = scale;
            return shape;
        }

        /// <summary>A shape that can be selected and moved, with its brackets.</summary>
        public static Movable MovableShape(PrimitiveType type, string name, Material material, Transform parent, Vector3 position, Vector3 scale, MoveRules? rules = null)
        {
            GameObject shape = Shape(type, name, material, parent, position, scale);
            shape.AddComponent<Selectable>().Configure(name);
            Movable movable = shape.AddComponent<Movable>();
            movable.Configure(rules ?? MoveRules.Default);
            shape.AddComponent<HoldMarks>().Configure(Marks());
            return movable;
        }

        /// <summary>Words in the scene, <paramref name="height"/> metres high, read from the front (looking along +z).</summary>
        public static TextMeshPro Words(string name, string words, Transform parent, Vector3 position, Vector2 size, float height, TextAlignmentOptions align, Quaternion? rotation = null)
        {
            GameObject o = new(name);
            o.transform.SetParent(parent, false);
            TextMeshPro text = o.AddComponent<TextMeshPro>();
            o.transform.localPosition = position;
            o.transform.localRotation = rotation ?? Quaternion.identity;
            text.rectTransform.sizeDelta = size;
            // A point of a text in the world is a tenth of a unit's 72nd of an inch: a size of 10 is about 1 m tall capitals at 0.7.
            text.fontSize = height * 14f;
            text.alignment = align;
            text.color = new Color(0.86f, 0.9f, 0.95f);
            text.text = words;
            return text;
        }

        /// <summary>The hub of a scene's instruments, with no channel yet: each instrument adds its two.</summary>
        public static ControlChannelHub Hub() => VirtualInstrumentDemoUtility.Hub(null);

        /// <summary>
        /// An instrument that can be played and arranged: its layout, its own channels of touches and
        /// of gestures, the map between them, and a synth with its voices. What a touch does to a
        /// sound is Virtual Instrument's; none of it is this section's.
        /// </summary>
        public static LayoutEditing MakeInstrument(ControlChannelHub hub, string title, LayoutDefinition definition, Phase1Patch patch, Vector3 position, float turn, Color color)
        {
            SoundMapping mapping = VirtualInstrumentPhase1Builder.Mapping(patch);
            if (mapping == null) throw new InvalidOperationException($"Virtual Instrument's sound mapping {patch} is missing: Sonosthesia > Virtual Instrument > Phase 1 > Write Mappings.");
            string id = title.ToLowerInvariant().Replace(' ', '-'), touches = id + "-touch", gestures = id + "-gesture", voices = id + "-voice";
            ChannelDeclaration[] rows = new ChannelDeclaration[hub.Declarations.Count + 2];
            for (int i = 0; i < rows.Length - 2; i++) rows[i] = hub.Declarations[i];
            rows[^2] = VirtualInstrumentPhase1Builder.GestureRow(gestures);
            rows[^1] = VirtualInstrumentPhase1Builder.VoiceRow(voices, patch);
            hub.SetDeclarations(rows);

            definition.channels.touch = touches;
            Material material = Material("Instrument " + title, color, smoothness: 0.5f);
            foreach (ElementTemplate template in definition.templates)
            {
                // Played with a fingertip, whatever strikes it elsewhere.
                template.contact = ContactKind.Touch;
                template.material = material;
            }
            PitchedLayout layout = VirtualInstrumentPhase2Builder.MakeLayout(title, hub.transform, position, definition);
            layout.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
            LayoutEditing editing = layout.gameObject.AddComponent<LayoutEditing>();
            editing.Configure(title, Marks());

            // Beside the layout, whose children are its own.
            Transform sound = new GameObject(title + " Sound").transform;
            sound.SetParent(hub.transform, false);
            sound.gameObject.AddComponent<GestureMap>().Configure(touches, gestures, AssetDatabase.LoadAssetAtPath<GestureMapping>(VirtualInstrumentPhase1Builder.TouchMappingPath), 60f);
            sound.gameObject.AddComponent<AudioSource>().playOnAwake = false;
            WavetableSynthGenerator synth = sound.gameObject.AddComponent<WavetableSynthGenerator>();
            synth.tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(VirtualInstrumentDemoUtility.FactoryTables);
            synth.initialPatch = VirtualInstrumentPhase1Patches.ReadPatch(patch);
            sound.gameObject.AddComponent<SoundMap>().Configure(gestures, voices, mapping);
            sound.gameObject.AddComponent<VoicePlayer>().Configure(voices, synth);
            return editing;
        }

        public static void Light(Transform parent)
        {
            GameObject sun = new("Light");
            sun.transform.SetParent(parent, false);
            sun.transform.rotation = Quaternion.Euler(52f, -28f, 0f);
            Light light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;
        }
    }
}
