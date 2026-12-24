using System.Linq;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Visuals.Channels;
using Sonosthesia.Visuals.Signals;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals.Demos.Editor
{
    /// <summary>
    /// Scenes 2 and 4 to 8: the other samples of the Visual Effect Graph. In each the light is an envelope of the
    /// drums over a dim floor, so that what lies between two hits is dark.
    /// </summary>
    public static partial class VisualsPhase1Builder
    {
        private static VisualEffect Opened(VisualsSamples.Sample sample, System.Action<string> open, Vector3 at)
        {
            VisualsSamples.Copy(sample);
            open(sample.MainPath);
            return Effect(sample, at);
        }

        private static VisualPoints PointsOf(VisualEffect effect, float fade)
        {
            var points = effect.gameObject.AddComponent<VisualPoints>();
            points.Configure(VisualPoints.MaterialCapacity, fade, new[] { effect }, null);
            return points;
        }

        // ---- 2 --------------------------------------------------------------------------------------

        [MenuItem(Menu + "02 Flowing Ribbons")]
        public static void BuildFlowingRibbons()
        {
            Stage stage = NewStage(SceneNames[1], 1, new Vector3(0f, 1.7f, -4.6f), new Vector3(0f, 1.45f, 0f));
            VisualEffect effect = Opened(VisualsSamples.FlowingRibbons, VisualsOpeners.FlowingRibbons, new Vector3(0f, 0.05f, 0f));
            effect.gameObject.AddComponent<VisualControls>().Configure(effect,
                new VisualControl("curl", "Curl", VisualControlMode.TimesRest, 0.15f),
                new VisualControl("flow", "CurlPhase", VisualControlMode.Rate, 0f),
                new VisualControl("width", "Width", VisualControlMode.TimesRest, 1f),
                new VisualControl("tint", "Tint", Color.white));
            VisualPoints points = PointsOf(effect, 0.35f);
            var slots = effect.gameObject.AddComponent<VisualControlSlots>();
            slots.Configure(null, null, points, effect.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("260 ms"), snare = graph.Snare("200 ms"), note = graph.Hits("melody.notes", "", "15 ms", "300 ms", "velocity");
            graph.Drive("visual.curl", graph.Add(graph.Level("melody.loudness", -40f, -12f, 0.3f, 1.8f, 0.05f, 0.4f), graph.Times(snare, 2.2f)));
            graph.Drive("visual.flow", graph.Level("mix.loudness", -26f, -6f, 0f, 1.2f));
            graph.Drive("visual.width", graph.Lit(0.3f, (kick, 2f), (note, 0.35f)));
            graph.Drive("visual.tint", graph.SectionColour(0.52f, 0.42f, 0.7f, graph.Lit(0.07f, (kick, 2.6f), (snare, 1.2f), (note, 0.4f))),
                ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            graph.Finish(stage.Target, slots);

            BoxCollider pad = Pad(stage, new Vector3(0f, 1.6f, 0f), new Vector3(8f, 5f, 0.02f));
            stage.Channel("pointer", ChannelSchemas.PointerName);
            stage.TouchRoot.AddComponent<PointerChannelSource>().ConfigureCollider("pointer", pad, stage.Camera, stage.Pointers(8f,
                new ScriptedStroke(1, 0.3f, 3.6f, new Vector2(0.38f, 0.35f), new Vector2(0.6f, 0.5f), new Vector2(0.4f, 0.65f), new Vector2(0.62f, 0.75f)),
                new ScriptedStroke(1, 5f, 1.6f, new Vector2(0.62f, 0.4f), new Vector2(0.36f, 0.55f))));
            stage.TouchRoot.AddComponent<ChannelVisualPoints>().Configure("pointer", points, "world", "", null, null, new ChannelRow("", 0f, 1f, 1.1f, 1.1f));

            stage.Finish(effect, points,
                "The ribbons are thin and nearly dark until a kick swells them with light. A snare shakes them, a note of the melody glimmers along them, and the melody's loudness carries them wider. The kind of section sets their hue.",
                "Press and hold: the ribbons lean towards the finger and wind around it. Nobody there for ten seconds: a script presses.");
        }

        // ---- 4 --------------------------------------------------------------------------------------

        [MenuItem(Menu + "04 Dissolving Lion")]
        public static void BuildDissolvingLion()
        {
            Stage stage = NewStage(SceneNames[3], 0, new Vector3(0f, 1.25f, -2.7f), new Vector3(0f, 0.85f, 0f), sun: 2.2f);
            VisualsSamples.Sample sample = VisualsSamples.DissolvingLion;
            VisualEffect effect = Opened(sample, VisualsOpeners.DissolvingLion, Vector3.zero);
            effect.gameObject.AddComponent<VisualControls>().Configure(effect,
                new VisualControl("ownSpawn", "OwnSpawn", VisualControlMode.Absolute, 1f),
                new VisualControl("hold", "Hold", VisualControlMode.Absolute, 0f),
                new VisualControl("plane", "Plane", VisualControlMode.Absolute, 0f),
                new VisualControl("knock", "Knock", VisualControlMode.Absolute, 0f),
                new VisualControl("wind", "Wind", VisualControlMode.TimesRest, 1f),
                new VisualControl("stir", "Stir", VisualControlMode.TimesRest, 1f),
                new VisualControl("glow", "Glow", VisualControlMode.TimesRest, 1f));
            var events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Restore", 4000f));
            VisualPoints points = PointsOf(effect, 0.3f);
            var slots = effect.gameObject.AddComponent<VisualControlSlots>();
            slots.Configure(null, events, points, effect.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("200 ms"), snare = graph.Snare(), drop = graph.Hits("structure.drops", "", "5 ms", "500 ms");
            graph.Drive("visual.ownSpawn", graph.Constant(0f));
            graph.Drive("visual.hold", graph.Constant(1f));
            // The plane takes the statue from one end during the bars before a drop; the drop blows the rest away.
            graph.Drive("visual.plane", graph.Times(graph.BeforeDrops("4 bars", "1 beat"), 0.75f));
            graph.Drive("visual.knock", graph.Lit(0f, (kick, 1.1f), (drop, 9f)));
            graph.Drive("visual.Restore", graph.Trigger("beat.beats", "", ""), ControlSignalKind.Event);
            graph.Drive("visual.wind", graph.Level("mix.loudness", -26f, -6f, 0.4f, 1.8f));
            graph.Drive("visual.stir", graph.Lit(0.6f, (snare, 3f)));
            graph.Drive("visual.glow", graph.Lit(0.1f, (kick, 1.5f), (snare, 0.7f), (graph.Hits("melody.notes", "", "15 ms", "300 ms", "velocity"), 0.2f)));
            graph.Finish(stage.Target, slots);

            var statue = new GameObject("Statue");
            statue.transform.SetParent(stage.TouchRoot.transform, false);
            statue.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 345.08f, 0f));
            statue.transform.localScale = Vector3.one * 0.7f;
            statue.AddComponent<MeshCollider>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{sample.Folder}/Lion.fbx");
            stage.Channel("collision", ChannelSchemas.CollisionName);
            statue.AddComponent<CollisionChannelSource>().Configure("collision", 0.02f);
            stage.TouchRoot.AddComponent<ChannelVisualPoints>().Configure("collision", points, "point", "normal",
                new ChannelRow("speed", 0.5f, 8f, 0.4f, 1f), null, new ChannelRow("", 0f, 1f, 0.45f, 0.45f), true);
            Balls(stage, 8, 0.16f, 1f).Configure(stage.Pointers(7f,
                new ScriptedStroke(1, 0.3f, 0.1f, new Vector2(0.45f, 0.5f)), new ScriptedStroke(1, 1.8f, 0.1f, new Vector2(0.55f, 0.65f)),
                new ScriptedStroke(1, 3.3f, 0.1f, new Vector2(0.5f, 0.4f)), new ScriptedStroke(1, 4.8f, 0.9f, new Vector2(0.42f, 0.6f), new Vector2(0.58f, 0.45f))),
                stage.Camera, 0f, 0.3f, 9f, 2.5f);

            stage.Finish(effect, points,
                "The statue stands in the dark and each kick lights it and knocks grains loose; the beats put grains back. During the four bars before a drop it dissolves from one end, and the drop blows away what is left. Snares stir the dust.",
                "Press to throw a ball at the statue; hold to throw more. Where one strikes, a piece breaks off. Nobody there for ten seconds: a script throws.");
        }

        // ---- 5 --------------------------------------------------------------------------------------

        [MenuItem(Menu + "05 Mushrooms")]
        public static void BuildMushrooms()
        {
            Stage stage = NewStage(SceneNames[4], 0, new Vector3(0f, 1.9f, -4.2f), new Vector3(0f, 0.7f, 0f), sun: 1.3f);
            VisualEffect effect = Opened(VisualsSamples.Mushrooms, VisualsOpeners.Mushrooms, Vector3.zero);
            effect.gameObject.AddComponent<VisualControls>().Configure(effect,
                new VisualControl("ownSpawn", "OwnSpawn", VisualControlMode.Absolute, 1f),
                new VisualControl("rise", "Rise", VisualControlMode.TimesRest, 1f),
                new VisualControl("capSize", "CapSize", VisualControlMode.TimesRest, 1f),
                new VisualControl("spores", "Spores", VisualControlMode.Absolute, 0f),
                new VisualControl("glow", "Glow", VisualControlMode.TimesRest, 1f));
            var events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Grow", 2f));
            var slots = effect.gameObject.AddComponent<VisualControlSlots>();
            slots.Configure(null, events, null, effect.transform, new Vector3(1.5f, 0f, 0.8f));

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("260 ms"), snare = graph.Snare();
            graph.Drive("visual.ownSpawn", graph.Constant(0f));
            graph.Drive("visual.Grow", graph.Struck(0.7f, "level=2"), ControlSignalKind.Event);
            graph.Drive("visual.rise", graph.Level("mix.loudness", -26f, -6f, 0.5f, 1.6f));
            graph.Drive("visual.capSize", graph.Add(graph.Level("bass.loudness", -28f, -7f, 0.6f, 1f), graph.Times(kick, 0.7f)));
            graph.Drive("visual.spores", graph.Clamped(graph.Remap(snare, 0.35f, 1f, 0f, 1f), 0f, 1f));
            graph.Drive("visual.glow", graph.Lit(0.12f, (kick, 1.7f), (snare, 0.6f), (graph.Hat(), 0.25f)));
            graph.Finish(stage.Target, slots);

            BoxCollider pad = Pad(stage, new Vector3(0f, -0.01f, 0f), new Vector3(12f, 0.02f, 12f));
            stage.Channel("pointer", ChannelSchemas.PointerName);
            stage.TouchRoot.AddComponent<PointerChannelSource>().ConfigureCollider("pointer", pad, stage.Camera, stage.Pointers(8f,
                new ScriptedStroke(1, 0.2f, 0.1f, new Vector2(0.4f, 0.3f)), new ScriptedStroke(1, 1.2f, 0.1f, new Vector2(0.62f, 0.28f)),
                new ScriptedStroke(1, 2.4f, 2.2f, new Vector2(0.3f, 0.25f), new Vector2(0.5f, 0.2f), new Vector2(0.7f, 0.3f))));
            stage.TouchRoot.AddComponent<ChannelVisualEvents>().Configure("pointer", events, "Grow", "", 0.25f);

            stage.Finish(effect, null,
                "Each kick plants two mushrooms, and lights and swells every cap. Snares make them give off their spores. The bass makes the caps larger, the loudness makes them rise.",
                "Press on the ground to plant mushrooms there; hold and drag to plant a row. Nobody there for ten seconds: a script plants.");
        }

        // ---- 6 --------------------------------------------------------------------------------------

        [MenuItem(Menu + "06 Roses")]
        public static void BuildRoses()
        {
            Stage stage = NewStage(SceneNames[5], 0, new Vector3(0f, 1.45f, -2.4f), new Vector3(0f, 1.12f, 0f), sun: 0.6f);
            VisualsSamples.Sample sample = VisualsSamples.Roses;
            VisualEffect effect = Opened(sample, VisualsOpeners.Roses, Vector3.zero);
            // Unity draws the vase and the stems beside the effect.
            var vase = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{sample.Folder}/ST_Vase.fbx"));
            foreach (Renderer part in vase.GetComponentsInChildren<Renderer>())
            {
                string shader = part.GetComponent<MeshFilter>().sharedMesh.name.Contains("Stem") ? "SG_Stems" : "SG_Vase";
                part.sharedMaterial = MaterialAsset(shader[3..], AssetDatabase.LoadAssetAtPath<Shader>($"{sample.Folder}/{shader}.shadergraph"));
            }
            effect.gameObject.AddComponent<VisualControls>().Configure(effect,
                new VisualControl("ownSpawn", "OwnSpawn", VisualControlMode.Absolute, 1f),
                new VisualControl("hold", "Hold", VisualControlMode.Absolute, 0f),
                new VisualControl("pace", "Pace", VisualControlMode.TimesRest, 1f),
                new VisualControl("shed", "Shed", VisualControlMode.Absolute, 0f),
                new VisualControl("wind", "Wind", VisualControlMode.TimesRest, 0.5f),
                new VisualControl("glow", "Glow", VisualControlMode.TimesRest, 1f));
            var events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Bloom", 9f));
            VisualPoints points = PointsOf(effect, 0.2f);
            var slots = effect.gameObject.AddComponent<VisualControlSlots>();
            slots.Configure(null, events, points, effect.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("240 ms"), snare = graph.Snare(), drop = graph.Hits("structure.drops", "", "5 ms", "500 ms");
            graph.Drive("visual.ownSpawn", graph.Constant(0f));
            graph.Drive("visual.hold", graph.Constant(1f));
            graph.Drive("visual.pace", graph.Level("mix.loudness", -26f, -6f, 3f, 7f));
            graph.Drive("visual.Bloom", graph.Trigger("beat.beats", "", ""), ControlSignalKind.Event);
            graph.Drive("visual.shed", graph.Lit(0f, (kick, 1.4f), (drop, 9f)));
            graph.Drive("visual.wind", graph.Lit(0.3f, (snare, 3f)));
            graph.Drive("visual.glow", graph.Lit(0.25f, (kick, 9f), (snare, 5f), (graph.Hits("melody.notes", "", "15 ms", "300 ms", "velocity"), 1.5f)));
            graph.Finish(stage.Target, slots);

            var centre = new GameObject("Blossoms");
            centre.transform.position = new Vector3(0f, 1.1f, 0f);
            var zone = TouchVolume<BoxCollider>(stage, centre.transform.position);
            zone.size = new Vector3(2.4f, 1.8f, 1.2f);
            Finger(stage, centre.transform, zone, 0f, 8f,
                new ScriptedStroke(1, 0.4f, 1.2f, new Vector2(0.35f, 0.6f), new Vector2(0.65f, 0.7f)),
                new ScriptedStroke(1, 2.8f, 1f, new Vector2(0.65f, 0.55f), new Vector2(0.4f, 0.75f)),
                new ScriptedStroke(1, 5f, 1.4f, new Vector2(0.45f, 0.8f), new Vector2(0.55f, 0.5f)));
            stage.TouchRoot.AddComponent<ChannelVisualPoints>().Configure("touch", points, "position", "velocity",
                null, null, new ChannelRow("", 0f, 1f, 0.28f, 0.28f));

            stage.Finish(effect, points,
                "Every beat opens petals on the three stems and every kick lights them and shakes some loose; the snare stirs those that fall. A drop strips the flowers bare, and they open again.",
                "Drag the finger through the flowers: the petals it touches are torn off and thrown its way. Nobody there for ten seconds: a script touches.");
        }

        // ---- 7 --------------------------------------------------------------------------------------

        /// <summary>Seconds a dart is in the air: the music throws it that long before the hit it lands on.</summary>
        public const float DartFlight = 0.3f;

        [MenuItem(Menu + "07 Darts")]
        public static void BuildDarts()
        {
            // The effect throws from in front of the board, at +z, so the camera is there too.
            Stage stage = NewStage(SceneNames[6], 1, new Vector3(0.8f, 1.7f, 2.5f), new Vector3(0f, 1.62f, 0f), sun: 0f);
            VisualsSamples.Sample sample = VisualsSamples.Darts;
            VisualEffect effect = Opened(sample, VisualsOpeners.Darts, new Vector3(0f, 1.6f, 0f));
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.transform.position = new Vector3(0.6f, 3.4f, 2.4f);
            lamp.transform.LookAt(effect.transform);
            lamp.spotAngle = 45f;
            lamp.range = 8f;
            lamp.intensity = 9f;
            var board = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{sample.Folder}/ST_DartBoard.fbx"));
            board.transform.SetPositionAndRotation(effect.transform.position, new Quaternion(-1f, 0f, 0f, 0f));
            VisualsOpeners.DartBoard($"{sample.Folder}/SG_DartBoard.shadergraph");
            Material wood = MaterialAsset("DartBoard", AssetDatabase.LoadAssetAtPath<Shader>($"{sample.Folder}/SG_DartBoard.shadergraph"));
            // The model has several parts, each a renderer with controls of its own.
            VisualControlSlots[] faces = board.GetComponentsInChildren<MeshRenderer>().Select(part =>
            {
                part.sharedMaterial = wood;
                part.gameObject.AddComponent<VisualControls>().Configure(part, new VisualControl("glow", "_Glow", VisualControlMode.TimesRest, 1f));
                var lit = part.gameObject.AddComponent<VisualControlSlots>();
                lit.Configure(null);
                return lit;
            }).ToArray();
            effect.gameObject.AddComponent<VisualControls>().Configure(effect,
                new VisualControl("ownSpawn", "OwnSpawn", VisualControlMode.Absolute, 1f),
                new VisualControl("shake", "Shake", VisualControlMode.TimesRest, 1f),
                new VisualControl("scoreGlow", "ScoreGlow", VisualControlMode.TimesRest, 1f),
                new VisualControl("glow", "Glow", VisualControlMode.TimesRest, 1f));
            var events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Throw", 1f));
            var slots = effect.gameObject.AddComponent<VisualControlSlots>();
            slots.Configure(null, events, null, effect.transform, new Vector3(0.62f, 0.62f, 0f));
            slots.Aim = 0.85f;

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("200 ms"), snare = graph.Snare();
            graph.Drive("visual.ownSpawn", graph.Constant(0f));
            graph.Drive("visual.Throw", graph.Struck(0.8f, "level=2", "kick, snare, tom", "300 ms"), ControlSignalKind.Event);
            graph.Drive("visual.Throw.color", graph.SectionColour(0.02f, 0.6f, 0.9f, 0.8f), ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            graph.Drive("visual.shake", graph.Level("bass.loudness", -28f, -7f, 0.4f, 3f));
            graph.Drive("visual.scoreGlow", graph.Lit(0.08f, (snare, 3.5f), (kick, 1.6f)));
            graph.Drive("visual.glow", graph.Lit(0.5f, (kick, 2.5f), (snare, 2.5f)));
            graph.DriveOn(faces[0], "board.glow", "visual.glow", graph.Lit(0.12f, (kick, 2.2f), (snare, 1.6f), (graph.Hat(), 0.35f)));
            foreach (VisualControlSlots part in faces.Skip(1)) graph.Route("board.glow", "visual.glow", part);
            graph.Finish(stage.Target, slots);

            BoxCollider pad = Pad(stage, effect.transform.position + new Vector3(0f, 0f, 0.12f), new Vector3(3f, 3f, 0.02f));
            stage.Channel("pointer", ChannelSchemas.PointerName);
            stage.TouchRoot.AddComponent<PointerChannelSource>().ConfigureCollider("pointer", pad, stage.Camera, stage.Pointers(8f,
                new ScriptedStroke(1, 0.3f, 0.1f, new Vector2(0.45f, 0.6f)), new ScriptedStroke(1, 1.3f, 0.1f, new Vector2(0.55f, 0.45f)),
                new ScriptedStroke(1, 2.3f, 0.1f, new Vector2(0.5f, 0.5f)), new ScriptedStroke(1, 3.6f, 1.6f, new Vector2(0.42f, 0.4f), new Vector2(0.58f, 0.62f))));
            stage.TouchRoot.AddComponent<ChannelVisualEvents>().Configure("pointer", events, "Throw", "", 0.3f, "world", "",
                new ChannelRow("pressure"), null, new ChannelRow("", 0f, 1f, 0f, 1f), Solid(new Color(1f, 0.55f, 0.12f)));

            stage.Finish(effect, null,
                "A dart leaves 0.3 s before each kick and snare and strikes the board on it: the analysis knows them in advance. The harder the hit, the nearer the centre. The hits light the board, the score and the darts; the bass sets how long they shake.",
                "Press on the board to throw an orange dart at that place; hold to go on throwing. Nobody there for ten seconds: a script throws.");
        }

        // ---- 8 --------------------------------------------------------------------------------------

        [MenuItem(Menu + "08 Hologram")]
        public static void BuildHologram()
        {
            Stage stage = NewStage(SceneNames[7], 2, new Vector3(0f, 1.6f, -4.7f), new Vector3(0f, 1.2f, 0f), sun: 0.25f);
            VisualEffect effect = Opened(VisualsSamples.Hologram, VisualsOpeners.Hologram, Vector3.zero);
            effect.gameObject.AddComponent<VisualControls>().Configure(effect,
                new VisualControl("ownTime", "OwnTime", VisualControlMode.Absolute, 1f),
                new VisualControl("phase", "Phase", VisualControlMode.Absolute, 0f),
                new VisualControl("ownSpawn", "OwnSpawn", VisualControlMode.Absolute, 1f),
                new VisualControl("hold", "Hold", VisualControlMode.Absolute, 0f),
                new VisualControl("tear", "Tear", VisualControlMode.Absolute, 0f),
                new VisualControl("tearStep", "TearStep", VisualControlMode.Absolute, 0f),
                new VisualControl("spin", "Spin", VisualControlMode.Absolute, 0f),
                new VisualControl("glow", "Glow", VisualControlMode.TimesRest, 1f));
            var events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Lightning", 6f));
            VisualPoints points = PointsOf(effect, 0.5f);
            var slots = effect.gameObject.AddComponent<VisualControlSlots>();
            slots.Configure(null, events, points, effect.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("160 ms"), snare = graph.Snare("160 ms");
            graph.Drive("visual.ownTime", graph.Constant(0f));
            graph.Drive("visual.ownSpawn", graph.Constant(0f));
            graph.Drive("visual.hold", graph.Constant(1f));
            // The flicker takes a step on each quarter of a beat instead of running with the clock.
            SignalGraphKit.Wire step = graph.Floor(graph.Times(graph.Position("Beat Position"), 4f));
            graph.Drive("visual.phase", graph.Times(step, 0.27f));
            graph.Drive("visual.tearStep", step);
            graph.Drive("visual.tear", graph.Lit(0f, (kick, 0.22f), (graph.BeforeDrops("2 bars", "50 ms"), 0.12f)));
            graph.Drive("visual.spin", graph.Lit(0f, (snare, 500f)));
            graph.Drive("visual.glow", graph.Lit(0.12f, (kick, 1.6f), (snare, 1.2f), (graph.Hat(), 0.5f), (graph.Hits("melody.notes", "", "15 ms", "200 ms", "velocity"), 0.25f)));
            graph.Drive("visual.Lightning", graph.Struck(0.7f, "level=3", "snare, tom"), ControlSignalKind.Event);
            graph.Finish(stage.Target, slots);

            BoxCollider pad = Pad(stage, new Vector3(0f, 1f, 0f), new Vector3(5f, 3f, 0.02f));
            stage.Channel("pointer", ChannelSchemas.PointerName);
            stage.TouchRoot.AddComponent<PointerChannelSource>().ConfigureCollider("pointer", pad, stage.Camera, stage.Pointers(8f,
                new ScriptedStroke(1, 0.3f, 2.8f, new Vector2(0.42f, 0.4f), new Vector2(0.58f, 0.5f), new Vector2(0.45f, 0.6f)),
                new ScriptedStroke(1, 4.2f, 0.2f, new Vector2(0.5f, 0.45f)), new ScriptedStroke(1, 5.4f, 0.2f, new Vector2(0.55f, 0.55f))));
            stage.TouchRoot.AddComponent<ChannelVisualPoints>().Configure("pointer", points, "world", "", null, null, new ChannelRow("", 0f, 1f, 0.55f, 0.55f));

            stage.Finish(effect, points,
                "The hologram is dim between hits. A kick lights it and tears it into slices, a snare strikes it with lightning and spins the cube, and its flicker takes one step on each quarter of a beat. Two bars before a drop it begins to come apart.",
                "Press on the hologram: it tears around the finger, and closes when you let go. Nobody there for ten seconds: a script presses.");
        }
    }
}
