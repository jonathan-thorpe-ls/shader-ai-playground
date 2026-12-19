using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.Link.Demos.Editor.LinkDemoUtility;
using P1 = Sonosthesia.Link.Demos.Editor.LinkPhase1Builder;

namespace Sonosthesia.Link.Demos.Editor
{
    /// <summary>
    /// Builds the scenes of Link Phase 2 (plan §5.12) in <c>Assets/Scenes/Link/Phase2</c>: the
    /// session, the time and the clips of a set open in Live, through the device and the Remote
    /// Script, and the delays through Live. Each runs on the mock of Live too (link-mock), which
    /// publishes the same tree (LiveSession). Change the builder, not the scenes. Each scene
    /// connects to the first hub found unless its <see cref="LinkConnection"/> is set otherwise;
    /// the tests give it a scripted hub.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LinkPhase2Builder
    {
        public const string Menu = "Sonosthesia/Link/Phase 2/";
        public const string Phase = "Phase2";

        public const string LiveSession = "1 Live Session";
        public const string LiveTime = "2 Live Time";
        public const string ClipNotes = "3 Clip Notes";
        public const string LiveLatency = "4 Live Latency";

        public static readonly string[] SceneNames = { LiveSession, LiveTime, ClipNotes, LiveLatency };

        public static string ScenePath(string name) => $"{SceneRoot}/{Phase}/{name}.unity";

        public const string TimeFeed = P1.TimeFeed;
        public const string StateFeed = P1.StateFeed;
        /// <summary>The hub's own virtual ports (on the Mac): Live plays into the first and hears the second.</summary>
        public const string LoopOutput = "midi/out/Link Hub";
        public const string LoopInput = "midi/in/Link Hub";
        /// <summary>The node scene 4 sets to time a command to its effect.</summary>
        public const string EffectNode = "tracks/0/mute";

        /// <summary>What scene 1 mirrors: the song, the tracks' clips and parameters, and the tracks for their stop.</summary>
        public static readonly string[] SessionPaths =
        {
            "song/**", "tracks/*", "tracks/*/name", "tracks/*/colour", "tracks/*/mute", "tracks/*/clips/*", "tracks/*/clips/*/has_clip",
            "tracks/*/clips/*/name", "tracks/*/clips/*/colour", "tracks/*/clips/*/playing", "tracks/*/clips/*/triggered",
            "tracks/*/clips/*/start_beat", "tracks/*/devices/*/name", "tracks/*/devices/*/parameters/**"
        };

        /// <summary>What scene 2 mirrors.</summary>
        public static readonly string[] SourcePaths = { "song/**", "names/**", "source/**" };

        /// <summary>What scene 3 mirrors: the tracks' kinds and slots, and the clips with their notes and loops.</summary>
        public static readonly string[] NotesPaths =
        {
            "source/output_offset", "tracks/*/name", "tracks/*/colour", "tracks/*/type", "tracks/*/playing_slot", "tracks/*/fired_slot",
            "tracks/*/clips/*/notes", "tracks/*/clips/*/start_beat", "tracks/*/clips/*/looping", "tracks/*/clips/*/loop_start",
            "tracks/*/clips/*/loop_end", "tracks/*/clips/*/length"
        };

        /// <summary>What scene 4 mirrors: the node it sets.</summary>
        public static readonly string[] EffectPaths = { "tracks/*/mute" };

        [MenuItem(Menu + "Create All")]
        public static void CreateAll()
        {
            CreateLiveSession();
            CreateLiveTime();
            CreateClipNotes();
            CreateLiveLatency();
        }

        private static LinkStateMirror Mirror(LinkConnection connection, string name, string[] paths)
        {
            GameObject o = new(name);
            o.transform.SetParent(connection.transform, false);
            LinkStateMirror mirror = o.AddComponent<LinkStateMirror>();
            mirror.Feed = StateFeed;
            mirror.Paths = paths;
            return mirror;
        }

        // ---------------------------------------------------------------- 1 Live Session

        [MenuItem(Menu + LiveSession)]
        public static void CreateLiveSession()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(5.2f, -2.6f, -14f), new Vector3(0f, 0f, 0f));
            Material glow = Lit(folder, "Glow", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material frameMaterial = Lit(folder, "Bar Frame", new Color(0.12f, 0.12f, 0.15f));
            GameObject cell = P1.CellPrefab(folder, glow);
            GameObject bar = P1.BarPrefab(folder, frameMaterial, glow);
            GameObject header = P1.HeaderPrefab(folder);

            LinkConnection connection = Connection();
            LinkClock clock = P1.Clock(connection);
            LinkStateMirror mirror = Mirror(connection, "Session State", SessionPaths);

            GameObject grid = new("Session Grid");
            grid.transform.position = new Vector3(-3.9f, 2.6f, 0f);
            grid.AddComponent<LinkSessionGrid>().Configure(mirror, clock, camera, cell, bar, header);

            P1.Status(camera, "1 Live Session: the set open in Live as a grid (its first eight tracks and slots): a cell per clip slot, " +
                              "lit while it plays, blinking with the beats left to its start while triggered, pulsing on the beat of live/time; " +
                              "and the first parameters of each track's devices. Click a clip to launch it, the clip that plays to stop its " +
                              "track; drag a bar to set its parameter. What is shown changes only when Live tells it. Needs Live with the " +
                              "Link device (and the Remote Script for a large set), or the mock: link-mock.", connection);
            Save(scene, ScenePath(LiveSession));
        }

