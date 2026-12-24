using System;
using System.Linq;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Visuals.Channels;
using Sonosthesia.Visuals.Signals;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Visuals.Demos.Editor
{
    /// <summary>
    /// Scenes 10 to 15: the samples of Shader Graph, on objects in a dark room. What Unity's graph shows is there in a
    /// dim light; the envelopes of the drums and the notes add light of its own.
    /// </summary>
    public static partial class VisualsPhase1Builder
    {
        private static Material SurfaceMaterial(VisualsSamples.Sample sample, Action<string> open)
        {
            VisualsSamples.Copy(sample);
            open(sample.MainPath);
            return MaterialAsset(sample.Name, AssetDatabase.LoadAssetAtPath<Shader>(sample.MainPath));
        }

        /// <summary>A mesh of a model file, or one of Unity's primitives, with a material.</summary>
        private static MeshRenderer Surface(string name, Material material, Mesh mesh, Vector3 at, Quaternion turned, Vector3 scale)
        {
            var made = new GameObject(name);
            made.transform.SetPositionAndRotation(at, turned);
            made.transform.localScale = scale;
            made.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = made.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        private static Mesh Primitive(PrimitiveType type)
        {
            GameObject made = GameObject.CreatePrimitive(type);
            Mesh mesh = made.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(made);
            return mesh;
        }

        private static Mesh MeshOf(VisualsSamples.Sample sample, string file) => AssetDatabase.LoadAllAssetsAtPath($"{sample.Folder}/{file}").OfType<Mesh>().First();

        private static VisualPoints PointsOf(Renderer renderer, float fade)
        {
            var points = renderer.gameObject.AddComponent<VisualPoints>();
            points.Configure(VisualPoints.MaterialCapacity, fade, null, new[] { renderer });
            return points;
        }

        private static VisualControlSlots SlotsOf(Component on, VisualPoints points, Transform place, float pulse = 0.1f)
        {
            var slots = on.gameObject.AddComponent<VisualControlSlots>();
            slots.Configure(null, null, points, place, default, default, pulse);
            return slots;
        }

        private static VisualControl Times(string name, string property, float rest) => new(name, property, VisualControlMode.TimesRest, rest);
        private static VisualControl Is(string name, string property, float rest) => new(name, property, VisualControlMode.Absolute, rest);

        private static void Pointer(Stage stage, Collider pad, float loop, params ScriptedStroke[] strokes)
        {
            stage.Channel("pointer", ChannelSchemas.PointerName);
            stage.TouchRoot.AddComponent<PointerChannelSource>().ConfigureCollider("pointer", pad, stage.Camera, stage.Pointers(loop, strokes));
        }

        private static void PointerPoints(Stage stage, VisualPoints points, float radius) =>
            stage.TouchRoot.AddComponent<ChannelVisualPoints>().Configure("pointer", points, "world", "", null, null, new ChannelRow("", 0f, 1f, radius, radius));

        // ---- 10 -------------------------------------------------------------------------------------

        [MenuItem(Menu + "10 Ocean")]
        public static void BuildOcean()
        {
            Stage stage = NewStage(SceneNames[9], 1, new Vector3(0f, 1.9f, -4.4f), new Vector3(0f, 0f, 0.1f), ground: false, sun: 0.05f);
            VisualsSamples.Sample sample = VisualsSamples.Ocean;
            Material material = SurfaceMaterial(sample, VisualsOpeners.Ocean);
            MeshRenderer sea = Surface("Ocean", material, MeshOf(sample, "waterPlane2x2.fbx"), Vector3.zero, Quaternion.identity, new Vector3(3f, 1f, 3f));
            sea.gameObject.AddComponent<VisualControls>().Configure(sea,
                Times("height", "_Height", 1f), Times("sharpness", "_Sharpness", 1f), new VisualControl("flow", "_Phase", VisualControlMode.Rate, 0f),
                Is("glow", "_Glow", 0f), new VisualControl("tint", "_Tint", new Color(0.25f, 0.7f, 1f)));
            VisualPoints points = PointsOf(sea, 3f);
            VisualControlSlots slots = SlotsOf(sea, points, sea.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("320 ms"), snare = graph.Snare("220 ms"), note = graph.Hits("melody.notes", "", "15 ms", "350 ms", "velocity");
            graph.Drive("visual.height", graph.Add(graph.Level("bass.loudness", -28f, -7f, 0.25f, 1.4f, 0.05f, 0.3f), graph.Times(kick, 1.8f)));
            graph.Drive("visual.sharpness", graph.Lit(0.25f, (snare, 0.75f)));
            graph.Drive("visual.flow", graph.Level("mix.loudness", -26f, -6f, 0f, 1.2f));
            graph.Drive("visual.glow", graph.Lit(0.01f, (kick, 0.8f), (snare, 0.6f), (note, 0.2f)));
            graph.Drive("visual.tint", graph.SectionColour(0.5f, 0.35f, 0.85f, 1f), ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            graph.Drive("points.pulse", graph.Struck(0.6f), ControlSignalKind.Event);
            graph.Finish(stage.Target, slots);

            stage.Channel("collision", ChannelSchemas.CollisionName);
            var bed = sea.gameObject.AddComponent<BoxCollider>();
            bed.center = new Vector3(0f, -0.25f, 0f);
            bed.size = new Vector3(2f, 0.5f, 2f);
            sea.gameObject.AddComponent<CollisionChannelSource>().Configure("collision", 0.02f);
            stage.TouchRoot.AddComponent<ChannelVisualPoints>().Configure("collision", points, "point", "normal",
                new ChannelRow("speed", 0.5f, 7f, 0.5f, 1.6f), null, new ChannelRow("", 0f, 1f, 0.2f, 0.2f), true);
            StageBalls balls = Balls(stage, 10, 0.22f, 1f);
            balls.Configure(stage.Pointers(7f,
                new ScriptedStroke(1, 0.2f, 0.1f, new Vector2(0.45f, 0.45f)), new ScriptedStroke(1, 1.8f, 0.1f, new Vector2(0.62f, 0.38f)),
                new ScriptedStroke(1, 3.4f, 1.4f, new Vector2(0.35f, 0.35f), new Vector2(0.65f, 0.5f))), stage.Camera, 2.2f, 0.45f);
            balls.Sinks = true;

            stage.Finish(null, points,
                "A dark sea, nearly still. Each kick heaves the waves, lights their crests and sends a ring from the middle; a snare sharpens them. The bass sets how high they stay, the loudness how fast they run.",
                "Press on the water to drop a ball into it; hold to drop more. Each sends rings of waves and light. Nobody there for ten seconds: a script drops them.");
        }

        // ---- 11 -------------------------------------------------------------------------------------

        [MenuItem(Menu + "11 Flag")]
        public static void BuildFlag()
        {
            Stage stage = NewStage(SceneNames[10], 1, new Vector3(0f, 1.7f, -3.2f), new Vector3(0f, 1.4f, 0f), sun: 0.3f);
            VisualsSamples.Sample sample = VisualsSamples.Flag;
            Material material = SurfaceMaterial(sample, VisualsOpeners.Flag);
            // Its lit side is turned to the camera, so a finger presses the other way. The proportions Unity's scene gives it.
            MeshRenderer flag = Surface("Flag", material, MeshOf(sample, "flag.fbx"), new Vector3(0f, 1.4f, 0f), Quaternion.Euler(0f, 180f, 0f), new Vector3(1f, 0.575f, 0.575f) * 2.4f);
            material.SetFloat("_Press", -0.12f);
            Centre(flag, new Vector3(0f, 1.4f, 0f));
            flag.gameObject.AddComponent<VisualControls>().Configure(flag,
                Is("ownMotion", "_OwnMotion", 1f), Is("phase", "_Phase", 0f), Times("scale", "_Wind_Scale", 0.3f), Times("length", "_Wave_Length", 8f),
                Is("glow", "_Glow", 0f), new VisualControl("tint", "_Tint", Color.white));
            VisualPoints points = PointsOf(flag, 0.5f);
            VisualControlSlots slots = SlotsOf(flag, points, flag.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("300 ms"), snare = graph.Snare("160 ms"), note = graph.Hits("melody.notes", "", "15 ms", "300 ms", "velocity");
            graph.Drive("visual.ownMotion", graph.Constant(0f));
            // One wave of the cloth per beat: 2π for each.
            graph.Drive("visual.phase", graph.Times(graph.Position("Beat Position"), 2f * Mathf.PI));
            graph.Drive("visual.scale", graph.Add(graph.Level("mix.loudness", -26f, -6f, 0.15f, 0.8f, 0.05f, 0.3f), graph.Times(kick, 1.1f)));
            graph.Drive("visual.length", graph.Lit(0.8f, (snare, 0.9f)));
            graph.Drive("visual.glow", graph.Lit(0.02f, (kick, 1.5f), (snare, 0.9f), (note, 0.25f)));
            graph.Drive("visual.tint", graph.SectionColour(0.2f, 0.4f, 0.8f, 1f), ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            graph.Finish(stage.Target, slots);

            Pointer(stage, Pad(stage, new Vector3(0f, 1.4f, -0.05f), new Vector3(6f, 4f, 0.02f)), 7f,
                new ScriptedStroke(1, 0.4f, 3f, new Vector2(0.4f, 0.45f), new Vector2(0.62f, 0.55f), new Vector2(0.5f, 0.4f)), new ScriptedStroke(1, 4.6f, 1.2f, new Vector2(0.6f, 0.5f)));
            PointerPoints(stage, points, 0.45f);

            stage.Finish(null, points,
                "One wave runs along the cloth on each beat. A kick throws the flag out and lights it, a snare cracks it into shorter waves, and between them it hangs in the dark. The loudness sets how much wind there is.",
                "Press on the flag: the cloth lies still under the finger and glows there. Nobody there for ten seconds: a script presses.");
        }

        // Models have their origin where their maker left it: the middle of what is drawn goes to a place.
        private static void Centre(Renderer drawn, Vector3 at) => drawn.transform.position += at - drawn.bounds.center;

        // ---- 12 -------------------------------------------------------------------------------------

        [MenuItem(Menu + "12 Grass")]
        public static void BuildGrass()
        {
            Stage stage = NewStage(SceneNames[11], 2, new Vector3(0f, 2.7f, -4.4f), new Vector3(0f, 0.25f, 0f), sun: 0.25f);
            VisualsSamples.Sample sample = VisualsSamples.Grass;
            Material material = SurfaceMaterial(sample, VisualsOpeners.Grass);
            material.enableInstancing = true;
            MeshRenderer blade = Surface("Grass", material, MeshOf(sample, "grass_bladeNoLOD10.fbx"), Vector3.zero, Quaternion.identity, Vector3.one * 2f);
            blade.gameObject.AddComponent<StageField>().Configure(new Vector2(3.6f, 2.2f), 0.085f, new Vector2(0.7f, 1.25f));
            blade.gameObject.AddComponent<VisualControls>().Configure(blade,
                Times("bend", "_BendAmount", 0.2f), Is("sway", "_Sway", 0f), Is("phase", "_Phase", 0f), Is("gust", "_Gust", 0f), Is("ringGlow", "_RingGlow", 0f),
                Is("glow", "_Glow", 0f), new VisualControl("tint", "_Tint", new Color(0.45f, 1f, 0.4f)));
            VisualPoints points = PointsOf(blade, 1.2f);
            VisualControlSlots slots = SlotsOf(blade, points, blade.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire snare = graph.Snare("200 ms"), note = graph.Hits("melody.notes", "", "15 ms", "300 ms", "velocity");
            graph.Drive("visual.bend", graph.Level("mix.loudness", -26f, -6f, 0.4f, 1.5f, 0.1f, 0.5f));
            graph.Drive("visual.sway", graph.Lit(0.03f, (snare, 0.35f), (graph.Level("bass.loudness", -28f, -7f, 0f, 1f), 0.12f)));
            graph.Drive("visual.phase", graph.Times(graph.Position("Beat Position"), Mathf.PI));
            graph.Drive("visual.gust", graph.Level("mix.loudness", -26f, -6f, 0.5f, 1f));
            graph.Drive("visual.ringGlow", graph.Level("mix.loudness", -26f, -6f, 0.6f, 1.4f));
            graph.Drive("visual.glow", graph.Lit(0.015f, (snare, 0.9f), (note, 0.2f)));
            graph.Drive("visual.tint", graph.SectionColour(0.3f, 0.3f, 0.8f, 1f), ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            graph.Drive("points.pulse", graph.Struck(0.6f, "level=2"), ControlSignalKind.Event);
            graph.Finish(stage.Target, slots);

            Pointer(stage, Pad(stage, new Vector3(0f, 0.1f, 0f), new Vector3(9f, 0.02f, 6f)), 7f,
                new ScriptedStroke(1, 0.4f, 3.4f, new Vector2(0.3f, 0.4f), new Vector2(0.55f, 0.3f), new Vector2(0.7f, 0.45f)), new ScriptedStroke(1, 4.8f, 1.2f, new Vector2(0.5f, 0.4f)));
            PointerPoints(stage, points, 0.9f);

            stage.Finish(null, points,
                "A field in the dark. Each kick sends a gust from the middle: a ring that lies the blades down and lights their tips as it passes. A snare shakes the whole field with light, and a note glimmers on it.",
                "Press on the field and drag: the blades part around the finger and rise again. Nobody there for ten seconds: a script presses.");
        }

        // ---- 13 -------------------------------------------------------------------------------------

        [MenuItem(Menu + "13 Shapes")]
        public static void BuildShapes()
        {
            Stage stage = NewStage(SceneNames[12], 1, new Vector3(0f, 1.5f, -4f), new Vector3(0f, 1.5f, 0f), ground: false, sun: 0.03f);
            VisualsSamples.Sample sample = VisualsSamples.Shapes;
            VisualsSamples.Copy(sample);
            VisualsOpeners.Shapes(sample.MainPath);
            // The kick in the middle, the snare and the hats beside it, the bass and the melody outside.
            (string name, string keyword, float x)[] shapes =
            {
                ("Ellipse", "_SHAPE_ELLIPSE", 0f), ("Polygon", "_SHAPE_POLYGON", -1.15f), ("Rectangle", "_SHAPE_RECTANGLE", 1.15f),
                ("Rounded Polygon", "_SHAPE_ROUNDED_POLYGON", -2.3f), ("Rounded Rectangle", "_SHAPE_ROUNDED_RECTANGLE", 2.3f)
            };
            var points = new VisualPoints[shapes.Length];
            var slots = new VisualControlSlots[shapes.Length];
            var all = new Renderer[shapes.Length];
            for (int i = 0; i < shapes.Length; i++)
            {
                Material material = MaterialAsset($"Shape {shapes[i].name}", AssetDatabase.LoadAssetAtPath<Shader>(sample.MainPath));
                foreach (string keyword in material.shaderKeywords) material.DisableKeyword(keyword);
                material.EnableKeyword(shapes[i].keyword);
                material.SetFloat("_SHAPE", i);
                MeshRenderer shape = Surface(shapes[i].name, material, Primitive(PrimitiveType.Quad), new Vector3(shapes[i].x, 1.5f, 0f), Quaternion.identity, Vector3.one * (i == 0 ? 1.5f : 1.1f));
                all[i] = shape;
                shape.gameObject.AddComponent<VisualControls>().Configure(shape,
                    Times("size", "_Size", 1f), Is("glow", "_Glow", 0f), Times("sides", "_Sides", 6f), Times("roundness", "_Roundness", 0.3f), Times("radius", "_Radius", 0.1f),
                    new VisualControl("tint", "_Tint", Color.white));
                slots[i] = SlotsOf(shape, null, shape.transform);
            }
            var touched = new GameObject("Points").AddComponent<VisualPoints>();
            touched.Configure(VisualPoints.MaterialCapacity, 0.4f, null, all);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("260 ms"), snare = graph.Snare("180 ms"), hat = graph.Hat("120 ms");
            SignalGraphKit.Wire bass = graph.Hits("bass.notes", "", "15 ms", "350 ms", "velocity"), note = graph.Hits("melody.notes", "", "15 ms", "300 ms", "velocity");
            SignalGraphKit.Wire[] voices = { kick, snare, hat, bass, note };
            float[] hues = { 0.02f, 0.12f, 0.5f, 0.75f, 0.33f };
            for (int i = 0; i < voices.Length; i++)
            {
                string of = shapes[i].name.Replace(" ", "");
                graph.DriveOn(slots[i], $"{of}.size", "visual.size", graph.Lit(0.35f, (voices[i], 1.1f)));
                graph.DriveOn(slots[i], $"{of}.glow", "visual.glow", graph.Lit(0.02f, (voices[i], 2.6f)));
                graph.DriveOn(slots[i], $"{of}.tint", "visual.tint", graph.SectionColour(hues[i], 0.12f, 0.85f, 1f), ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            }
            // Three to eight sides, one more on each beat.
            SignalGraphKit.Wire sides = graph.Plus(graph.Floor(graph.Times(graph.Fract(graph.Times(graph.Position("Beat Position"), 1f / 6f)), 6f)), 3f);
            graph.DriveOn(slots[1], "Polygon.sides", "visual.sides", graph.Times(sides, 1f / 6f));
            graph.DriveOn(slots[3], "RoundedPolygon.sides", "visual.sides", graph.Times(sides, 1f / 6f));
            graph.DriveOn(slots[3], "RoundedPolygon.roundness", "visual.roundness", graph.Level("bass.loudness", -28f, -7f, 0.2f, 2f));
            graph.DriveOn(slots[4], "RoundedRectangle.radius", "visual.radius", graph.Level("melody.pitch", 45f, 85f, 0.5f, 4f));
            graph.Finish(stage.Target, slots[0]);

            Pointer(stage, Pad(stage, new Vector3(0f, 1.5f, -0.02f), new Vector3(8f, 4f, 0.02f)), 7f,
                new ScriptedStroke(1, 0.4f, 3.4f, new Vector2(0.15f, 0.5f), new Vector2(0.85f, 0.5f)), new ScriptedStroke(1, 4.6f, 1f, new Vector2(0.5f, 0.5f)));
            PointerPoints(stage, touched, 0.9f);

            stage.Finish(null, touched,
                "Five shapes, one voice each: the kick in the middle, the snare left of it, the hats right, the bass outside left and the melody outside right. A shape is small and dark until its voice sounds. The polygons take another number of sides on each beat.",
                "Press on a shape: it swells and lights under the finger. Drag along the row to play them all. Nobody there for ten seconds: a script does.");
        }

        // ---- 14 -------------------------------------------------------------------------------------

        [MenuItem(Menu + "14 Flow")]
        public static void BuildFlow()
        {
            Stage stage = NewStage(SceneNames[13], 0, new Vector3(0f, 1.6f, -4f), new Vector3(0f, 1.6f, 0f), ground: false, sun: 0.03f);
            Material material = SurfaceMaterial(VisualsSamples.Flow, VisualsOpeners.Flow);
            material.EnableKeyword("_TEMPORAL_MODE_TIME_ONLY");
            MeshRenderer wall = Surface("Flow", material, Primitive(PrimitiveType.Quad), new Vector3(0f, 1.6f, 0f), Quaternion.identity, Vector3.one * 3f);
            wall.gameObject.AddComponent<VisualControls>().Configure(wall,
                Is("ownMotion", "_OwnMotion", 1f), new VisualControl("flow", "_Phase", VisualControlMode.Rate, 0f), Times("strength", "_Strength", 2f),
                Is("glow", "_Glow", 0f), new VisualControl("tint", "_Tint", Color.white));
            VisualPoints points = PointsOf(wall, 0.8f);
            VisualControlSlots slots = SlotsOf(wall, points, wall.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire kick = graph.Kick("260 ms"), snare = graph.Snare("180 ms"), note = graph.Hits("melody.notes", "", "15 ms", "300 ms", "velocity");
            graph.Drive("visual.ownMotion", graph.Constant(0f));
            // It stands nearly still and surges on the kick; the bars before a drop hold it.
            graph.Drive("visual.flow", graph.Multiply(graph.Lit(0.08f, (kick, 3.2f), (graph.Level("bass.loudness", -28f, -7f, 0f, 1f), 0.4f)),
                graph.Less(graph.BeforeDrops("2 bars", "50 ms"))));
            graph.Drive("visual.strength", graph.Lit(0.5f, (snare, 1.2f), (kick, 0.6f)));
            graph.Drive("visual.glow", graph.Lit(0.05f, (kick, 4.5f), (snare, 2.5f), (note, 0.9f)));
            graph.Drive("visual.tint", graph.SectionColour(0.04f, 0.6f, 0.8f, 1f), ControlSignalKind.Continuous, ControlValueTypeOption.Color);
            graph.Finish(stage.Target, slots);

            Pointer(stage, Pad(stage, new Vector3(0f, 1.6f, -0.02f), new Vector3(3f, 3f, 0.02f)), 7f,
                new ScriptedStroke(1, 0.4f, 3.4f, new Vector2(0.38f, 0.4f), new Vector2(0.6f, 0.6f), new Vector2(0.45f, 0.7f)), new ScriptedStroke(1, 4.6f, 1.2f, new Vector2(0.5f, 0.5f)));
            PointerPoints(stage, points, 0.7f);

            stage.Finish(null, points,
                "The flow creeps in the dark and surges with light on each kick; a snare stretches it. The two bars before a drop hold it still. The kind of section sets its hue.",
                "Press on the wall: the flow runs away from the finger, and glows there. Nobody there for ten seconds: a script presses.");
        }

        // ---- 15 -------------------------------------------------------------------------------------

        [MenuItem(Menu + "15 Windows")]
        public static void BuildWindows()
        {
            Stage stage = NewStage(SceneNames[14], 2, new Vector3(2.3f, 2.2f, -4.2f), new Vector3(0f, 1.45f, 0f), sun: 0.12f);
            Material material = SurfaceMaterial(VisualsSamples.Windows, VisualsOpeners.Windows);
            // Unity's rooms are those of a cube with a side of 1.
            MeshRenderer house = Surface("Windows", material, Primitive(PrimitiveType.Cube), new Vector3(0f, 1.4f, 0f), Quaternion.identity, Vector3.one * 2.6f);
            house.gameObject.AddComponent<VisualControls>().Configure(house,
                Is("ownLights", "_OwnLights", 1f), Is("low", "_Low", 0f), Is("middle", "_Middle", 0f), Is("high", "_High", 0f), Is("step", "_Step", 0f), Is("share", "_Share", 0.5f));
            VisualPoints points = PointsOf(house, 1.2f);
            VisualControlSlots slots = SlotsOf(house, points, house.transform);

            SignalGraphKit graph = stage.Graph();
            SignalGraphKit.Wire dark = graph.Less(graph.BeforeDrops("1 bar", "10 ms"));
            SignalGraphKit.Wire note = graph.Hits("melody.notes", "", "15 ms", "300 ms", "velocity");
            graph.Drive("visual.ownLights", graph.Constant(0f));
            graph.Drive("visual.low", graph.Multiply(graph.Kick("260 ms"), dark));
            graph.Drive("visual.middle", graph.Multiply(graph.Snare("220 ms"), dark));
            graph.Drive("visual.high", graph.Multiply(graph.Max(graph.Times(graph.Hat("90 ms"), 0.7f), graph.Times(note, 0.35f)), dark));
            // Other rooms on each beat; 64 choices, then again.
            graph.Drive("visual.step", graph.Floor(graph.Times(graph.Fract(graph.Times(graph.Position("Beat Position"), 1f / 64f)), 64f)));
            graph.Drive("visual.share", graph.Level("mix.loudness", -26f, -6f, 0.2f, 0.6f));
            graph.Finish(stage.Target, slots);

            var pad = Pad(stage, house.transform.position, Vector3.one * 2.6f);
            Pointer(stage, pad, 7f,
                new ScriptedStroke(1, 0.3f, 0.3f, new Vector2(0.4f, 0.45f)), new ScriptedStroke(1, 1.2f, 0.3f, new Vector2(0.55f, 0.6f)),
                new ScriptedStroke(1, 2.2f, 2.6f, new Vector2(0.38f, 0.65f), new Vector2(0.58f, 0.4f)));
            PointerPoints(stage, points, 0.1f);

            stage.Finish(null, points,
                "A dark house. A third of its rooms belong to the kick, a third to the snare, a third to the hats and the melody: on a hit their lights go on and fade, other rooms on each beat, more of them when the music is loud. The bar before a drop is dark.",
                "Press on a window to light its room; drag to light a row. Nobody there for ten seconds: a script does.");
        }
    }
}
