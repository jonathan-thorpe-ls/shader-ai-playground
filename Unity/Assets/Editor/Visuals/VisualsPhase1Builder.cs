using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Visuals.Channels;
using Sonosthesia.Visuals.Signals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

namespace Sonosthesia.Visuals.Demos.Editor
{
    /// <summary>
    /// Builds the scenes of Phase 1: the stage they share (Demos, plan §5.1), and for each the opened copy of
    /// a sample, a signal graph that all three tracks play, and a channel.
    /// </summary>
    public static partial class VisualsPhase1Builder
    {
        /// <summary>
        /// Where the analysis of a track begins in its audio. Unity's import of an MP3 keeps the silence the
        /// encoder put at the start, which the pipeline's decoder removes: 2,257 samples at 48 kHz in all three
        /// tracks (spike S5, Design §6).
        /// </summary>
        public const double AnalysisStart = 2257.0 / 48000.0;

        private const string Folder = VisualsPhase1.Folder;
        private const string Menu = VisualsPhase1.Menu;
        private const string Music = "Assets/Music/";

        /// <summary>The tracks in the order of the panel, with their files under <c>Assets/Music</c>.</summary>
        public static readonly (string name, string file)[] Tracks =
        {
            ("Anubis", "Anubis/Anubis"), ("Kepler", "Kepler/kepler"), ("Wrenched", "Wrenched/ES_Wrenched")
        };

        /// <summary>Ribbons a hit of the music launches in scene 1.</summary>
        public const int RibbonsPerHit = 4;

        public static readonly string[] SceneNames =
        {
            "01 Periodic Ribbons", "02 Flowing Ribbons", "03 Swarm", "04 Dissolving Lion", "05 Mushrooms", "06 Roses", "07 Darts", "08 Hologram", "09 Hex Tiles",
            "10 Ocean", "11 Flag", "12 Grass", "13 Shapes", "14 Flow", "15 Windows"
        };

        [MenuItem(Menu + "Create All")]
        public static void CreateAll()
        {
            VisualsPhase1.CopySamples();
            BuildPeriodicRibbons();
            BuildFlowingRibbons();
            BuildSwarm();
            BuildDissolvingLion();
            BuildMushrooms();
            BuildRoses();
            BuildDarts();
            BuildHologram();
            BuildHexTiles();
            BuildOcean();
            BuildFlag();
            BuildGrass();
            BuildShapes();
            BuildFlow();
            BuildWindows();
        }

        // ---- 1 --------------------------------------------------------------------------------------