        // ---------------------------------------------------------------- 2 Live Time

        [MenuItem(Menu + LiveTime)]
        public static void CreateLiveTime()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, -0.4f, -11f), new Vector3(2f, 0f, 0f));
            Material glow = Lit(folder, "Glow", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material face = Lit(folder, "Dial", new Color(0.16f, 0.17f, 0.2f), smoothness: 0.3f);
            Material handMaterial = Lit(folder, "Hand", new Color(0.9f, 0.9f, 0.95f));

            LinkConnection connection = Connection();
            LinkClock clock = P1.Clock(connection);
            LinkStateMirror mirror = Mirror(connection, "Source State", SourcePaths);

            GameObject display = new("Beat Display");
            GameObject dial = Shape(PrimitiveType.Cylinder, "Dial", face, display.transform);
            dial.transform.position = new Vector3(-3.5f, 1.4f, 0.2f);
            dial.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            dial.transform.localScale = new Vector3(3.2f, 0.05f, 3.2f);
            Transform hand = new GameObject("Hand").transform;
            hand.SetParent(display.transform, false);
            hand.position = new Vector3(-3.5f, 1.4f, 0f);
            GameObject needle = Shape(PrimitiveType.Cube, "Needle", handMaterial, hand);
            needle.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            needle.transform.localScale = new Vector3(0.08f, 1.4f, 0.05f);
            Renderer[] lamps = new Renderer[P1.Lamps];
            for (int i = 0; i < P1.Lamps; i++)
            {
                GameObject lamp = Shape(PrimitiveType.Sphere, $"Beat {i + 1}", glow, display.transform);
                lamp.transform.position = new Vector3(-5.25f + i * 1.5f, -1.2f, 0f);
                lamp.transform.localScale = Vector3.one * (i == 0 ? 0.8f : 0.6f);
                lamps[i] = lamp.GetComponent<Renderer>();
            }
            TextMesh position = Label("", new Vector3(-0.8f, 2.8f, 0f), 0.14f, TextAnchor.UpperLeft, display.transform);
            position.name = "Position";
            TextMesh tempo = Label("", new Vector3(-0.8f, 1.9f, 0f), 0.09f, TextAnchor.UpperLeft, display.transform);
            tempo.name = "Tempo";
            TextMesh next = Label("", new Vector3(-0.8f, 1.2f, 0f), 0.07f, TextAnchor.UpperLeft, display.transform);
            next.name = "Next";
            display.AddComponent<LinkBeatDisplay>().Configure(clock, lamps, hand, position, tempo, next);

            GameObject sourceView = new("Source View");
            TextMesh source = Label("", new Vector3(-5.5f, -2.0f, 0f), 0.06f, TextAnchor.UpperLeft, sourceView.transform);
            source.name = "Source";
            TextMesh song = Label("", new Vector3(0.5f, -2.0f, 0f), 0.06f, TextAnchor.UpperLeft, sourceView.transform);
            song.name = "Song";
            sourceView.AddComponent<LinkSourceView>().Configure(mirror, source, song);

            P1.Status(camera, "2 Live Time: Live's time from live/time: a lamp per beat, a hand round once a bar, bar and beat, tempo and " +
                              "signature, and what Live announces before it comes (a triggered scene's tempo or signature, the loop's jump). " +
                              "Below, from live/state: who tells it, the audio buffer and when Live's MIDI output reaches the hub after the " +
                              "beat, the launch quantisation, the loop, the scale and the locators. Needs Live with the Link device, or the mock.",
                connection);
            Save(scene, ScenePath(LiveTime));
        }

        // ---------------------------------------------------------------- 3 Clip Notes

        public const float NotesWidth = 12f;

        [MenuItem(Menu + ClipNotes)]
        public static void CreateClipNotes()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(4.6f, -2.6f, -11.5f), new Vector3(0f, 0f, 0f));
            Material glow = Lit(folder, "Glow", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material guide = Lit(folder, "Guide", new Color(0.3f, 0.32f, 0.36f));

            LinkConnection connection = Connection();
            LinkClock clock = P1.Clock(connection);
            LinkStateMirror mirror = Mirror(connection, "Clip State", NotesPaths);

            GameObject note = new("Clip Note");
            Shape(PrimitiveType.Cube, "Body", glow, note.transform);
            GameObject notePrefab = Prefab(note, folder, "Clip Note");
            TextMesh lane = Label("", Vector3.zero, 0.06f, TextAnchor.MiddleRight);
            lane.name = "Lane Label";
            GameObject lanePrefab = Prefab(lane.gameObject, folder, "Lane Label");

            GameObject roll = new("Clip Notes");
            roll.transform.position = new Vector3(0f, 1.5f, 0f);
            LinkClipNotes notes = roll.AddComponent<LinkClipNotes>();
            notes.Configure(mirror, clock, notePrefab, lanePrefab);
            // The line that is now: a beat from the left of eight ahead and one behind.
            GameObject now = Shape(PrimitiveType.Cube, "Now", guide, roll.transform);
            now.transform.localPosition = new Vector3(0f, -3f, 0.1f);
            now.transform.localScale = new Vector3(0.03f, 7.4f, 0.03f);

            P1.Status(camera, "3 Clip Notes: a lane per MIDI track (the first six), with the notes of the clip that plays coming towards " +
                              "the line of now and lit while they sound; a triggered clip's notes come in, dimmer, from where it will start. " +
                              "Live tells a clip's notes only while it plays or is triggered. A clip already playing when the scene connects " +
                              "is placed from the moment it was seen. Needs Live with the Link device, or the mock.", connection);
            Save(scene, ScenePath(ClipNotes));
        }

        // ---------------------------------------------------------------- 4 Live Latency

        [MenuItem(Menu + LiveLatency)]
        public static void CreateLiveLatency()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, -1.0f, -10.5f), new Vector3(0f, 0f, 0f));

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

            LinkStateMirror mirror = Mirror(connection, "Effect State", EffectPaths);
            LinkEffectProbe effect = new GameObject("Effect Probe").AddComponent<LinkEffectProbe>();
            effect.transform.SetParent(connection.transform, false);
            effect.Configure(mirror, EffectNode);

            P1.LatencyRows(folder, connection, probe, effect);

            P1.Status(camera, "4 Live Latency: the client's delays, and two through Live. Loop: a note sent every quarter second to " +
                              "midi/out/Link Hub (the hub's own port, which a track of Live takes as its input and monitors) and read back " +
                              "on midi/in/Link Hub (the track's output). Command to effect: tracks/0/mute set back and forth each second, " +
                              "until Live tells the change. Run the hub with --inputs \"Link Hub\" --outputs \"Link Hub\". Bar: median; " +
                              "marks: 99th percentile and worst; scale from 10 µs to 100 ms.", connection, null, output);
            Save(scene, ScenePath(LiveLatency));
        }
    }
}
