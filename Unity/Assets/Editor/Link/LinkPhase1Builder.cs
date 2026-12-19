using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Midi;
using Sonosthesia.Midi.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.Link.Demos.Editor.LinkDemoUtility;

namespace Sonosthesia.Link.Demos.Editor
{
    /// <summary>
    /// Builds the scenes of Link Phase 1 (plan §5.8) in <c>Assets/Scenes/Link/Phase1</c>. Change
    /// the builder, not the scenes. Each scene connects to the first hub found on the network
    /// unless its <see cref="LinkConnection"/> is set otherwise; the tests give it a scripted hub.
    /// Scenes 3 and 4 use the MIDI section's bridge and Control Channels; the Link package itself
    /// refers to neither.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LinkPhase1Builder
    {
        public const string Menu = "Sonosthesia/Link/Phase 1/";
        public const string Phase = "Phase1";

        public const string ConnectionScene = "1 Connection";
        public const string MidiMonitor = "2 MIDI Monitor";
        public const string NotesFromTheHub = "3 Notes From The Hub";
        public const string PadToSynth = "4 Pad To Synth";
        public const string MusicalTime = "5 Musical Time";
        public const string MockSession = "6 Mock Session";
        public const string Latency = "7 Latency";

        public static readonly string[] SceneNames = { ConnectionScene, MidiMonitor, NotesFromTheHub, PadToSynth, MusicalTime, MockSession, Latency };

        public static string ScenePath(string name) => $"{SceneRoot}/{Phase}/{name}.unity";

        public const int LowestKey = 36;
        public const int KeyCount = 61;
        public const string MidiFeed = "midi/in/*";
        public const string OutputFeed = "midi/out/*";
        public const string NotesChannel = "notes";
        public const string PadChannel = "pad";
        public const float NoteTail = 0.5f;
        public static readonly Vector2 Pitches = new(36f, 96f);

        [MenuItem(Menu + "Create All")]
        public static void CreateAll()
        {
            CreateConnection();
            CreateMidiMonitor();
            CreateNotesFromTheHub();
            CreatePadToSynth();
            CreateMusicalTime();
            CreateMockSession();
            CreateLatency();
        }

        public const string TimeFeed = "live/time";
        public const string StateFeed = "live/state";
        public const string LoopOutput = "midi/out/loopMIDI Port";
        public const string LoopInput = "midi/in/loopMIDI Port";
        public const int Markers = 12;
        public const int Lamps = 8;

        /// <summary>What scene 6 mirrors of the mock's tree (Design §10).</summary>
        public static readonly string[] SessionPaths =
        {
            "song/**", "tracks/*/name", "tracks/*/colour", "tracks/*/mute", "tracks/*/clips/**",
            "tracks/*/devices/*/name", "tracks/*/devices/*/parameters/**"
        };

        // ---------------------------------------------------------------- shared parts

        internal static LinkSceneStatus Status(Camera camera, string caption, LinkConnection connection, LinkKeysDisplay keys = null,
            LinkMidiOutput output = null)
        {
            GameObject status = new("Status");
            status.transform.SetParent(connection.transform, false);
            LinkSceneStatus s = status.AddComponent<LinkSceneStatus>();
            s.Configure(Wrap(caption), Caption(camera), connection, keys, output);
            return s;
        }

        private static LinkKeysDisplay Keys(string folder, Transform parent, Vector3 at, float tilt, MidiInputComponent input, MidiOutputMonitor monitor, Color colour)
        {
            Material white = Lit(folder, "Key White", new Color(0.75f, 0.77f, 0.8f), true);
            Material black = Lit(folder, "Key Black", new Color(0.08f, 0.08f, 0.1f), true);
            GameObject keyboard = new("Keyboard");
            keyboard.transform.SetParent(parent, false);
            keyboard.transform.position = at;
            Renderer[] keys = Keyboard(keyboard.transform, LowestKey, KeyCount, at + new Vector3(-6f, 0f, 0f), at + new Vector3(6f, 0f, 0f), white, black);
            keyboard.transform.rotation = Quaternion.Euler(tilt, 0f, 0f);
            LinkKeysDisplay display = keyboard.AddComponent<LinkKeysDisplay>();
            display.Configure(input, keys, LowestKey, colour, monitor);
            return display;
        }

        private static ControlChannelHub ChannelHub(params ChannelDeclaration[] rows)
        {
            GameObject root = new("Channels");
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Game, true, rows);
            return hub;
        }