        [MenuItem(Menu + "01 Periodic Ribbons")]
        public static void BuildPeriodicRibbons()
        {
            Stage stage = NewStage(SceneNames[0], 0, new Vector3(0f, 1.9f, -6f), new Vector3(0f, 1.65f, 0f));
            VisualsSamples.Sample sample = VisualsSamples.PeriodicRibbons;
            VisualsSamples.Copy(sample);
            VisualsOpeners.PeriodicRibbons(sample.MainPath);
            VisualEffect effect = Effect(sample, new Vector3(0f, 0.1f, 0f));

            effect.gameObject.AddComponent<VisualControls>().Configure(effect,
                new VisualControl("turbulence", "Turbulence", VisualControlMode.TimesRest, 4f),
                new VisualControl("width", "Width", VisualControlMode.TimesRest, 0.75f),
                new VisualControl("tipGlow", "TipGlow", VisualControlMode.Absolute, 1f),
                new VisualControl("glow", "Glow", VisualControlMode.TimesRest, 1f),
                new VisualControl("ownSpawn", "OwnSpawn", VisualControlMode.Absolute, 1f));
            var events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Launch", 50f,
                new VisualEventAttribute("texIndex", VisualAttributeMode.Cycle, 0f, 19f),
                new VisualEventAttribute("lifetime", VisualAttributeMode.Random, 0.75f, 1.65f)));
            var slots = effect.gameObject.AddComponent<VisualControlSlots>();
            slots.Configure(null, events, null, effect.transform, new Vector3(2.4f, 0f, 1f));

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kicks = graph.Trigger("drums.hits", "kick", "velocity");
            SignalGraphKit.Wire accents = graph.Gain(graph.Trigger("director.accents", "", "strength", "level=2"), 0.7f);
            graph.Drive("visual.Launch", graph.Merge(kicks, accents), ControlSignalKind.Event);
            // One ribbon is little for a kick: the event goes to the slot several times, each at a place of its own.
            for (int i = 1; i < RibbonsPerHit; i++) graph.Route("visual.Launch", "visual.Launch");
            graph.Drive("visual.Launch.color", graph.SectionColour(0.47f, 0.24f, 0.9f, 1f), ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            graph.Drive("visual.turbulence", graph.Level("bass.loudness", -28f, -7f, 0.4f, 2.6f));
            SignalGraphKit.Wire kick = graph.Kick("280 ms"), snare = graph.Snare("180 ms");
            graph.Drive("visual.width", graph.Add(graph.Level("mix.loudness", -24f, -5f, 0.4f, 0.8f), graph.Times(kick, 1.1f)));
            graph.Drive("visual.glow", graph.Lit(0.12f, (kick, 1.8f), (snare, 0.8f)));
            graph.Drive("visual.tipGlow", graph.Lit(0.2f, (snare, 5f), (graph.Hat(), 2.5f)));
            graph.Drive("visual.ownSpawn", graph.Constant(0f));
            graph.Finish(stage.Target, slots);

            BoxCollider pad = Pad(stage, new Vector3(0f, 2.1f, 0f), new Vector3(12f, 6f, 0.02f));
            stage.Channel("pointer", ChannelSchemas.PointerName);
            var source = stage.TouchRoot.AddComponent<PointerChannelSource>();
            source.ConfigureCollider("pointer", pad, stage.Camera, stage.Pointers(8f,
                new ScriptedStroke(1, 0.0f, 0.1f, new Vector2(0.45f, 0.35f)), new ScriptedStroke(1, 0.6f, 0.1f, new Vector2(0.6f, 0.45f)),
                new ScriptedStroke(1, 1.2f, 0.1f, new Vector2(0.75f, 0.35f)),
                new ScriptedStroke(1, 2.4f, 2.5f, new Vector2(0.4f, 0.3f), new Vector2(0.6f, 0.55f), new Vector2(0.8f, 0.3f))));
            // The effect has twenty strips and a ribbon lives up to 1.65 s: launched faster, one takes a strip that
            // still lives, and a line joins the two.
            stage.TouchRoot.AddComponent<ChannelVisualEvents>().Configure("pointer", events, "Launch", "", 0.18f, "world", "",
                new ChannelRow("pressure"), null, new ChannelRow("", 0f, 1f, 0f, 1f), Solid(new Color(1f, 0.55f, 0.12f)));

            stage.Finish(effect, null,
                "Each kick and each strong accent launches a handful of ribbons. The bass stirs them, the kick swells and lights them, snares and hats light their tips, and between the hits they fade. The kind of section sets their hue.",
                "Press to launch an orange ribbon from that place; hold and drag to go on launching. Nobody there for ten seconds: a script presses.");
        }

        // ---- 3 --------------------------------------------------------------------------------------

