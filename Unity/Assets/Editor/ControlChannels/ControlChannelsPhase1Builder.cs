using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.ControlChannels.Demos;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.ControlChannels.Editor.ControlChannelsDemoUtility;

namespace Sonosthesia.ControlChannels.Editor
{
    /// <summary>
    /// Builds the five scenes of Control Channels Phase 1 (plan §5.9) under
    /// <c>Assets/Scenes/ControlChannels/Phase1</c>, with their materials and prefabs. Each scene
    /// uses the channels packages alone: no component of another Sonosthesia package. Change the
    /// builder, not the scene.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlChannelsPhase1Builder
    {
        public const string Phase = "Phase1";
        private const string Menu = "Sonosthesia/Control Channels/Phase 1/";

        public const string SequencerLamps = "1 Sequencer Lamps";
        public const string PointerPad = "2 Pointer Pad";
        public const string Collisions = "3 Collisions";
        public const string LimitsAndGrowth = "4 Limits And Growth";
        public const string Listener = "5 Listener";

        public static readonly string[] SceneNames = { SequencerLamps, PointerPad, Collisions, LimitsAndGrowth, Listener };

        public static string PhaseFolder => $"{SceneRoot}/{Phase}";
        public static string ScenePath(string name) => $"{PhaseFolder}/{name}.unity";

        [MenuItem(Menu + "Create All")]
        public static void CreateAll()
        {
            CreateSequencerLamps();
            CreatePointerPad();
            CreateCollisions();
            CreateLimitsAndGrowth();
            CreateListener();
        }

        // ---------------------------------------------------------------- 1 Sequencer Lamps

        /// <summary>The notes of scene 1: start, length, pitch, level; a loop of 4 s.</summary>
        public static SequencerStep[] LampSteps() => new[]
        {
            new SequencerStep(0.00f, 1.2f, 60, 0.9f),
            new SequencerStep(0.25f, 0.6f, 64, 0.6f),
            new SequencerStep(0.50f, 1.0f, 67, 0.8f),
            new SequencerStep(1.00f, 0.3f, 72, 1.0f),
            new SequencerStep(1.25f, 1.5f, 55, 0.5f),
            new SequencerStep(2.00f, 0.8f, 62, 0.7f),
            new SequencerStep(2.10f, 0.8f, 65, 0.7f),
            new SequencerStep(2.20f, 0.8f, 69, 0.7f),
            new SequencerStep(3.00f, 0.6f, 48, 1.0f),
            new SequencerStep(3.30f, 0.4f, 70, 0.4f),
        };

        public const float LampLoop = 4f;
        public const float LampTail = 0.5f;
        public static readonly Vector3 LampFrom = new(-6f, 0.6f, 0f);
        public static readonly Vector3 LampTo = new(6f, 0.6f, 0f);
        public static readonly Vector2 LampPitches = new(48f, 72f);

        [MenuItem(Menu + SequencerLamps)]
        public static void CreateSequencerLamps()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0f, 3.2f, -11f), new Vector3(14f, 0f, 0f));
            Material lamp = Lit(folder, "Lamp", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material floorMaterial = Lit(folder, "Floor", new Color(0.16f, 0.17f, 0.2f));
            Material guide = Lit(folder, "Guide", new Color(0.3f, 0.32f, 0.36f));

            Hub(new ChannelDeclaration("notes", ChannelSchemas.EmptyName, "pitch:fixed, level", tail: LampTail));

            GameObject floor = Shape(PrimitiveType.Plane, "Floor", floorMaterial);
            floor.transform.localScale = new Vector3(2f, 1f, 1f);
            GameObject rail = Shape(PrimitiveType.Cube, "Rail", guide);
            rail.transform.position = new Vector3(0f, 0.08f, 0f);
            rail.transform.localScale = new Vector3(12.8f, 0.06f, 0.1f);
            foreach (SequencerStep step in LampSteps())
            {
                float x = Mathf.Lerp(LampFrom.x, LampTo.x, Mathf.InverseLerp(LampPitches.x, LampPitches.y, step.values[0]));
                GameObject tick = Shape(PrimitiveType.Cube, $"Pitch {step.values[0]}", guide, rail.transform.parent);
                tick.transform.position = new Vector3(x, 0.15f, 0f);
                tick.transform.localScale = new Vector3(0.04f, 0.2f, 0.04f);
                Label(step.values[0].ToString("0"), new Vector3(x, -0.05f, -0.4f), 0.07f, TextAnchor.MiddleCenter)
                    .transform.rotation = Quaternion.Euler(60f, 0f, 0f);
            }

            GameObject prefab = new("Lamp");
            GameObject bulb = Shape(PrimitiveType.Sphere, "Bulb", lamp, prefab.transform);
            bulb.transform.localScale = Vector3.one * 0.7f;
            prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.FloatAlongLine, "pitch", LampFrom, LampTo, LampPitches);
            prefab.AddComponent<StreamGlow>().Configure(bulb.GetComponent<Renderer>(), "level", new Color(1f, 0.62f, 0.25f), 1f);
            GameObject lampPrefab = Prefab(prefab, folder, "Lamp");

            GameObject pool = new("Lamps");
            pool.AddComponent<StreamPool>().Configure("notes", lampPrefab, null, 8);

            GameObject sequencer = new("Sequencer");
            sequencer.AddComponent<ChannelSequencer>().Configure("notes", LampSteps(), LampLoop);

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("1 Sequencer Lamps: a sequencer plays overlapping streams; a lamp per stream, placed by its pitch, faded over a tail of 0.5 s", false, "notes");

            Save(scene, ScenePath(SequencerLamps));
        }

        // ---------------------------------------------------------------- 2 Pointer Pad

        public const float PadTail = 0.3f;
        public static readonly Vector3 PadSize = new(10f, 0.1f, 6f);
        public static readonly Vector3 LineLift = new(0f, 0.03f, 0f);
        public const float PadLoop = 4.4f;

        /// <summary>Three scripted fingers, in viewport coordinates, while no one touches.</summary>
        public static ScriptedStroke[] PadStrokes()
        {
            List<Vector2> circle = new();
            for (int i = 0; i <= 16; i++)
            {
                float angle = i / 16f * Mathf.PI * 2f;
                circle.Add(new Vector2(0.38f + Mathf.Cos(angle) * 0.07f, 0.5f + Mathf.Sin(angle) * 0.1f));
            }
            return new[]
            {
                new ScriptedStroke(1001, 0.0f, 3.0f, circle.ToArray()) { pressure = 1f },
                new ScriptedStroke(1002, 0.5f, 2.5f, new Vector2(0.47f, 0.38f), new Vector2(0.58f, 0.62f), new Vector2(0.52f, 0.42f)) { pressure = 0.7f },
                new ScriptedStroke(1003, 1.0f, 2.6f, new Vector2(0.61f, 0.4f), new Vector2(0.66f, 0.58f), new Vector2(0.6f, 0.6f), new Vector2(0.67f, 0.42f)) { pressure = 0.45f },
            };
        }

        [MenuItem(Menu + PointerPad)]
        public static void CreatePointerPad()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 9f, -5.5f), new Vector3(60f, 0f, 0f));
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material marker = Lit(folder, "Marker", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material lines = Lines(folder, "Line");

            Hub(new ChannelDeclaration("pointer", ChannelSchemas.PointerName, tail: PadTail));

            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad";
            pad.transform.localScale = PadSize;
            pad.GetComponent<Renderer>().sharedMaterial = padMaterial;

            GameObject prefab = new("Marker");
            prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.Vector3Field, "world", added: new Vector3(0f, 0.2f, 0f));
            GameObject ball = Shape(PrimitiveType.Sphere, "Ball", marker, prefab.transform);
            ball.transform.localScale = Vector3.one * 0.3f;
            prefab.AddComponent<StreamScale>().Configure(ball.transform, "speed", 0.3f, 1f, 1.5f, 2f);
            prefab.AddComponent<StreamGlow>().Configure(ball.GetComponent<Renderer>(), "pressure", new Color(0.3f, 0.85f, 1f), 1f);
            GameObject lineObject = new("Line");
            lineObject.transform.SetParent(prefab.transform, false);
            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.sharedMaterial = lines;
            line.startColor = new Color(0.3f, 0.85f, 1f, 0.25f);
            line.endColor = new Color(0.3f, 0.85f, 1f, 1f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.numCapVertices = 2;
            line.enabled = false;
            prefab.AddComponent<StreamLine>().Configure(line, "startWorld", "world", 0.06f, LineLift);
            GameObject markerPrefab = Prefab(prefab, folder, "Marker");

            new GameObject("Markers").AddComponent<StreamPool>().Configure("pointer", markerPrefab, null, 4);

            GameObject source = new("Pointer Source");
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            script.Configure(PadStrokes(), PadLoop, true, camera, live, 2f);
            source.AddComponent<PointerChannelSource>()
                .ConfigureCollider("pointer", pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("2 Pointer Pad: press on the pad with a mouse, a pen or fingers. Three scripted fingers play when no one touches", false, "pointer");

            Save(scene, ScenePath(PointerPad));
        }

        // ---------------------------------------------------------------- 3 Collisions

        public const float CollisionTail = 0.4f;
        public const int BallCount = 12;
        public const float MinimumImpulse = 1f;
        public const float MaximumContact = 2f;

        [MenuItem(Menu + Collisions)]
        public static void CreateCollisions()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0f, 5f, -9.5f), new Vector3(24f, 0f, 0f));
            Material floorMaterial = Lit(folder, "Floor", new Color(0.16f, 0.17f, 0.2f));
            Material ballMaterial = Lit(folder, "Ball", new Color(0.55f, 0.58f, 0.65f), smoothness: 0.6f);
            Material flash = Lit(folder, "Flash", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material sparks = Particles(folder, "Sparks", new Color(1f, 0.8f, 0.45f, 1f));
            PhysicsMaterial bouncy = Bouncy(folder, "Bouncy", 0.55f);

            Hub(new ChannelDeclaration("collision", ChannelSchemas.CollisionName, tail: CollisionTail));

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(10f, 1f, 8f);
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
            floor.AddComponent<InteractionEndpoint>();
            floor.AddComponent<CollisionChannelSource>().Configure("collision", MinimumImpulse, MaximumContact);

            GameObject dropper = new("Ball Dropper");
            dropper.AddComponent<BallDropper>().Configure(new Vector2(7f, 5f), new Vector2(2f, 4f), 0.35f, 4f, true, 7);
            for (int i = 0; i < BallCount; i++)
            {
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = $"Ball {i}";
                ball.transform.SetParent(dropper.transform, false);
                ball.transform.localPosition = new Vector3(i - BallCount / 2f, 3f, 0f);
                ball.transform.localScale = Vector3.one * 0.5f;
                ball.GetComponent<Renderer>().sharedMaterial = ballMaterial;
                ball.GetComponent<Collider>().sharedMaterial = bouncy;
                ball.AddComponent<InteractionEndpoint>();
                Rigidbody body = ball.AddComponent<Rigidbody>();
                body.mass = 1f;
                body.angularDamping = 0.8f;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }

            GameObject prefab = new("Spark");
            prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.Vector3Field, "point");
            GameObject flashObject = Shape(PrimitiveType.Sphere, "Flash", flash, prefab.transform);
            prefab.AddComponent<StreamScale>().Configure(flashObject.transform, "impulse", 0.25f, 0.4f, 0.12f, 8f);
            prefab.AddComponent<StreamGlow>().Configure(flashObject.GetComponent<Renderer>(), "", new Color(1f, 0.75f, 0.35f), 1.5f);
            GameObject burstObject = new("Burst");
            burstObject.transform.SetParent(prefab.transform, false);
            ParticleSystem system = burstObject.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.gravityModifier = 0.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.05f;
            burstObject.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparks;
            prefab.AddComponent<StreamBurst>().Configure(system, "point", "impulse", 6, 2f, 60);
            GameObject sparkPrefab = Prefab(prefab, folder, "Spark");

            new GameObject("Sparks").AddComponent<StreamPool>().Configure("collision", sparkPrefab, null, 8);

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("3 Collisions: each contact of a ball with the floor is a stream with a tail of 0.4 s", true, "collision");

            Save(scene, ScenePath(Collisions));
        }

        // ---------------------------------------------------------------- 4 Limits And Growth

        public const float LimitsLoop = 6f;
        public const float LimitsTail = 0.2f;
        public const int WaveA = 6;
        public const int WaveB = 40;
        public static readonly float[] WaveALevels = { 0.9f, 0.1f, 0.8f, 0.2f, 0.7f, 0.3f };

        /// <summary>
        /// The sequence of scene 4: lane and level. Wave A, 6 streams within 50 ms at 0.5 s, each
        /// 1 s long; wave B, 40 streams within 400 ms at 3 s, each 1.5 s long. Begins are 10 ms
        /// apart and in the middle of 60 fps frames, so no frame of the scene test has more than
        /// two (the pending list holds the maximum, 4; Design §5.5).
        /// </summary>
        public static SequencerStep[] LimitsSteps()
        {
            List<SequencerStep> steps = new();
            for (int i = 0; i < WaveA; i++)
                steps.Add(new SequencerStep(0.505f + 0.01f * i, 1.0f, i, WaveALevels[i]));
            for (int i = 0; i < WaveB; i++)
                steps.Add(new SequencerStep(3.005f + 0.01f * i, 1.5f, WaveA + i, 0.05f + (i * 7 % 10) / 10f));
            return steps.ToArray();
        }

        public static readonly (string name, ChannelFullPolicy policy, int initial, int maximum, string label)[] LimitRows =
        {
            ("refuse", ChannelFullPolicy.Refuse, 4, 4, "Refuse (4 at most)"),
            ("steal-oldest", ChannelFullPolicy.StealOldest, 4, 4, "Steal Oldest (4 at most)"),
            ("steal-lowest", ChannelFullPolicy.StealLowest, 4, 4, "Steal Lowest by level (4 at most)"),
            ("grow", ChannelFullPolicy.Refuse, 4, 64, "Grow (4 at start, 64 at most)"),
        };

        [MenuItem(Menu + LimitsAndGrowth)]
        public static void CreateLimitsAndGrowth()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0f, 0.2f, -13f), new Vector3(0f, 0f, 0f));
            Material lamp = Lit(folder, "Lamp", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);

            List<ChannelDeclaration> rows = new();
            foreach (var row in LimitRows)
                rows.Add(new ChannelDeclaration(row.name, ChannelSchemas.EmptyName, "lane:fixed, level", row.initial, row.maximum,
                    row.policy, row.policy == ChannelFullPolicy.StealLowest ? "level" : "", LimitsTail));
            Hub(rows.ToArray());

            GameObject big = new("Lamp Big");
            GameObject bigBulb = Shape(PrimitiveType.Sphere, "Bulb", lamp, big.transform);
            bigBulb.transform.localScale = Vector3.one * 0.7f;
            big.AddComponent<StreamPlacement>();
            big.AddComponent<StreamGlow>();
            GameObject small = new("Lamp Small");
            GameObject smallBulb = Shape(PrimitiveType.Sphere, "Bulb", lamp, small.transform);
            smallBulb.transform.localScale = Vector3.one * 0.17f;
            small.AddComponent<StreamPlacement>();
            small.AddComponent<StreamGlow>();

            Color[] colors =
            {
                new(1f, 0.45f, 0.35f), new(1f, 0.8f, 0.3f), new(0.45f, 1f, 0.5f), new(0.35f, 0.75f, 1f),
            };
            for (int r = 0; r < LimitRows.Length; r++)
            {
                var row = LimitRows[r];
                float y = 3f - r * 2f;
                bool grows = row.maximum > 4;
                // A prefab per row: the row's place, spacing and colour.
                GameObject template = Object.Instantiate(grows ? small : big);
                template.name = $"Lamp {row.name}";
                Vector3 from = grows ? new Vector3(-6.3f, y, 0f) : new Vector3(-1.5f, y, 0f);
                Vector3 spacing = grows ? new Vector3(0.2f, 0f, 0f) : new Vector3(1f, 0f, 0f);
                template.GetComponent<StreamPlacement>().Configure(StreamPlacementMode.Strand, "", from, default, default, spacing);
                template.GetComponent<StreamGlow>().Configure(template.GetComponentInChildren<Renderer>(), "level", colors[r], 1f);
                GameObject rowPrefab = Prefab(template, folder, $"Lamp {row.name}");

                new GameObject($"Pool {row.name}").AddComponent<StreamPool>().Configure(row.name, rowPrefab, null, row.maximum);
                new GameObject($"Sequencer {row.name}").AddComponent<ChannelSequencer>().Configure(row.name, LimitsSteps(), LimitsLoop);
                Label(row.label, new Vector3(-6.4f, y + 0.75f, 0f), 0.07f);
            }
            Object.DestroyImmediate(big);
            Object.DestroyImmediate(small);

            string[] names = new string[LimitRows.Length];
            for (int i = 0; i < names.Length; i++) names[i] = LimitRows[i].name;
            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("4 Limits And Growth: one sequence, 6 streams at once then 40, on four channels", true, names);

            Save(scene, ScenePath(LimitsAndGrowth));
        }

        // ---------------------------------------------------------------- 5 Listener

        public const float ListenerLoop = 3f;
        public const float ListenerTail = 1f;

        /// <summary>The streams of scene 5: angle (turns), radius, hue.</summary>
        public static SequencerStep[] ListenerSteps()
        {
            SequencerStep[] steps = new SequencerStep[8];
            for (int i = 0; i < steps.Length; i++)
                steps[i] = new SequencerStep(i * 0.3f, 0.6f + 0.15f * (i % 4), i / 8f, 0.4f + 0.1f * (i % 3), i / 8f);
            return steps;
        }

        [MenuItem(Menu + Listener)]
        public static void CreateListener()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0f, 10f, -6f), new Vector3(58f, 0f, 0f));
            Material trail = Lines(folder, "Trail");
            Material floorMaterial = Lit(folder, "Floor", new Color(0.16f, 0.17f, 0.2f));

            Hub(new ChannelDeclaration("sparks", ChannelSchemas.EmptyName, "angle:fixed, radius:fixed, hue:fixed", tail: ListenerTail));

            GameObject floor = Shape(PrimitiveType.Plane, "Floor", floorMaterial);
            floor.transform.position = new Vector3(0f, -0.05f, 0f);

            new GameObject("Trails").AddComponent<StreamTrails>().Configure("sparks", trail, 0.35f, 1.2f, 0.12f, 64);
            new GameObject("Sequencer").AddComponent<ChannelSequencer>().Configure("sparks", ListenerSteps(), ListenerLoop);

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("5 Listener: a trail per stream, drawn by a listener written in code, faded over a tail of 1 s", false, "sparks");

            Save(scene, ScenePath(Listener));
        }
    }
}
