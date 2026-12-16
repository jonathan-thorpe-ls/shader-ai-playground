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
    /// Builds scenes 1 to 4 of Control Channels Phase 2 (plan §5.10) under
    /// <c>Assets/Scenes/ControlChannels/Phase2</c>: the operations, with the channels packages
    /// alone. Scenes 5 to 7, the bridge's, are built by <c>ControlChannelsBridgeBuilder</c>
    /// (<c>Assets/Editor/ControlChannelsBridge</c>), which can call the Control Signals builders'
    /// helpers; the names and numbers of all seven are here, for the builders and the tests.
    /// Change the builder, not the scene.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlChannelsPhase2Builder
    {
        public const string Phase = "Phase2";
        public const string Menu = "Sonosthesia/Control Channels/Phase 2/";

        public const string Map = "1 Map";
        public const string Envelopes = "2 Envelopes";
        public const string Smooth = "3 Smooth";
        public const string MergeSplitLimit = "4 Merge Split Limit";
        public const string SummaryGraph = "5 Summary Graph";
        public const string StreamGraphs = "6 Stream Graphs";
        public const string StrandLanes = "7 Strand Lanes";

        /// <summary>The scenes with no Control Signals component (rule 2 of Phase 1, plan §5.10).</summary>
        public static readonly string[] ChannelSceneNames = { Map, Envelopes, Smooth, MergeSplitLimit };

        /// <summary>The bridge's scenes.</summary>
        public static readonly string[] BridgeSceneNames = { SummaryGraph, StreamGraphs, StrandLanes };

        public static readonly string[] SceneNames = { Map, Envelopes, Smooth, MergeSplitLimit, SummaryGraph, StreamGraphs, StrandLanes };

        public static string PhaseFolder => $"{SceneRoot}/{Phase}";
        public static string ScenePath(string name) => $"{PhaseFolder}/{name}.unity";

        /// <summary>Scenes 1 to 4. The menu <c>Create All</c> of the bridge builder makes all seven.</summary>
        [MenuItem(Menu + "Create Scenes 1 to 4")]
        public static void CreateChannelScenes()
        {
            CreateMap();
            CreateEnvelopes();
            CreateSmooth();
            CreateMergeSplitLimit();
        }

        // ---------------------------------------------------------------- shared: a pad and a pointer source

        public static readonly Vector3 PadSize = new(10f, 0.1f, 6f);
        public static readonly Vector3 PadCamera = new(0f, 9f, -5.5f);
        public static readonly Vector3 PadCameraEuler = new(60f, 0f, 0f);

        private static Camera PadStage(string folder, out Collider pad)
        {
            Camera camera = Stage(PadCamera, PadCameraEuler);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            GameObject padObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            padObject.name = "Pad";
            padObject.transform.localScale = PadSize;
            padObject.GetComponent<Renderer>().sharedMaterial = padMaterial;
            pad = padObject.GetComponent<Collider>();
            return camera;
        }

        private static void PointerSource(string channel, Collider pad, Camera camera, ScriptedStroke[] strokes, float loop)
        {
            GameObject source = new("Pointer Source");
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            script.Configure(strokes, loop, true, camera, live, 2f);
            source.AddComponent<PointerChannelSource>().ConfigureCollider(channel, pad, camera, script, PointerLeaveMode.End);
        }

        /// <summary>A pool of small balls at each pointer's <c>world</c>: where the fingers are.</summary>
        private static void FingerMarkers(string folder, string channel, string name, Color color, float size)
        {
            Material marker = Lit(folder, $"{name} Marker", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            GameObject prefab = new(name);
            prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.Vector3Field, "world", added: new Vector3(0f, 0.15f, 0f));
            GameObject ball = Shape(PrimitiveType.Sphere, "Ball", marker, prefab.transform);
            ball.transform.localScale = Vector3.one * size;
            prefab.AddComponent<StreamGlow>().Configure(ball.GetComponent<Renderer>(), "", color, 0.6f);
            GameObject asset = Prefab(prefab, folder, name);
            new GameObject($"{name}s").AddComponent<StreamPool>().Configure(channel, asset, null, 4);
        }

        private static T Operation<T>(ControlChannelHub hub, string name) where T : ChannelOperation
        {
            GameObject holder = new(name);
            holder.transform.SetParent(hub.transform, false);
            return holder.AddComponent<T>();
        }

        // ---------------------------------------------------------------- 1 Map

        public const int MapSteps = 12;
        public const float MapTail = 0.6f;
        public static readonly Vector2 MapHeight = new(0.1f, 0.9f);
        public static readonly Vector2 MapBright = new(0.15f, 1f);
        public static readonly Vector3 MapRowFrom = new(-5.5f, 0.5f, 3.6f);
        public static readonly Vector3 MapRowTo = new(5.5f, 0.5f, 3.6f);
        public const float MapLoop = 4.5f;

        /// <summary>The held envelope of scene 1, from keys to lit: attack, decay, sustain, release.</summary>
        public static readonly (float attack, float decay, float sustain, float release) MapEnvelope = (0.02f, 0.2f, 0.6f, 0.8f);

        /// <summary>The fields of scene 1's keys; lit has the same and the envelope's level.</summary>
        public const string MapFields = "pointer:id:fixed, step:fixed, bright, color:color";

        /// <summary>The colours of scene 1, across the pad from left to right.</summary>
        public static Gradient MapColours()
        {
            Gradient gradient = new();
            gradient.SetKeys(new[]
            {
                new GradientColorKey(new Color(1f, 0.3f, 0.25f), 0f),
                new GradientColorKey(new Color(1f, 0.85f, 0.25f), 0.35f),
                new GradientColorKey(new Color(0.3f, 1f, 0.55f), 0.65f),
                new GradientColorKey(new Color(0.3f, 0.6f, 1f), 1f),
            }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

        /// <summary>The assignments of scene 1's Map, from <c>pad</c> (pointer) to <c>keys</c>.</summary>
        public static MapAssignment[] MapAssignments() => new[]
        {
            // A fixed field takes its value at the begin: the step of the touch, held while the finger moves.
            MapAssignment.FromField("step", "position.x").Range(0f, 1f, 0f, MapSteps - 1).Step(1f),
            MapAssignment.FromField("bright", "position.y").Range(MapHeight.x, MapHeight.y, MapBright.x, MapBright.y),
            MapAssignment.FromField("color", "position.x", MapWhen.AtBegin).Range(0f, 1f, 0f, 1f).Colours(MapColours()),
        };

        /// <summary>Two scripted fingers that move up, down and across: the lamps stay where each touch began.</summary>
        public static ScriptedStroke[] MapStrokes() => new[]
        {
            new ScriptedStroke(1101, 0.0f, 3.0f, new Vector2(0.33f, 0.32f), new Vector2(0.4f, 0.68f), new Vector2(0.36f, 0.4f)) { pressure = 1f },
            new ScriptedStroke(1102, 1.0f, 2.8f, new Vector2(0.62f, 0.66f), new Vector2(0.55f, 0.3f), new Vector2(0.66f, 0.55f)) { pressure = 1f },
        };

        [MenuItem(Menu + Map)]
        public static void CreateMap()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = PadStage(folder, out Collider pad);
            Material lamp = Lit(folder, "Lamp", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material guide = Lit(folder, "Guide", new Color(0.3f, 0.32f, 0.36f));

            ControlChannelHub hub = Hub(
                new ChannelDeclaration("pad", ChannelSchemas.PointerName),
                new ChannelDeclaration("keys", ChannelSchemas.EmptyName, MapFields, tail: MapTail),
                new ChannelDeclaration("lit", ChannelSchemas.EmptyName, MapFields + ", level"));
            // pointer has no assignment: it is copied from the pad by name, so a key says which finger it came from.
            Operation<ChannelMap>(hub, "Map").Configure("pad", "keys", MapAssignments());
            // Held for as long as the finger stays, released over 0.8 s after it lifts. The other fields are copied by name.
            Operation<ChannelEnvelope>(hub, "Envelope").Configure("keys", "lit", EnvelopeMode.Hold,
                MapEnvelope.attack, MapEnvelope.decay, MapEnvelope.sustain, MapEnvelope.release, "level");

            for (int step = 0; step < MapSteps; step++)
            {
                Vector3 at = Vector3.Lerp(MapRowFrom, MapRowTo, step / (MapSteps - 1f));
                GameObject socket = Shape(PrimitiveType.Cylinder, $"Step {step}", guide);
                socket.transform.position = new Vector3(at.x, 0.1f, at.z);
                socket.transform.localScale = new Vector3(0.5f, 0.05f, 0.5f);
            }

            GameObject prefab = new("Key Lamp");
            prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.FloatAlongLine, "step", MapRowFrom, MapRowTo,
                new Vector2(0f, MapSteps - 1));
            GameObject bulb = Shape(PrimitiveType.Sphere, "Bulb", lamp, prefab.transform);
            bulb.transform.localScale = Vector3.one * 0.7f;
            // The envelope times the finger's height; the envelope falls over the tail by itself.
            prefab.AddComponent<StreamGlow>().Configure(bulb.GetComponent<Renderer>(), "level", Color.white, 1f, colour: "color",
                fade: false, scale: "bright");
            GameObject lampPrefab = Prefab(prefab, folder, "Key Lamp");
            new GameObject("Key Lamps").AddComponent<StreamPool>().Configure("lit", lampPrefab, null, 4);

            FingerMarkers(folder, "pad", "Finger", new Color(0.85f, 0.9f, 1f), 0.25f);
            PointerSource("pad", pad, camera, MapStrokes(), MapLoop);

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("1 Map: each touch is mapped to a key (its step fixed where it began, its brightness by the finger's height, its colour along a gradient), then held by an envelope while the finger stays",
                    false, "pad", "keys", "lit");

            Save(scene, ScenePath(Map));
        }

        // ---------------------------------------------------------------- 2 Envelopes

        public const float EnvelopeLoop = 4f;
        public static readonly Vector2 EnvelopePitches = new(48f, 76f);
        public static readonly Vector3 EnvelopeFrom = new(-6f, 0f, 0f);
        public static readonly Vector3 EnvelopeTo = new(6f, 0f, 0f);
        public const float HoldRow = 1.6f;
        public const float PulseRow = -0.8f;

        /// <summary>The Hold envelope of scene 2: attack, decay, sustain, release.</summary>
        public static readonly (float attack, float decay, float sustain, float release) Hold = (0.08f, 0.25f, 0.55f, 0.9f);

        /// <summary>The Pulse envelope of scene 2: attack, decay.</summary>
        public static readonly (float attack, float decay) Pulse = (0.02f, 0.7f);

        /// <summary>The notes of scene 2: start, length, pitch, velocity; a loop of 4 s.</summary>
        public static SequencerStep[] EnvelopeSteps() => new[]
        {
            new SequencerStep(0.00f, 1.00f, 60, 1.0f),
            new SequencerStep(0.50f, 0.25f, 64, 0.8f),
            new SequencerStep(1.25f, 1.50f, 67, 0.9f),
            new SequencerStep(2.00f, 0.10f, 72, 0.6f),
            new SequencerStep(2.75f, 0.80f, 52, 1.0f),
        };

        [MenuItem(Menu + Envelopes)]
        public static void CreateEnvelopes()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0f, 1.2f, -11f), new Vector3(4f, 0f, 0f));
            Material lamp = Lit(folder, "Lamp", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);

            const string fields = "pitch:fixed, velocity:fixed";
            ControlChannelHub hub = Hub(
                new ChannelDeclaration("notes", ChannelSchemas.EmptyName, fields),
                new ChannelDeclaration("hold", ChannelSchemas.EmptyName, fields + ", level"),
                new ChannelDeclaration("pulse", ChannelSchemas.EmptyName, fields + ", level"));
            Operation<ChannelEnvelope>(hub, "Hold").Configure("notes", "hold", EnvelopeMode.Hold,
                Hold.attack, Hold.decay, Hold.sustain, Hold.release, "level", "velocity");
            Operation<ChannelEnvelope>(hub, "Pulse").Configure("notes", "pulse", EnvelopeMode.Pulse,
                Pulse.attack, Pulse.decay, 0f, 0f, "level", "velocity");

            (string channel, float y, Color color, string label)[] rows =
            {
                ("hold", HoldRow, new Color(1f, 0.62f, 0.25f), "Hold: attack 0.08 s, decay 0.25 s to 0.55, release 0.9 s after the end"),
                ("pulse", PulseRow, new Color(0.35f, 0.8f, 1f), "Pulse: attack 0.02 s, decay 0.7 s, whatever the length"),
            };
            foreach (var row in rows)
            {
                GameObject prefab = new($"Lamp {row.channel}");
                Vector3 offset = new(0f, row.y, 0f);
                prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.FloatAlongLine, "pitch",
                    EnvelopeFrom + offset, EnvelopeTo + offset, EnvelopePitches);
                GameObject bulb = Shape(PrimitiveType.Sphere, "Bulb", lamp, prefab.transform);
                bulb.transform.localScale = Vector3.one * 0.8f;
                // The level falls to 0 over the tail by itself: no second fade.
                prefab.AddComponent<StreamGlow>().Configure(bulb.GetComponent<Renderer>(), "level", row.color, 1f, fade: false);
                GameObject asset = Prefab(prefab, folder, $"Lamp {row.channel}");
                new GameObject($"Lamps {row.channel}").AddComponent<StreamPool>().Configure(row.channel, asset, null, 6);
                Label(row.label, new Vector3(-6.4f, row.y + 0.85f, 0f), 0.06f);
            }

            new GameObject("Sequencer").AddComponent<ChannelSequencer>().Configure("notes", EnvelopeSteps(), EnvelopeLoop);
            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("2 Envelopes: one sequence, two derived channels; each lamp is lit by its stream's level", false, "notes", "hold", "pulse");

            Save(scene, ScenePath(Envelopes));
        }

        // ---------------------------------------------------------------- 3 Smooth

        public const float SmoothLoop = 4.8f;
        public const float SmoothMinCutoff = 0.8f;
        public const float SmoothBeta = 0.4f;
        public const int JitterPoints = 41;
        public const float Jitter = 0.012f;

        private static Vector2[] Jittered(Vector2 from, Vector2 to, int seed)
        {
            System.Random random = new(seed);
            Vector2[] points = new Vector2[JitterPoints];
            for (int i = 0; i < points.Length; i++)
            {
                float t = i / (points.Length - 1f);
                Vector2 noise = i == 0 || i == points.Length - 1
                    ? Vector2.zero
                    : new Vector2((float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1)) * Jitter;
                points[i] = Vector2.Lerp(from, to, t) + new Vector2(0f, Mathf.Sin(t * Mathf.PI) * 0.08f) + noise;
            }
            return points;
        }

        /// <summary>
        /// Two strokes in turn, with jitter: the second begins 0.2 s after the first ends, on the
        /// same strand, far from where the first ended.
        /// </summary>
        public static ScriptedStroke[] SmoothStrokes() => new[]
        {
            new ScriptedStroke(1201, 0.0f, 2.0f, Jittered(new Vector2(0.3f, 0.35f), new Vector2(0.46f, 0.62f), 3)) { pressure = 1f },
            new ScriptedStroke(1202, 2.2f, 2.0f, Jittered(new Vector2(0.7f, 0.62f), new Vector2(0.56f, 0.34f), 5)) { pressure = 1f },
        };

        [MenuItem(Menu + Smooth)]
        public static void CreateSmooth()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = PadStage(folder, out Collider pad);

            ControlChannelHub hub = Hub(
                new ChannelDeclaration("raw", ChannelSchemas.PointerName),
                new ChannelDeclaration("smooth", ChannelSchemas.PointerName));
            Operation<ChannelSmooth>(hub, "Smooth").ConfigureOneEuro("raw", "smooth", SmoothMinCutoff, SmoothBeta, 1f, "world", "position");

            FingerMarkers(folder, "raw", "Raw", new Color(1f, 0.4f, 0.35f), 0.18f);
            FingerMarkers(folder, "smooth", "Smoothed", new Color(0.35f, 0.85f, 1f), 0.4f);
            PointerSource("raw", pad, camera, SmoothStrokes(), SmoothLoop);

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("3 Smooth: a shaking finger (red, raw) and the same stream through One Euro (blue). The second stroke starts at its own place",
                    false, "raw", "smooth");

            Save(scene, ScenePath(Smooth));
        }

        // ---------------------------------------------------------------- 4 Merge Split Limit

        public const float MergeLoop = 4f;
        public const float MergeTail = 0.15f;
        public const float SplitPitch = 59.5f;
        public const int LowLimit = 2;
        public const int AdmitEvery = 2;
        public static readonly Vector2 MergePitches = new(46f, 76f);
        public static readonly Vector3 MergeFrom = new(-6f, 0f, 0f);
        public static readonly Vector3 MergeTo = new(6f, 0f, 0f);

        /// <summary>Left: three low notes over each other (a limit of two takes one), then two high ones.</summary>
        public static SequencerStep[] LeftSteps() => new[]
        {
            new SequencerStep(0.0f, 1.2f, 48, 0.9f),
            new SequencerStep(0.3f, 1.2f, 52, 0.7f),
            new SequencerStep(0.6f, 1.2f, 55, 0.8f),
            new SequencerStep(1.5f, 0.5f, 64, 0.9f),
            new SequencerStep(2.5f, 0.5f, 67, 0.7f),
        };

        /// <summary>Right: three high notes and a low one.</summary>
        public static SequencerStep[] RightSteps() => new[]
        {
            new SequencerStep(0.1f, 0.5f, 62, 0.8f),
            new SequencerStep(1.0f, 0.5f, 71, 1.0f),
            new SequencerStep(2.0f, 0.5f, 74, 0.6f),
            new SequencerStep(3.0f, 0.5f, 50, 0.9f),
        };

        /// <summary>The rows of scene 4: channel, height, colour, label.</summary>
        public static readonly (string channel, float y, Color color, string label)[] MergeRows =
        {
            ("all", 3.2f, new Color(0.8f, 0.82f, 0.9f), "all: left and right merged (origin: an id)"),
            ("low", 1.0f, new Color(1f, 0.55f, 0.3f), "low: pitch below 59.5, two at most (Steal Oldest)"),
            ("high", -1.2f, new Color(0.4f, 0.85f, 1f), "high: pitch above 59.5, every second stream admitted"),
        };

        [MenuItem(Menu + MergeSplitLimit)]
        public static void CreateMergeSplitLimit()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0f, 1.1f, -12f), new Vector3(2f, 0f, 0f));
            Material lamp = Lit(folder, "Lamp", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);

            const string fields = "pitch:fixed, level:fixed";
            ControlChannelHub hub = Hub(
                new ChannelDeclaration("left", ChannelSchemas.EmptyName, fields, tail: MergeTail),
                new ChannelDeclaration("right", ChannelSchemas.EmptyName, fields, tail: MergeTail),
                new ChannelDeclaration("all", ChannelSchemas.EmptyName, fields + ", origin:id:fixed", tail: MergeTail),
                new ChannelDeclaration("low", ChannelSchemas.EmptyName, fields, LowLimit, LowLimit, ChannelFullPolicy.StealOldest, "", MergeTail),
                new ChannelDeclaration("high-all", ChannelSchemas.EmptyName, fields, tail: MergeTail),
                new ChannelDeclaration("high", ChannelSchemas.EmptyName, fields, tail: MergeTail));
            Operation<ChannelMerge>(hub, "Merge").Configure("all", "origin", "left", "right");
            Operation<ChannelSplit>(hub, "Split").ConfigureByField("all", "pitch",
                ("low", new Vector2(0f, SplitPitch)), ("high-all", new Vector2(SplitPitch, 128f)));
            Operation<ChannelAdmit>(hub, "Admit").Configure("high-all", "high", everyNth: AdmitEvery);

            foreach (var row in MergeRows)
            {
                GameObject prefab = new($"Lamp {row.channel}");
                Vector3 offset = new(0f, row.y, 0f);
                prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.FloatAlongLine, "pitch",
                    MergeFrom + offset, MergeTo + offset, MergePitches);
                GameObject bulb = Shape(PrimitiveType.Sphere, "Bulb", lamp, prefab.transform);
                bulb.transform.localScale = Vector3.one * (row.channel == "all" ? 0.45f : 0.75f);
                prefab.AddComponent<StreamGlow>().Configure(bulb.GetComponent<Renderer>(), "level", row.color, 1f);
                GameObject asset = Prefab(prefab, folder, $"Lamp {row.channel}");
                new GameObject($"Lamps {row.channel}").AddComponent<StreamPool>().Configure(row.channel, asset, null, 4);
                Label(row.label, new Vector3(-6.4f, row.y + 0.75f, 0f), 0.06f);
            }

            new GameObject("Sequencer left").AddComponent<ChannelSequencer>().Configure("left", LeftSteps(), MergeLoop);
            new GameObject("Sequencer right").AddComponent<ChannelSequencer>().Configure("right", RightSteps(), MergeLoop);
            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("4 Merge Split Limit: two sequences merged, split by pitch; a limit of two on the low row, every second stream on the high row",
                    true, "left", "right", "all", "low", "high-all", "high");

            Save(scene, ScenePath(MergeSplitLimit));
        }

        // ---------------------------------------------------------------- the bridge scenes' numbers (5 to 7)

        public static string GraphPath(string name) => $"{PhaseFolder}/Graphs/{name}.controlgraph";

        // 5 Summary Graph

        public const float SummaryLoop = 5f;
        public const float SummaryCountMax = 3f;
        public static readonly Vector2 SummaryIntensity = new(0.2f, 3f);
        public static readonly Vector2 SummarySpeed = new(0f, 4f);
        public static readonly Vector2 SummaryHue = new(0.62f, 0f);
        public const float SummaryBurstCount = 25f;
        public const string CountOutput = "count";
        public const string SpeedOutput = "speed";
        public const string RoomIntensityOutput = "room.intensity";
        public const string RoomColorOutput = "room.color";
        public const string BurstOutput = "burst";

        /// <summary>Three fingers: a slow one for 4 s, a fast zigzag from 1 s to 3 s, a third from 2 s to 3.5 s.</summary>
        public static ScriptedStroke[] SummaryStrokes() => new[]
        {
            new ScriptedStroke(1301, 0.0f, 4.0f, new Vector2(0.32f, 0.35f), new Vector2(0.36f, 0.62f)) { pressure = 0.8f },
            new ScriptedStroke(1302, 1.0f, 2.0f, new Vector2(0.45f, 0.35f), new Vector2(0.6f, 0.62f), new Vector2(0.48f, 0.4f),
                new Vector2(0.64f, 0.6f), new Vector2(0.5f, 0.36f)) { pressure = 1f },
            new ScriptedStroke(1303, 2.0f, 1.5f, new Vector2(0.66f, 0.45f), new Vector2(0.62f, 0.55f)) { pressure = 0.6f },
        };

        // 6 Stream Graphs

        public const float StreamLoop = 8f;
        public const string StreamFields = "place:vector3:fixed, hue:fixed, level:fixed";
        public const int StreamWaveA = 4;
        public const int StreamWaveB = 40;
        public const string EmissionOutput = "emission";
        public const string ColourOutput = "colour";
        public const string IntensityOutput = "intensity";
        public const float StreamGain = 4f;

        /// <summary>The envelope each object plays from its begin: attack, decay, sustain level, sustain, release.</summary>
        public static readonly (float attack, float decay, float level, float sustain, float release) StreamEnvelope = (0.04f, 0.35f, 0.4f, 0.8f, 0.9f);

        /// <summary>A place of the 8 × 5 grid of scene 6.</summary>
        public static Vector3 StreamPlace(int index) => new(-5.6f + 1.6f * (index % 8), 0.4f + 1.05f * (index / 8), 0f);

        /// <summary>
        /// Scene 6: 4 streams of 3 s from 0 s; then 40 of 2.5 s, begun 20 ms apart from 4 s (no
        /// frame holds more than two begins). Values: place (x, y, z), hue, level.
        /// </summary>
        public static SequencerStep[] StreamSteps()
        {
            List<SequencerStep> steps = new();
            for (int i = 0; i < StreamWaveA; i++)
            {
                Vector3 place = StreamPlace(16 + 2 * i + 1);
                steps.Add(new SequencerStep(0.25f * i + 0.005f, 3f, place.x, place.y, place.z, i / (float)StreamWaveA, 1f));
            }
            for (int i = 0; i < StreamWaveB; i++)
            {
                Vector3 place = StreamPlace(i);
                steps.Add(new SequencerStep(4.005f + 0.02f * i, 2.5f, place.x, place.y, place.z, (i * 7 % StreamWaveB) / (float)StreamWaveB,
                    0.5f + 0.5f * (i % 3) / 2f));
            }
            return steps.ToArray();
        }

        // 7 Strand Lanes

        public const int LaneCount = 8;
        public const float LaneLoop = 6f;
        public const float LaneTail = 0.3f;
        public const string LaneFields = "pitch:fixed, level:fixed";
        public const string LaneOutputPattern = "lamp.{i}.glow";
        public static readonly Vector2 LanePitches = new(48f, 72f);
        public static readonly Vector2 LaneHue = new(0f, 0.8f);
        public const float LaneGain = 4f;

        public static string LaneOutput(int lane) => LaneOutputPattern.Replace("{i}", lane.ToString());

        /// <summary>Scene 7: nine streams begun 0.25 s apart, each 3 s long: from 2 s to 3 s, nine at once.</summary>
        public static SequencerStep[] LaneSteps()
        {
            SequencerStep[] steps = new SequencerStep[LaneCount + 1];
            for (int i = 0; i < steps.Length; i++)
                steps[i] = new SequencerStep(0.25f * i + 0.005f, 3f, 48 + 3 * i, 0.55f + 0.05f * (i % 4));
            return steps;
        }
    }
}