        [MenuItem(Menu + "03 Swarm")]
        public static void BuildSwarm()
        {
            Stage stage = NewStage(SceneNames[2], 2, new Vector3(0f, 1.6f, -4.4f), new Vector3(0f, 1.467f, 0f));
            VisualsSamples.Sample sample = VisualsSamples.Swarm;
            VisualsSamples.Copy(sample);
            VisualsOpeners.Swarm(sample.MainPath);
            VisualEffect effect = Effect(sample, Vector3.zero);
            var centre = new GameObject("Sphere");
            centre.transform.position = new Vector3(0f, 1.4670707f, 0f);

            effect.gameObject.AddComponent<VisualControls>().Configure(effect,
                new VisualControl("attraction", "Attraction", VisualControlMode.TimesRest, 20f),
                new VisualControl("stick", "StickForce", VisualControlMode.TimesRest, 50f),
                new VisualControl("turbulence", "Turbulence", VisualControlMode.TimesRest, 4.54f),
                new VisualControl("flow", "TurbulencePhase", VisualControlMode.Rate, 0f),
                new VisualControl("radius", "Sphere_sphere_radius", VisualControlMode.TimesRest, 1f),
                new VisualControl("size", "Size", VisualControlMode.TimesRest, 1f),
                new VisualControl("glow", "Glow", VisualControlMode.TimesRest, 1f),
                new VisualControl("kick", "Kick", VisualControlMode.Absolute, 0f));
            var points = effect.gameObject.AddComponent<VisualPoints>();
            points.Configure(VisualPoints.MaterialCapacity, 0.25f, new[] { effect }, null);
            var slots = effect.gameObject.AddComponent<VisualControlSlots>();
            slots.Configure(null, null, points, centre.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire gather = graph.BeforeDrops("4 bars", "1 beat");
            SignalGraphKit.Wire loose = graph.Level("mix.loudness", -26f, -6f, 0f, 1f, 0.05f, 0.4f);
            SignalGraphKit.Wire tight = graph.Remap(gather, 0f, 1f, 1f, 4f);
            graph.Drive("visual.attraction", graph.Multiply(graph.Remap(loose, 0f, 1f, 2f, 0.5f), tight));
            graph.Drive("visual.stick", graph.Multiply(graph.Remap(loose, 0f, 1f, 1.6f, 0.25f), tight));
            graph.Drive("visual.turbulence", graph.Multiply(graph.Remap(loose, 0f, 1f, 0.25f, 2.2f), graph.Remap(gather, 0f, 1f, 1f, 0.3f)));
            graph.Drive("visual.flow", graph.Level("melody.loudness", -40f, -14f, 0f, 2.5f));
            graph.Drive("visual.radius", graph.Remap(gather, 0f, 1f, 1f, 0.45f));
            graph.Drive("visual.size", graph.Remap(graph.Hits("drums.hits", "snare, hat, cymbal", "10 ms", "200 ms", "velocity"), 0f, 1f, 1f, 1.7f));
            graph.Drive("visual.kick", graph.Times(graph.Kick("140 ms"), 70f));
            graph.Drive("visual.glow", graph.Lit(0.1f, (graph.Kick("260 ms"), 1.5f), (graph.Snare(), 1.1f), (graph.Hat(), 0.4f),
                (graph.Hits("melody.notes", "", "15 ms", "300 ms", "velocity"), 0.2f)));
            graph.Finish(stage.Target, slots);

            // The volume the finger touches, a little larger than the sphere the shards lie on.
            var zone = TouchVolume<SphereCollider>(stage, centre.transform.position);
            zone.radius = 1.05f;
            Finger(stage, centre.transform, zone, 1f, 9f,
                new ScriptedStroke(1, 0.5f, 4f, new Vector2(0.4f, 0.4f), new Vector2(0.55f, 0.6f), new Vector2(0.6f, 0.42f), new Vector2(0.42f, 0.55f)),
                new ScriptedStroke(1, 6f, 2f, new Vector2(0.5f, 0.5f)));
            stage.TouchRoot.AddComponent<ChannelVisualPoints>().Configure("touch", points, "position", "normal",
                null, null, new ChannelRow("", 0f, 1f, 0.65f, 0.65f));

            stage.Finish(effect, points,
                "Quiet music holds the shards tight on the sphere, loud music loosens them. A kick throws them outward and the sphere takes them back. Four bars before a drop they gather. The drums light them and make them larger; between the hits the swarm is dark.",
                "Press on the sphere: the shards part around the finger and close behind it. Nobody there for ten seconds: a script touches.");
        }

        // ---- 9 --------------------------------------------------------------------------------------

        [MenuItem(Menu + "09 Hex Tiles")]
        public static void BuildHexTiles()
        {
            Stage stage = NewStage(SceneNames[8], 2, new Vector3(0f, 6.2f, -7.4f), new Vector3(0f, 0f, -0.6f), ground: false, sun: 0.03f);
            RenderSettings.ambientLight = new Color(0.008f, 0.009f, 0.012f);
            VisualsSamples.Sample sample = VisualsSamples.HexTiles;
            VisualsSamples.Copy(sample);
            VisualsOpeners.HexTiles(sample.MainPath);
            Material material = MaterialAsset("HexTiles", AssetDatabase.LoadAssetAtPath<Shader>(sample.MainPath));

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Hex Tiles";
            floor.transform.localScale = new Vector3(1.4f, 1f, 1.4f);
            var tiles = floor.GetComponent<Renderer>();
            tiles.sharedMaterial = material;
            var ground = floor.GetComponent<Collider>();
            ground.sharedMaterial = Bouncy();

            var controls = new List<VisualControl>
            {
                new("scale", "_Scale", new Vector3(20f, 20f, 0f)),
                new("lineWidth", "_LineWidth", VisualControlMode.TimesRest, 0.05f),
                new("pointColour", "_PointColor", new Color(1f, 0.85f, 0.5f))
            };
            for (int band = 0; band < 24; band++) controls.Add(new VisualControl($"band{band}", "_Bands", VisualControlMode.Absolute, 0f, band));
            floor.AddComponent<VisualControls>().Configure(tiles, controls.ToArray());
            var points = floor.AddComponent<VisualPoints>();
            points.Configure(VisualPoints.MaterialCapacity, 1.6f, null, new[] { tiles });
            var slots = floor.AddComponent<VisualControlSlots>();
            slots.Configure(null, null, points, floor.transform, default, default, 0.3f);

            SignalGraphKit graph = stage.Graph();
            // Dark unless something is struck. Each drum lights its own part of the spectrum, the kick the low tiles, the
            // snare the middle and the hats the high ones, through an envelope; the spectrum says which of them, and
            // how brightly. A note of the melody lights the tiles of its pitch, dimly.
            SignalGraphKit.Wire struck = graph.Max(graph.Around(graph.Kick("200 ms"), 24, 0f, 0.4f),
                graph.Max(graph.Around(graph.Snare("150 ms"), 24, 0.5f, 0.25f), graph.Around(graph.Times(graph.Hat("70 ms"), 0.7f), 24, 1f, 0.35f)));
            SignalGraphKit.Wire note = graph.Around(graph.Hits("melody.notes", "", "15 ms", "350 ms", "velocity"), 24, graph.Level("melody.pitch", 45f, 85f, 0.2f, 1f), 0.12f);
            // Before the drums enter, an accent of any kind lights the tiles at the height the sound has then.
            SignalGraphKit.Wire accent = graph.Around(graph.Hits("director.accents", "", "10 ms", "300 ms", "strength"), 24, graph.Level("mix.brightness", 200f, 3000f, 0.1f, 0.9f), 0.15f);
            graph.Drive("visual.band{i}", graph.Add(graph.Multiply(graph.Pow(graph.Spectrum(24, 16f, 0.08f), 2.5f), graph.Times(struck, 1.8f)),
                graph.Max(graph.Times(note, 0.4f), graph.Times(accent, 0.3f))));
            for (int band = 0; band < 24; band++) graph.Route($"visual.band{band}", $"visual.band{band}");
            SignalGraphKit.Wire kicks = graph.Trigger("drums.hits", "kick", "velocity");
            SignalGraphKit.Wire accents = graph.Gain(graph.Trigger("director.accents", "", "strength", "level=3"), 0.6f);
            graph.Drive("points.pulse", graph.Merge(kicks, accents), ControlSignalKind.Event);
            graph.Drive("visual.lineWidth", graph.Level("bass.loudness", -28f, -7f, 1f, 3f));
            graph.Drive("visual.pointColour", graph.SectionColour(0.11f, 0.4f, 0.6f, 1.6f), ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            graph.Finish(stage.Target, slots);

            stage.Channel("collision", ChannelSchemas.CollisionName);
            floor.AddComponent<CollisionChannelSource>().Configure("collision", 0.02f);
            stage.TouchRoot.AddComponent<ChannelVisualPoints>().Configure("collision", points, "point", "normal",
                new ChannelRow("speed", 0.5f, 7f, 0.2f, 1f), null, new ChannelRow("", 0f, 1f, 0.2f, 0.2f), true);
            Balls(stage, 12, 0.35f, 1f).Configure(stage.Pointers(7f,
                new ScriptedStroke(1, 0.2f, 0.1f, new Vector2(0.5f, 0.45f)), new ScriptedStroke(1, 1.4f, 0.1f, new Vector2(0.72f, 0.5f)),
                new ScriptedStroke(1, 2.6f, 0.1f, new Vector2(0.55f, 0.65f)), new ScriptedStroke(1, 3.6f, 1.2f, new Vector2(0.45f, 0.3f), new Vector2(0.75f, 0.35f))),
                stage.Camera, 3f, 0.35f);

            stage.Finish(null, points,
                "Dark until something is struck. Each tile belongs to one of 24 bands of the spectrum: a kick lights the low ones (red), a snare the middle, a hat the high ones (blue), as strongly as the band sounds. A kick also sends a ring from the centre. Between hits, a note of the melody glimmers on the tiles of its pitch. The bass widens the lines.",
                "Press to drop a ball; hold to drop more. Each bounce lights its tile and sends a ring. Nobody there for ten seconds: a script drops them.");
        }

        // ---- the stage --------------------------------------------------------------------------------

        private sealed class Stage
        {
            private readonly string _name;
            private readonly int _first;
            private readonly Scene _scene;
            private readonly PlayableDirector _director;
            private readonly VisualsStage.Track[] _tracks;
            private StagePointers _pointers;
            public readonly Camera Camera;
            public readonly ControlSignalTarget Target;
            public readonly GameObject TouchRoot;

            public Stage(string name, int first, Scene scene, Camera camera)
            {
                _name = name;
                _first = first;
                _scene = scene;
                Camera = camera;
                Target = new GameObject("Signals").AddComponent<ControlSignalTarget>();
                _director = new GameObject("Music").AddComponent<PlayableDirector>();
                _director.playOnAwake = false;
                _director.extrapolationMode = DirectorWrapMode.Loop;
                // The audio clock keeps sound and signals in step.
                _director.timeUpdateMode = DirectorUpdateMode.DSPClock;
                AudioSource audio = _director.gameObject.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                _tracks = new VisualsStage.Track[Tracks.Length];
                for (int i = 0; i < Tracks.Length; i++)
                {
                    TimelineAsset timeline = TimelineOf(i);
                    _tracks[i] = new VisualsStage.Track { name = Tracks[i].name, timeline = timeline };
                    foreach (PlayableBinding output in timeline.outputs)
                        _director.SetGenericBinding(output.sourceObject, output.sourceObject is AudioTrack ? audio : Target);
                }
                _director.playableAsset = _tracks[first].timeline;
                TouchRoot = new GameObject("Touch");
            }

            public SignalGraphKit Graph() => new($"{EnsureFolder(Folder + "/Graphs")}/{_name}.controlgraph", Analysis(_first));

            /// <summary>The scene's hub, with one channel.</summary>
            public void Channel(string channel, string schema)
            {
                var hub = new GameObject("Channels").AddComponent<ControlChannelHub>();
                hub.Configure(ChannelClockMode.Game, true, new ChannelDeclaration(channel, schema, "", 16, 64));
            }

            /// <summary>The mouse, and after ten seconds without a press a script in a loop.</summary>
            public MonoBehaviour Pointers(float loop, params ScriptedStroke[] strokes)
            {
                var live = TouchRoot.AddComponent<InputSystemPointerProvider>();
                var script = TouchRoot.AddComponent<ScriptedPointerProvider>();
                script.Configure(strokes, loop, true, Camera, live, 10f);
                _pointers = TouchRoot.AddComponent<StagePointers>();
                _pointers.Configure(script);
                return _pointers;
            }

            public void Finish(VisualEffect effect, VisualPoints points, string music, string touch)
            {
                new GameObject("Stage").AddComponent<VisualsStage>().Configure(_name, music, touch, _tracks, _first, _director, Target, TouchRoot,
                    _pointers, effect, points);
                EditorSceneManager.SaveScene(_scene, $"{Folder}/{_name}.unity");
                AssetDatabase.SaveAssets();
            }
        }

        private static Stage NewStage(string name, int track, Vector3 eye, Vector3 at, bool ground = true, float sun = 0.8f)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new OperationCanceledException();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.transform.position = eye;
            camera.transform.LookAt(at);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.012f, 0.013f, 0.018f);
            camera.fieldOfView = 45f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 100f;
            camera.gameObject.AddComponent<AudioListener>();
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.03f, 0.032f, 0.04f);
            RenderSettings.reflectionIntensity = 0f;
            var light = new GameObject("Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            light.intensity = sun;
            light.shadows = LightShadows.Soft;
            if (ground)
            {
                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.name = "Ground";
                floor.transform.localScale = Vector3.one * 4f;
                Object.DestroyImmediate(floor.GetComponent<Collider>());
                floor.GetComponent<Renderer>().sharedMaterial = Lit("Ground", new Color(0.075f, 0.08f, 0.095f), 0.45f);
            }
            var volume = new GameObject("Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Bloom();
            return new Stage(name, track, scene, camera);
        }

        private static VisualEffect Effect(VisualsSamples.Sample sample, Vector3 at)
        {
            var effect = new GameObject(sample.Title).AddComponent<VisualEffect>();
            effect.transform.position = at;
            effect.visualEffectAsset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(sample.MainPath);
            return effect;
        }

        private static BoxCollider Pad(Stage stage, Vector3 at, Vector3 size)
        {
            var pad = new GameObject("Pad");
            pad.transform.SetParent(stage.TouchRoot.transform, false);
            pad.transform.position = at;
            var box = pad.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        /// <summary>
        /// A finger that lies on a sphere, or with a radius of 0 in the plane through the centre, and the volume it
        /// touches. The streams go to the scene's one channel, "touch".
        /// </summary>
        private static void Finger(Stage stage, Transform centre, Collider zone, float radius, float loop, params ScriptedStroke[] strokes)
        {
            zone.isTrigger = true;
            stage.Channel("touch", ChannelSchemas.TouchName);
            zone.gameObject.AddComponent<TouchSource>().Configure("touch", zone);
            GameObject finger = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            finger.name = "Finger";
            finger.transform.SetParent(stage.TouchRoot.transform, false);
            finger.transform.localScale = Vector3.one * 0.12f;
            finger.GetComponent<Renderer>().sharedMaterial = Lit("Finger", new Color(1f, 0.75f, 0.45f), 0.6f);
            finger.GetComponent<Collider>().isTrigger = true;
            finger.AddComponent<TouchActor>().Configure(finger.GetComponent<Collider>());
            finger.AddComponent<StageFinger>().Configure(stage.Pointers(loop, strokes), stage.Camera, centre, radius);
        }

        /// <summary>The object whose collider a finger touches, at a place.</summary>
        private static T TouchVolume<T>(Stage stage, Vector3 at) where T : Collider
        {
            var volume = new GameObject("Touch Volume");
            volume.transform.SetParent(stage.TouchRoot.transform, false);
            volume.transform.position = at;
            return volume.AddComponent<T>();
        }

        private static StageBalls Balls(Stage stage, int count, float size, float glow)
        {
            var balls = new GameObject("Balls");
            balls.transform.SetParent(stage.TouchRoot.transform, false);
            Material material = Lit("Ball", new Color(0.9f, 0.9f, 0.95f), 0.8f);
            material.EnableKeyword("_EMISSION");
            // Without this flag URP takes the keyword away again when it validates the material.
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
            material.SetColor("_EmissionColor", new Color(0.35f, 0.36f, 0.4f) * glow);
            for (int i = 0; i < count; i++)
            {
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = $"Ball {i}";
                ball.transform.SetParent(balls.transform, false);
                ball.transform.localScale = Vector3.one * size;
                ball.GetComponent<Renderer>().sharedMaterial = material;
                ball.GetComponent<Collider>().sharedMaterial = Bouncy();
                ball.AddComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                ball.SetActive(false);
            }
            return balls.AddComponent<StageBalls>();
        }

        private static Gradient Solid(Color colour)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(colour, 0f), new GradientColorKey(colour, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

        // ---- assets the scenes share --------------------------------------------------------------------

        public static Xas2Analysis Analysis(int track) =>
            AssetDatabase.LoadAssetAtPath<Xas2Analysis>($"{Music}{Tracks[track].file}.xas")
            ?? throw new InvalidOperationException($"{Music}{Tracks[track].file}.xas is not imported.");

        /// <summary>A track's Timeline: its audio, and its analysis where the sound it describes begins.</summary>
        public static TimelineAsset TimelineOf(int track)
        {
            string path = $"{EnsureFolder(Folder + "/Timelines")}/{Tracks[track].name}.playable";
            var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
            if (existing != null && existing.GetRootTracks().SelectMany(t => t.GetClips()).Any(c => c.asset is Xas2Clip && Math.Abs(c.start - AnalysisStart) < 1e-3))
                return existing;
            if (existing != null) AssetDatabase.DeleteAsset(path);
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, path);
            // At 60 frames a second a clip's start snaps to nothing coarser than what is written.
            timeline.editorSettings.frameRate = 60;
            var audio = AssetDatabase.LoadAssetAtPath<AudioClip>($"{Music}{Tracks[track].file}.mp3");
            TimelineClip sound = timeline.CreateTrack<AudioTrack>(null, "Audio").CreateClip(audio);
            sound.start = 0;
            sound.duration = audio.length;
            Xas2Analysis analysis = Analysis(track);
            TimelineClip signals = timeline.CreateTrack<Xas2Track>(null, "XAS 2").CreateClip<Xas2Clip>();
            ((Xas2Clip)signals.asset).Analysis = analysis;
            signals.displayName = analysis.name;
            signals.start = AnalysisStart;
            signals.duration = Math.Min(analysis.Duration, audio.length - AnalysisStart);
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssetIfDirty(timeline);
            return timeline;
        }

        private static string EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return path;
            string parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
            return path;
        }

        private static Material MaterialAsset(string name, Shader shader)
        {
            string path = $"{EnsureFolder(Folder + "/Materials")}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material Lit(string name, Color colour, float smoothness)
        {
            Material material = MaterialAsset(name, Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private static PhysicsMaterial Bouncy()
        {
            string path = $"{EnsureFolder(Folder + "/Materials")}/Bouncy.asset";
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                material = new PhysicsMaterial("Bouncy");
                AssetDatabase.CreateAsset(material, path);
            }
            material.bounciness = 0.78f;
            material.bounceCombine = PhysicsMaterialCombine.Maximum;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>The bloom and tone curve of the volume in Unity's own sample scene.</summary>
        private static VolumeProfile Bloom()
        {
            string path = $"{EnsureFolder(Folder + "/Materials")}/Stage.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            Bloom bloom = profile.Add<Bloom>();
            bloom.threshold.Override(2.5f);
            bloom.intensity.Override(0.6f);
            bloom.scatter.Override(0.7f);
            Tonemapping tone = profile.Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.ACES);
            foreach (VolumeComponent component in profile.components)
            {
                component.name = component.GetType().Name;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            return profile;
        }
    }
}