        /// <summary>A stream pool of note views along a row: one object per stream of <paramref name="channel"/>.</summary>
        private static StreamPool NotePool(string folder, string channel, Vector3 left, Vector3 right, float hue, float span)
        {
            Material lamp = Lit(folder, "Note", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            GameObject prefab = new("Note");
            GameObject body = Shape(PrimitiveType.Sphere, "Body", lamp, prefab.transform);
            prefab.AddComponent<LinkNoteView>().Configure(body.GetComponent<Renderer>(), left, right, Pitches, hue, span);
            GameObject asset = Prefab(prefab, folder, "Note");
            StreamPool pool = new GameObject("Notes").AddComponent<StreamPool>();
            pool.Configure(channel, asset, null, 16);
            return pool;
        }

        private static void PitchRuler(string folder, Vector3 left, Vector3 right)
        {
            Material guide = Lit(folder, "Guide", new Color(0.3f, 0.32f, 0.36f));
            GameObject ruler = new("Pitch Ruler");
            for (int pitch = (int)Pitches.x; pitch <= Pitches.y; pitch += 12)
            {
                Vector3 at = Vector3.Lerp(left, right, Mathf.InverseLerp(Pitches.x, Pitches.y, pitch));
                GameObject tick = Shape(PrimitiveType.Cube, $"C{pitch / 12 - 1}", guide, ruler.transform);
                tick.transform.position = new Vector3(at.x, at.y - 0.5f, at.z);
                tick.transform.localScale = new Vector3(0.03f, 0.25f, 0.03f);
                Label($"C{pitch / 12 - 1}", new Vector3(at.x, at.y - 0.8f, at.z), 0.07f, TextAnchor.MiddleCenter, ruler.transform);
            }
        }

        // ---------------------------------------------------------------- 1 Connection

        [MenuItem(Menu + ConnectionScene)]
        public static void CreateConnection()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 0.3f, -10f), new Vector3(4f, 0f, 0f));
            Material glow = Lit(folder, "Glow", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);

            LinkConnection connection = Connection();
            GameObject view = new("Connection View");
            view.transform.SetParent(connection.transform, false);
            GameObject orb = Shape(PrimitiveType.Sphere, "Hub", glow, view.transform);
            orb.transform.position = new Vector3(0f, 2.4f, 0f);
            orb.transform.localScale = Vector3.one * 1.2f;
            Label("hub", new Vector3(0f, 1.6f, 0f), 0.08f, TextAnchor.UpperCenter, view.transform);

            Renderer[] markers = new Renderer[Markers];
            TextMesh[] labels = new TextMesh[Markers];
            Transform feeds = new GameObject("Feeds").transform;
            feeds.SetParent(view.transform, false);
            for (int i = 0; i < Markers; i++)
            {
                Vector3 at = new(-5f + (i % 6) * 2f, i < 6 ? 0f : -2.2f, 0f);
                GameObject marker = Shape(PrimitiveType.Cube, $"Feed {i}", glow, feeds);
                marker.transform.position = at;
                marker.transform.localScale = new Vector3(1.2f, 0.5f, 0.3f);
                markers[i] = marker.GetComponent<Renderer>();
                labels[i] = Label("", at + new Vector3(0f, -0.4f, 0f), 0.05f, TextAnchor.UpperCenter, marker.transform.parent);
                labels[i].name = $"Feed {i} Label";
            }
            TextMesh hubs = Label("", new Vector3(-6.5f, -3.8f, 0f), 0.07f, TextAnchor.UpperLeft, view.transform);
            hubs.name = "Hubs Found";
            view.AddComponent<LinkConnectionView>().Configure(connection, orb.GetComponent<Renderer>(), markers, labels, hubs);

            Status(camera, "1 Connection: the hub (bright when connected) and each of its feeds: blue for events, green for time, " +
                           "orange for state; bright when this client subscribes, dim when off. Below, the hubs that discovery found. " +
                           "Start the hub, or stop it to see the client wait and come back.", connection);
            Save(scene, ScenePath(ConnectionScene));
        }

        // ---------------------------------------------------------------- 2 MIDI Monitor

        [MenuItem(Menu + MidiMonitor)]
        public static void CreateMidiMonitor()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 7f, -7.5f), new Vector3(50f, 0f, 0f));

            LinkConnection connection = Connection();
            GameObject inputObject = new("MIDI In");
            inputObject.transform.SetParent(connection.transform, false);
            LinkMidiInput input = inputObject.AddComponent<LinkMidiInput>();
            input.Feed = MidiFeed;

            LinkKeysDisplay display = Keys(folder, connection.transform, Vector3.zero, 0f, input, null, new Color(0.3f, 0.75f, 1f));
            Status(camera, "2 MIDI Monitor: the keys light as the messages of midi/in/* arrive from the hub. " +
                           "Play a keyboard into the hub, or turn on its test pattern.", connection, display);
            Save(scene, ScenePath(MidiMonitor));
        }

        // ---------------------------------------------------------------- 3 Notes From The Hub

        [MenuItem(Menu + NotesFromTheHub)]
        public static void CreateNotesFromTheHub()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 3.8f, -8f), new Vector3(16f, 0f, 0f));
            MidiNoteSchema.EnsureRegistered();
            ChannelHub(new ChannelDeclaration(NotesChannel, MidiNoteSchema.Name, tail: NoteTail));

            LinkConnection connection = Connection();
            GameObject inputObject = new("MIDI In");
            inputObject.transform.SetParent(connection.transform, false);
            LinkMidiInput input = inputObject.AddComponent<LinkMidiInput>();
            input.Feed = MidiFeed;
            new GameObject("Note Source").AddComponent<MidiNoteSource>().Configure(NotesChannel, input, MidiNoteDecoderSettings.Plain);

            Vector3 left = new(-6f, 0.6f, 0f), right = new(6f, 0.6f, 0f);
            PitchRuler(folder, left, right);
            NotePool(folder, NotesChannel, left, right, 0.55f, -0.5f);

            Status(camera, "3 Notes From The Hub: the notes of midi/in/* become streams of the control channel 'notes' " +
                           "through the MIDI section's bridge (plain MIDI; set the Note Source to MPE for an MPE controller). " +
                           "Each has an object: pitch and bend move it, velocity lifts it, pressure sizes it. " +
                           "Play into the hub, or turn on its test pattern.", connection);
            Save(scene, ScenePath(NotesFromTheHub));
        }

        // ---------------------------------------------------------------- 4 Pad To Synth

        public static readonly Vector3 PadSize = new(12f, 0.1f, 5f);
        public static readonly Vector2 PadPitches = new(48f, 72f);
        public const float PadLoop = 6f;

        /// <summary>Three scripted fingers, in viewport coordinates, while no one touches.</summary>
        public static ScriptedStroke[] PadStrokes() => new[]
        {
            new ScriptedStroke(1301, 0.0f, 2.5f, new Vector2(0.32f, 0.3f), new Vector2(0.38f, 0.36f), new Vector2(0.35f, 0.47f)) { pressure = 1f },
            new ScriptedStroke(1302, 0.8f, 2.4f, new Vector2(0.55f, 0.4f), new Vector2(0.55f, 0.45f), new Vector2(0.62f, 0.36f)) { pressure = 0.7f },
            new ScriptedStroke(1303, 3.0f, 2.5f, new Vector2(0.68f, 0.46f), new Vector2(0.45f, 0.32f)) { pressure = 0.5f },
        };

        /// <summary>From <c>pad</c> (pointer) to <c>notes</c> (note): pitch across, slide up the pad, pressure as pressed.</summary>
        public static MapAssignment[] PadAssignments() => new[]
        {
            MapAssignment.FromField("pitch", "position.x").Range(0f, 1f, PadPitches.x, PadPitches.y),
            MapAssignment.FromField("slide", "position.y").Range(0f, 1f, 0f, 1f),
            MapAssignment.FromField("pressure", "pressure"),
            MapAssignment.FromConstant("velocity", 0.8f),
        };

        [MenuItem(Menu + PadToSynth)]
        public static void CreatePadToSynth()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 12f, -11f), new Vector3(48f, 0f, 0f));
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material dotMaterial = Lit(folder, "Dot", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            MidiNoteSchema.EnsureRegistered();
            ControlChannelHub hub = ChannelHub(
                new ChannelDeclaration(PadChannel, ChannelSchemas.PointerName, tail: 0.2f),
                new ChannelDeclaration(NotesChannel, MidiNoteSchema.Name, tail: NoteTail));
            GameObject map = new("Map");
            map.transform.SetParent(hub.transform, false);
            map.AddComponent<ChannelMap>().Configure(PadChannel, NotesChannel, PadAssignments());

            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad";
            pad.transform.position = new Vector3(0f, 0f, -2f);
            pad.transform.localScale = PadSize;
            pad.GetComponent<Renderer>().sharedMaterial = padMaterial;

            GameObject dot = new("Dot");
            GameObject ball = Shape(PrimitiveType.Sphere, "Ball", dotMaterial, dot.transform);
            ball.transform.localScale = Vector3.one * 0.3f;
            dot.AddComponent<LinkPointerDot>().Configure(ball.GetComponent<Renderer>(), new Color(0.85f, 0.9f, 1f));
            GameObject dotPrefab = Prefab(dot, folder, "Dot");
            new GameObject("Dots").AddComponent<StreamPool>().Configure(PadChannel, dotPrefab, null, 4);

            GameObject source = new("Pointer Source");
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            script.Configure(PadStrokes(), PadLoop, true, camera, live, 2f);
            source.AddComponent<PointerChannelSource>().ConfigureCollider(PadChannel, pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);

            Vector3 left = new(-6f, 0.6f, 2f), right = new(6f, 0.6f, 2f);
            NotePool(folder, NotesChannel, left, right, 0.1f, 0.5f);

            LinkConnection connection = Connection();
            GameObject outputObject = new("MIDI Out");
            outputObject.transform.SetParent(connection.transform, false);
            LinkMidiOutput output = outputObject.AddComponent<LinkMidiOutput>();
            output.Feed = OutputFeed;
            MidiOutputMonitor monitor = outputObject.AddComponent<MidiOutputMonitor>();
            monitor.Configure(output);
            new GameObject("Note Output").AddComponent<MidiNoteOutput>().Configure(NotesChannel, monitor, MidiNoteEncoderSettings.Mpe);
            LinkKeysDisplay sent = Keys(folder, connection.transform, new Vector3(0f, 0f, 4.6f), -20f, null, monitor, new Color(1f, 0.6f, 0.25f));

            Status(camera, "4 Pad To Synth: press on the pad. Each touch becomes a note (pitch across, slide up the pad, pressure as pressed) " +
                           "and is played out as MPE through the hub, on midi/out/* (its first output; name one on MIDI Out). " +
                           "The keys show what was sent. Three scripted fingers play when no one touches.", connection, sent, output);
            Save(scene, ScenePath(PadToSynth));
        }

        // ---------------------------------------------------------------- 5 Musical Time

        internal static LinkClock Clock(LinkConnection connection)
        {
            GameObject o = new("Clock");
            o.transform.SetParent(connection.transform, false);
            LinkClock clock = o.AddComponent<LinkClock>();
            clock.Feed = TimeFeed;
            return clock;
        }

        [MenuItem(Menu + MusicalTime)]
        public static void CreateMusicalTime()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 0.3f, -10f), new Vector3(2f, 0f, 0f));
            Material glow = Lit(folder, "Glow", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material face = Lit(folder, "Dial", new Color(0.16f, 0.17f, 0.2f), smoothness: 0.3f);
            Material handMaterial = Lit(folder, "Hand", new Color(0.9f, 0.9f, 0.95f));

            LinkConnection connection = Connection();
            LinkClock clock = Clock(connection);

            GameObject display = new("Beat Display");
            GameObject dial = Shape(PrimitiveType.Cylinder, "Dial", face, display.transform);
            dial.transform.position = new Vector3(-3.5f, 1f, 0.2f);
            dial.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            dial.transform.localScale = new Vector3(3.6f, 0.05f, 3.6f);
            Transform hand = new GameObject("Hand").transform;
            hand.SetParent(display.transform, false);
            hand.position = new Vector3(-3.5f, 1f, 0f);
            GameObject needle = Shape(PrimitiveType.Cube, "Needle", handMaterial, hand);
            needle.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            needle.transform.localScale = new Vector3(0.08f, 1.6f, 0.05f);

            Renderer[] lamps = new Renderer[Lamps];
            for (int i = 0; i < Lamps; i++)
            {
                GameObject lamp = Shape(PrimitiveType.Sphere, $"Beat {i + 1}", glow, display.transform);
                lamp.transform.position = new Vector3(-5.25f + i * 1.5f, -2.3f, 0f);
                lamp.transform.localScale = Vector3.one * (i == 0 ? 0.9f : 0.7f);
                lamps[i] = lamp.GetComponent<Renderer>();
            }
            TextMesh position = Label("", new Vector3(-0.8f, 2.4f, 0f), 0.14f, TextAnchor.UpperLeft, display.transform);
            position.name = "Position";
            TextMesh tempo = Label("", new Vector3(-0.8f, 1.5f, 0f), 0.09f, TextAnchor.UpperLeft, display.transform);
            tempo.name = "Tempo";
            TextMesh next = Label("", new Vector3(-0.8f, 0.8f, 0f), 0.07f, TextAnchor.UpperLeft, display.transform);
            next.name = "Next";
            display.AddComponent<LinkBeatDisplay>().Configure(clock, lamps, hand, position, tempo, next);

            Status(camera, "5 Musical Time: the time of live/time, evaluated each frame from its segments: a lamp per beat, " +
                           "a hand round once a bar, the tempo and signature, and the next change before it comes. " +
                           "Run the mock (link-mock); or run the hub with --test-pattern --clock-port \"Link Test Pattern\" " +
                           "and set Clock's feed to time/midi-clock/*.", connection);
            Save(scene, ScenePath(MusicalTime));
        }

        // ---------------------------------------------------------------- 6 Mock Session

        public const float CellWidth = 2.2f;

        internal static GameObject CellPrefab(string folder, Material glow)
        {
            GameObject root = new("Clip Cell");
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(CellWidth, 0.8f, 0.2f);
            body.GetComponent<Renderer>().sharedMaterial = glow;
            TextMesh label = Label("", new Vector3(0f, 0f, -0.15f), 0.05f, TextAnchor.MiddleCenter, root.transform);
            label.color = Color.white;
            return Prefab(root, folder, "Clip Cell");
        }

        internal static GameObject BarPrefab(string folder, Material frameMaterial, Material glow)
        {
            GameObject root = new("Parameter Bar");
            GameObject frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
            frame.name = "Frame";
            frame.transform.SetParent(root.transform, false);
            frame.transform.localScale = new Vector3(CellWidth, 0.36f, 0.1f);
            frame.GetComponent<Renderer>().sharedMaterial = frameMaterial;
            GameObject fill = Shape(PrimitiveType.Cube, "Fill", glow, root.transform);
            fill.transform.localPosition = new Vector3(0f, 0f, -0.04f);
            fill.transform.localScale = new Vector3(CellWidth, 0.3f, 0.06f);
            TextMesh label = Label("", new Vector3(-CellWidth * 0.48f, 0f, -0.1f), 0.035f, TextAnchor.MiddleLeft, root.transform);
            label.color = Color.white;
            return Prefab(root, folder, "Parameter Bar");
        }

        internal static GameObject HeaderPrefab(string folder)
        {
            TextMesh label = Label("", Vector3.zero, 0.07f, TextAnchor.LowerCenter);
            label.name = "Track Header";
            return Prefab(label.gameObject, folder, "Track Header");
        }

        [MenuItem(Menu + MockSession)]
        public static void CreateMockSession()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, -1.2f, -10.5f), new Vector3(0f, 0f, 0f));
            Material glow = Lit(folder, "Glow", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material frameMaterial = Lit(folder, "Bar Frame", new Color(0.12f, 0.12f, 0.15f));
            GameObject cell = CellPrefab(folder, glow);
            GameObject bar = BarPrefab(folder, frameMaterial, glow);
            GameObject header = HeaderPrefab(folder);

            LinkConnection connection = Connection();
            LinkClock clock = Clock(connection);
            GameObject mirrorObject = new("Session State");
            mirrorObject.transform.SetParent(connection.transform, false);
            LinkStateMirror mirror = mirrorObject.AddComponent<LinkStateMirror>();
            mirror.Feed = StateFeed;
            mirror.Paths = SessionPaths;

            GameObject grid = new("Session Grid");
            grid.transform.position = new Vector3(-3.9f, 1.6f, 0f);
            grid.AddComponent<LinkSessionGrid>().Configure(mirror, clock, camera, cell, bar, header);

            Status(camera, "6 Mock Session: the session of live/state as a grid: a column per track, a cell per clip slot " +
                           "(lit while it plays, blinking when triggered, pulsing on the beat of live/time), and its devices' parameters. " +
                           "Click a clip to launch it at the next bar; drag a bar to set its parameter. What is shown changes only " +
                           "when the state comes back. Run the mock: link-mock (in Link/, cargo run -p link-mock).", connection);
            Save(scene, ScenePath(MockSession));
        }

        // ---------------------------------------------------------------- 7 Latency

        public const float LatencyWidth = 10f;

        /// <summary>The rows of <see cref="LinkLatencyView"/>, on a scale from 10 µs to 100 ms (Phase 1 scene 7, Phase 2 scene 4).</summary>
        internal static LinkLatencyView LatencyRows(string folder, LinkConnection connection, LinkLoopProbe probe, LinkEffectProbe effect)
        {
            Material track = Lit(folder, "Guide", new Color(0.3f, 0.32f, 0.36f));
            Material median = Lit(folder, "Median", new Color(0.3f, 0.75f, 1f));
            Material mark = Lit(folder, "Mark", new Color(1f, 0.6f, 0.25f));
            Material worst = Lit(folder, "Worst", new Color(1f, 0.25f, 0.25f));
            GameObject view = new("Delays");
            view.transform.position = new Vector3(-4f, 2f, 0f);
            int rows = LinkLatencyView.Rows;
            Transform[] medians = new Transform[rows], p99s = new Transform[rows], worsts = new Transform[rows];
            TextMesh[] values = new TextMesh[rows];
            for (int i = 0; i < rows; i++)
            {
                Transform row = new GameObject(LinkLatencyView.RowNames[i]).transform;
                row.SetParent(view.transform, false);
                row.localPosition = new Vector3(0f, -i * 1.1f, 0f);
                Label(LinkLatencyView.RowNames[i], row.position + new Vector3(-0.3f, 0.2f, 0f), 0.06f, TextAnchor.UpperRight, row);
                GameObject guide = Shape(PrimitiveType.Cube, "Scale", track, row);
                guide.transform.localPosition = new Vector3(LatencyWidth * 0.5f, 0f, 0.05f);
                guide.transform.localScale = new Vector3(LatencyWidth, 0.04f, 0.04f);
                medians[i] = Shape(PrimitiveType.Cube, "Median", median, row).transform;
                medians[i].localScale = new Vector3(0.01f, 0.3f, 0.1f);
                p99s[i] = Shape(PrimitiveType.Cube, "P99", mark, row).transform;
                p99s[i].localScale = new Vector3(0.05f, 0.4f, 0.12f);
                worsts[i] = Shape(PrimitiveType.Cube, "Worst", worst, row).transform;
                worsts[i].localScale = new Vector3(0.05f, 0.5f, 0.12f);
                values[i] = Label("", row.position + new Vector3(0f, -0.25f, 0f), 0.045f, TextAnchor.UpperLeft, row);
                values[i].name = "Value";
            }
            string[] ticks = { "10 µs", "100 µs", "1 ms", "10 ms", "100 ms" };
            for (int t = 0; t < ticks.Length; t++)
            {
                float x = t / 4f * LatencyWidth;
                Label(ticks[t], view.transform.position + new Vector3(x, 0.75f, 0f), 0.05f, TextAnchor.LowerCenter, view.transform);
                GameObject tick = Shape(PrimitiveType.Cube, "Tick " + ticks[t], track, view.transform);
                tick.transform.localPosition = new Vector3(x, -(rows - 1) * 0.55f, 0.1f);
                tick.transform.localScale = new Vector3(0.015f, rows * 1.1f + 0.2f, 0.015f);
            }
            LinkLatencyView latency = view.AddComponent<LinkLatencyView>();
            latency.Configure(connection, probe, medians, p99s, worsts, values, LatencyWidth, effect);
            return latency;
        }

        [MenuItem(Menu + Latency)]
        public static void CreateLatency()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, -0.6f, -10f), new Vector3(0f, 0f, 0f));
            LinkConnection connection = Connection();
            GameObject outputObject = new("Loop Out");
            outputObject.transform.SetParent(connection.transform, false);
            LinkMidiOutput output = outputObject.AddComponent<LinkMidiOutput>();
            output.Feed = LoopOutput;
            GameObject inputObject = new("Loop In");
            inputObject.transform.SetParent(connection.transform, false);
            LinkMidiInput input = inputObject.AddComponent<LinkMidiInput>();
            input.Feed = LoopInput;
            LinkLoopProbe probe = new GameObject("Loop Probe").AddComponent<LinkLoopProbe>();
            probe.transform.SetParent(connection.transform, false);
            probe.Configure(output, input);

            LatencyRows(folder, connection, probe, null);

            Status(camera, "7 Latency: the delays the client measures over its last second (round trip, a message's age at arrival " +
                           "and when the frame reads it, a command's answer) and the loop: a note sent to midi/out/loopMIDI Port every " +
                           "quarter second and read back on midi/in/loopMIDI Port, through a loopback driver (loopMIDI; the owner's " +
                           "to install). Bar: median; marks: 99th percentile and worst; scale from 10 µs to 100 ms.", connection, null, output);
            Save(scene, ScenePath(Latency));
        }
    }
}
