using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Midi.Channels;
using Sonosthesia.Midi.Ports;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.Midi.Demos.Editor.MidiDemoUtility;

namespace Sonosthesia.Midi.Demos.Editor
{
    /// <summary>
    /// Builds the five scenes of MIDI Phase 1 (plan §5.6) under <c>Assets/Scenes/MIDI/Phase1</c>,
    /// with their materials and prefabs. Each plays a scripted pattern by default and a local port
    /// when one is named on its <c>MIDI In/Port</c> (or <c>MIDI Out/Port</c>). Change the builder,
    /// not the scene.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class MidiPhase1Builder
    {
        public const string Phase = "Phase1";
        private const string Menu = "Sonosthesia/MIDI/Phase 1/";

        public const string Monitor = "1 Monitor";
        public const string MpeNotes = "2 MPE Notes";
        public const string NotesAsStreams = "3 Notes As Streams";
        public const string PadToNotes = "4 Pad To Notes";
        public const string Through = "5 Through";

        public static readonly string[] SceneNames = { Monitor, MpeNotes, NotesAsStreams, PadToNotes, Through };

        public static string PhaseFolder => $"{SceneRoot}/{Phase}";
        public static string ScenePath(string name) => $"{PhaseFolder}/{name}.unity";

        /// <summary>The loop of every pattern, in seconds.</summary>
        public const float Loop = 8f;
        public const int LowestKey = 36;
        public const int KeyCount = 61;
        public static readonly Vector2 Pitches = new(36f, 96f);
        public static readonly Vector3 RowLeft = new(-6f, 0.6f, 2.5f);
        public static readonly Vector3 RowRight = new(6f, 0.6f, 2.5f);
        public const float NoteTail = 0.5f;

        [MenuItem(Menu + "Create All")]
        public static void CreateAll()
        {
            CreateMonitor();
            CreateMpeNotes();
            CreateNotesAsStreams();
            CreatePadToNotes();
            CreateThrough();
        }

        // ---------------------------------------------------------------- patterns

        /// <summary>
        /// Scene 1's pattern, plain MIDI on two channels: chords on channel 1 under a modulation
        /// wheel that rises and falls, a line on channel 2 that bends and is pressed, and one held
        /// note on channel 1 given polyphonic pressure.
        /// </summary>
        public static List<MidiPatternStep> KeyboardPattern()
        {
            MidiPattern pattern = new();
            int[][] chords = { new[] { 48, 52, 55 }, new[] { 53, 57, 60 }, new[] { 55, 59, 62 }, new[] { 48, 52, 55, 60 } };
            for (int c = 0; c < chords.Length; c++)
                foreach (int key in chords[c])
                    pattern.Note(c * 2f, 1.8f, 0, key, 0.55f + 0.1f * c);
            pattern.ControlRamp(0f, 3.5f, 0, 1, 0, 127, 24).ControlRamp(4f, 3.5f, 0, 1, 127, 0, 24);
            int[] line = { 72, 74, 76, 79, 77, 76, 74, 72 };
            for (int n = 0; n < line.Length; n++)
                pattern.Note(n * 1f + 0.5f, 0.45f, 1, line[n], 0.8f, 0.6f);
            pattern.BendRamp(2.55f, 0.35f, 1, 0f, 2f).BendRamp(3.0f, 0.3f, 1, 2f, 0f);
            pattern.BendRamp(6.55f, 0.35f, 1, 0f, -1f).BendRamp(6.95f, 0.3f, 1, -1f, 0f);
            pattern.PressureRamp(0.5f, 3f, 1, 0f, 1f, 24).PressureRamp(4f, 3f, 1, 1f, 0f, 24);
            pattern.Note(5f, 2.5f, 0, 84, 0.7f);
            for (int s = 0; s <= 10; s++)
                pattern.PolyPressure(5.1f + s * 0.2f, 0, 84, s <= 5 ? s / 5f : (10 - s) / 5f);
            return pattern.ToList();
        }

        /// <summary>
        /// The MPE pattern of scenes 2, 3 and 5: the MPE configuration (lower zone, 15 members),
        /// then six notes on members 2 to 7, overlapping, each with its own glide, pressure and slide.
        /// </summary>
        public static List<MidiPatternStep> MpePattern()
        {
            return new MidiPattern()
                .MpeConfiguration(0f, 0, 15)
                .MpeNote(0.1f, 3.0f, 1, 48, 0.9f, bendTo: 7f, pressurePeak: 1f, slideFrom: 0.1f, slideTo: 0.9f)
                .MpeNote(0.6f, 2.5f, 2, 60, 0.7f, bendTo: -2f, pressurePeak: 0.6f)
                .MpeNote(1.2f, 2.0f, 3, 64, 0.6f, bendTo: 0.5f, pressurePeak: 0.9f, slideFrom: 0.9f, slideTo: 0.2f)
                .MpeNote(3.4f, 3.0f, 4, 67, 0.8f, bendTo: 5f, pressurePeak: 0.8f)
                .MpeNote(4.0f, 2.5f, 5, 72, 0.5f, bendTo: -12f, pressurePeak: 1f, slideFrom: 0.5f, slideTo: 0f)
                .MpeNote(5.0f, 2.5f, 6, 55, 1.0f, bendTo: 0f, pressurePeak: 0.5f, slideFrom: 0f, slideTo: 1f)
                .ToList();
        }

        // ---------------------------------------------------------------- shared parts

        /// <summary>Breaks a caption into lines of at most <paramref name="width"/> characters, at spaces.</summary>
        public static string Wrap(string text, int width = 120)
        {
            System.Text.StringBuilder builder = new();
            int line = 0;
            foreach (string word in text.Split(' '))
            {
                if (line > 0 && line + 1 + word.Length > width)
                {
                    builder.Append('\n');
                    line = 0;
                }
                else if (line > 0)
                {
                    builder.Append(' ');
                    line++;
                }
                builder.Append(word);
                line += word.Length;
            }
            return builder.ToString();
        }

        /// <summary>The status text, held by the camera at its top left so that it never meets the scene.</summary>
        private static TextMesh Caption(Camera camera, string text)
        {
            const float distance = 2f;
            float halfHeight = distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfWidth = halfHeight * 16f / 9f;
            TextMesh label = Label(text, Vector3.zero, 0.0075f, TextAnchor.UpperLeft, camera.transform);
            label.name = "Status Text";
            label.transform.localPosition = new Vector3(-halfWidth * 0.96f, halfHeight * 0.95f, distance);
            label.transform.localRotation = Quaternion.identity;
            return label;
        }

        private static void Status(Camera camera, string caption, MidiInputComponent input, MidiPortInput port, MidiOutputMonitor monitor,
            MidiPortOutput portOut)
        {
            new GameObject("Status").AddComponent<MidiSceneStatus>()
                .Configure(Wrap(caption), Caption(camera, Wrap(caption)), input, port, monitor, portOut);
        }

        /// <summary>
        /// A keyboard at <paramref name="keysAt"/>, tilted by <paramref name="tilt"/> degrees about
        /// x, and the sixteen channels' bend bars, pressure bars and controller lamps in a row whose
        /// zero line is at <paramref name="channelsAt"/>.
        /// </summary>
        private static MidiKeysDisplay KeysDisplay(string folder, string name, Vector3 keysAt, float tilt, Vector3 channelsAt,
            MidiInputComponent input, MidiOutputMonitor monitor, Color colour)
        {
            Material white = Lit(folder, "White Key", new Color(0.55f, 0.56f, 0.6f), emissive: true, smoothness: 0.5f);
            Material black = Lit(folder, "Black Key", new Color(0.08f, 0.08f, 0.1f), emissive: true, smoothness: 0.6f);
            Material bar = Lit(folder, "Bar", new Color(0.4f, 0.75f, 1f), smoothness: 0.3f);
            Material pressureBar = Lit(folder, "Pressure Bar", new Color(1f, 0.55f, 0.3f), smoothness: 0.3f);
            Material lamp = Lit(folder, "Lamp", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            Material guide = Lit(folder, "Guide", new Color(0.3f, 0.32f, 0.36f));

            GameObject root = new(name);
            GameObject keyboard = new("Keyboard");
            keyboard.transform.SetParent(root.transform, false);
            keyboard.transform.position = keysAt;
            Renderer[] keys = Keyboard(keyboard.transform, LowestKey, KeyCount, keysAt + new Vector3(-6f, 0f, 0f),
                keysAt + new Vector3(6f, 0f, 0f), white, black);
            keyboard.transform.rotation = Quaternion.Euler(tilt, 0f, 0f);

            GameObject channels = new("Channels");
            channels.transform.SetParent(root.transform, false);
            channels.transform.position = channelsAt;
            Transform[] bends = new Transform[16], pressures = new Transform[16];
            Renderer[] lamps = new Renderer[16];
            for (int channel = 0; channel < 16; channel++)
            {
                GameObject column = new($"Channel {channel + 1}");
                column.transform.SetParent(channels.transform, false);
                column.transform.localPosition = new Vector3(-6f + channel * 0.8f, 0f, 0f);
                GameObject zero = Shape(PrimitiveType.Cube, "Zero", guide, column.transform);
                zero.transform.localScale = new Vector3(0.5f, 0.015f, 0.05f);
                GameObject bend = Shape(PrimitiveType.Cube, "Bend", bar, column.transform);
                bend.transform.localScale = new Vector3(0.2f, 0.02f, 0.05f);
                bend.transform.localPosition = new Vector3(-0.12f, 0f, 0f);
                bends[channel] = bend.transform;
                GameObject press = Shape(PrimitiveType.Cube, "Pressure", pressureBar, column.transform);
                press.transform.localScale = new Vector3(0.2f, 0.02f, 0.05f);
                press.transform.localPosition = new Vector3(0.12f, 0.4f, 0f);
                pressures[channel] = press.transform;
                GameObject control = Shape(PrimitiveType.Sphere, "Control", lamp, column.transform);
                control.transform.localScale = Vector3.one * 0.3f;
                control.transform.localPosition = new Vector3(0f, 1.3f, 0f);
                lamps[channel] = control.GetComponent<Renderer>();
                Label((channel + 1).ToString(), column.transform.position + new Vector3(0f, -0.95f, 0f), 0.06f, TextAnchor.MiddleCenter, column.transform);
            }
            Label("per channel: bend (blue, up and down), pressure (orange), CC 1 or 74 (lamp)",
                channelsAt + new Vector3(-6.3f, -1.35f, 0f), 0.05f, TextAnchor.MiddleLeft, channels.transform);

            MidiKeysDisplay display = root.AddComponent<MidiKeysDisplay>();
            display.Configure(input, monitor, keys, LowestKey, bends, pressures, lamps, colour);
            return display;
        }

        /// <summary>A stream pool of note views along the row: one object per stream of <paramref name="channel"/>.</summary>
        private static StreamPool NotePool(string folder, string channel, string prefabName, Vector3 left, Vector3 right, float hue, float span)
        {
            Material lamp = Lit(folder, "Note", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            GameObject prefab = new(prefabName);
            GameObject body = Shape(PrimitiveType.Sphere, "Body", lamp, prefab.transform);
            prefab.AddComponent<NoteStreamView>().Configure(body.GetComponent<Renderer>(), left, right, Pitches, hue, span);
            GameObject asset = Prefab(prefab, folder, prefabName);
            StreamPool pool = new GameObject($"{prefabName}s").AddComponent<StreamPool>();
            pool.Configure(channel, asset, null, 8);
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

        // ---------------------------------------------------------------- 1 Monitor

        [MenuItem(Menu + Monitor)]
        public static void CreateMonitor()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 3.4f, -9.5f), new Vector3(12f, 0f, 0f));
            MidiInputSwitch input = Inputs("Keyboard pattern", KeyboardPattern(), Loop, out MidiPortInput port, out _);
            KeysDisplay(folder, "Keys", Vector3.zero, 0f, new Vector3(0f, 2.2f, 1.5f), input, null, new Color(1f, 0.6f, 0.25f));
            Status(camera, "1 Monitor: the raw messages of an input. Keys light while held (brighter with polyphonic pressure); each channel shows its bend, pressure and CC 1 or 74. A plain pattern plays until a port is named on MIDI In/Port",
                input, port, null, null);
            Save(scene, ScenePath(Monitor));
        }

        // ---------------------------------------------------------------- 2 MPE Notes

        public const int MpeMarkers = 16;

        [MenuItem(Menu + MpeNotes)]
        public static void CreateMpeNotes()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 3.8f, -8f), new Vector3(16f, 0f, 0f));
            Material lamp = Lit(folder, "Note", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            MidiInputSwitch input = Inputs("MPE pattern", MpePattern(), Loop, out MidiPortInput port, out _);
            Vector3 left = new(-6f, 0.6f, 0f), right = new(6f, 0.6f, 0f);
            PitchRuler(folder, left, right);

            GameObject root = new("Notes");
            Renderer[] markers = new Renderer[MpeMarkers];
            for (int i = 0; i < MpeMarkers; i++)
            {
                GameObject marker = Shape(PrimitiveType.Sphere, $"Note {i}", lamp, root.transform);
                Renderer renderer = marker.GetComponent<Renderer>();
                renderer.enabled = false;
                markers[i] = renderer;
            }
            root.AddComponent<MpeNoteDisplay>().Configure(input, MidiNoteDecoderSettings.Mpe, markers, left, right, Pitches);

            Status(camera, "2 MPE Notes: notes decoded in code, no control channel. An object per note: its pitch and bend move it, its pressure sizes it, its slide colours it, its velocity lifts it. An MPE pattern plays until a port is named on MIDI In/Port",
                input, port, null, null);
            Save(scene, ScenePath(MpeNotes));
        }

        // ---------------------------------------------------------------- 3 Notes As Streams

        [MenuItem(Menu + NotesAsStreams)]
        public static void CreateNotesAsStreams()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 3.8f, -8f), new Vector3(16f, 0f, 0f));
            MidiNoteSchema.EnsureRegistered();
            Hub(new ChannelDeclaration("notes", MidiNoteSchema.Name, tail: NoteTail));
            MidiInputSwitch input = Inputs("MPE pattern", MpePattern(), Loop, out MidiPortInput port, out _);
            new GameObject("Note Source").AddComponent<MidiNoteSource>().Configure("notes", input, MidiNoteDecoderSettings.Mpe);

            Vector3 left = new(-6f, 0.6f, 0f), right = new(6f, 0.6f, 0f);
            PitchRuler(folder, left, right);
            NotePool(folder, "notes", "Note Stream", left, right, 0.6f, -0.6f);

            Status(camera, "3 Notes As Streams: the bridge. Each note is a stream of the control channel 'notes' (schema note); a stream pool gives each an object, faded over a tail of 0.5 s. An MPE pattern plays until a port is named on MIDI In/Port",
                input, port, null, null);
            Save(scene, ScenePath(NotesAsStreams));
        }

        // ---------------------------------------------------------------- 4 Pad To Notes

        public static readonly Vector3 PadSize = new(12f, 0.1f, 5f);
        public static readonly Vector2 PadPitches = new(48f, 72f);
        public const float PadLoop = 6f;

        /// <summary>Three scripted fingers, in viewport coordinates (the pad covers y 0.24 to 0.53), while no one touches.</summary>
        public static ScriptedStroke[] PadStrokes() => new[]
        {
            new ScriptedStroke(1201, 0.0f, 2.5f, new Vector2(0.32f, 0.3f), new Vector2(0.38f, 0.36f), new Vector2(0.35f, 0.47f)) { pressure = 1f },
            new ScriptedStroke(1202, 0.8f, 2.4f, new Vector2(0.55f, 0.4f), new Vector2(0.55f, 0.45f), new Vector2(0.62f, 0.36f)) { pressure = 0.7f },
            new ScriptedStroke(1203, 3.0f, 2.5f, new Vector2(0.68f, 0.46f), new Vector2(0.45f, 0.32f)) { pressure = 0.5f },
        };

        /// <summary>The assignments of scene 4, from <c>pad</c> (pointer) to <c>notes</c> (note).</summary>
        public static MapAssignment[] PadAssignments() => new[]
        {
            // Across the pad, two octaves: the pitch glides as the finger moves, and the output bends the key it began on.
            MapAssignment.FromField("pitch", "position.x").Range(0f, 1f, PadPitches.x, PadPitches.y),
            MapAssignment.FromField("slide", "position.y").Range(0f, 1f, 0f, 1f),
            MapAssignment.FromField("pressure", "pressure"),
            MapAssignment.FromConstant("velocity", 0.8f),
        };

        [MenuItem(Menu + PadToNotes)]
        public static void CreatePadToNotes()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 12f, -11f), new Vector3(48f, 0f, 0f));
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material dotMaterial = Lit(folder, "Dot", new Color(0.1f, 0.1f, 0.12f), emissive: true, smoothness: 0.7f);
            MidiNoteSchema.EnsureRegistered();
            ControlChannelHub hub = Hub(
                new ChannelDeclaration("pad", ChannelSchemas.PointerName, tail: 0.2f),
                new ChannelDeclaration("notes", MidiNoteSchema.Name, tail: NoteTail));
            GameObject map = new("Map");
            map.transform.SetParent(hub.transform, false);
            map.AddComponent<ChannelMap>().Configure("pad", "notes", PadAssignments());

            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad";
            pad.transform.position = new Vector3(0f, 0f, -2f);
            pad.transform.localScale = PadSize;
            pad.GetComponent<Renderer>().sharedMaterial = padMaterial;

            GameObject dot = new("Dot");
            GameObject ball = Shape(PrimitiveType.Sphere, "Ball", dotMaterial, dot.transform);
            ball.transform.localScale = Vector3.one * 0.3f;
            dot.AddComponent<PointerDot>().Configure(ball.GetComponent<Renderer>(), new Color(0.85f, 0.9f, 1f));
            GameObject dotPrefab = Prefab(dot, folder, "Dot");
            new GameObject("Dots").AddComponent<StreamPool>().Configure("pad", dotPrefab, null, 4);

            GameObject source = new("Pointer Source");
            InputSystemPointerProvider live = source.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = source.AddComponent<ScriptedPointerProvider>();
            script.Configure(PadStrokes(), PadLoop, true, camera, live, 2f);
            source.AddComponent<PointerChannelSource>()
                .ConfigureCollider("pad", pad.GetComponent<Collider>(), camera, script, PointerLeaveMode.End);

            Vector3 left = new(-6f, 0.6f, 2f), right = new(6f, 0.6f, 2f);
            NotePool(folder, "notes", "Note Stream", left, right, 0.1f, 0.5f);

            MidiOutputMonitor monitor = Outputs(out MidiPortOutput portOut);
            new GameObject("Note Output").AddComponent<MidiNoteOutput>().Configure("notes", monitor, MidiNoteEncoderSettings.Mpe);
            KeysDisplay(folder, "Sent", new Vector3(0f, 0f, 4.6f), -20f, new Vector3(0f, 1.6f, 6.5f), null, monitor, new Color(0.3f, 0.85f, 1f));

            Status(camera, "4 Pad To Notes: press on the pad. Each touch is mapped to a note (pitch across, slide up the pad, pressure as pressed) and played out as MPE: the keys show the messages sent. Name a port on MIDI Out/Port to play a synth. Three scripted fingers play when no one touches",
                null, null, monitor, portOut);
            Save(scene, ScenePath(PadToNotes));
        }

        // ---------------------------------------------------------------- 5 Through

        public const float Transpose = 7f;

        /// <summary>The assignments of scene 5, from <c>in</c> to <c>out</c>: a fifth up, pressure given a floor, the rest copied by name.</summary>
        public static MapAssignment[] ThroughAssignments() => new[]
        {
            MapAssignment.FromField("pitch", "pitch").Range(0f, 127f, Transpose, 127f + Transpose, false),
            MapAssignment.FromField("pressure", "pressure").Range(0f, 1f, 0.25f, 1f),
        };

        [MenuItem(Menu + Through)]
        public static void CreateThrough()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Camera camera = Stage(new Vector3(0f, 0.3f, -13.5f), new Vector3(2f, 0f, 0f));
            MidiNoteSchema.EnsureRegistered();
            ControlChannelHub hub = Hub(
                new ChannelDeclaration("in", MidiNoteSchema.Name, tail: NoteTail),
                new ChannelDeclaration("out", MidiNoteSchema.Name, tail: NoteTail));
            GameObject map = new("Map");
            map.transform.SetParent(hub.transform, false);
            map.AddComponent<ChannelMap>().Configure("in", "out", ThroughAssignments());

            MidiInputSwitch input = Inputs("MPE pattern", MpePattern(), Loop, out MidiPortInput port, out _);
            new GameObject("Note Source").AddComponent<MidiNoteSource>().Configure("in", input, MidiNoteDecoderSettings.Mpe);

            Vector3 inLeft = new(-6f, 0.2f, 0f), inRight = new(6f, 0.2f, 0f);
            PitchRuler(folder, inLeft, inRight);
            NotePool(folder, "in", "In Note", inLeft, inRight, 0.6f, -0.6f);
            Vector3 outLeft = new(-6f, 2.4f, 0f), outRight = new(6f, 2.4f, 0f);
            NotePool(folder, "out", "Out Note", outLeft, outRight, 0.05f, 0.1f);

            MidiOutputMonitor monitor = Outputs(out MidiPortOutput portOut);
            new GameObject("Note Output").AddComponent<MidiNoteOutput>().Configure("out", monitor, MidiNoteEncoderSettings.Mpe);
            KeysDisplay(folder, "Sent", new Vector3(0f, -2.2f, -0.5f), -60f, new Vector3(0f, -4.6f, 0f), null, monitor, new Color(1f, 0.75f, 0.3f));

            Status(camera, "5 Through: notes in (blue, below), changed by a Map of Control Channels (a fifth up, pressure given a floor) and played out as MPE (orange, above; the keys show what was sent). The MPE pattern plays until a port is named on MIDI In/Port; name one on MIDI Out/Port to hear it",
                input, port, monitor, portOut);
            Save(scene, ScenePath(Through));
        }
    }
}
