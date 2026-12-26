using System;
using System.Collections.Generic;
using System.IO;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Midi;
using Sonosthesia.Midi.Channels;
using Sonosthesia.Midi.Ports;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentDemoUtility;
using P1 = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase1Builder;

namespace Sonosthesia.VirtualInstrument.Demos.Editor
{
    /// <summary>
    /// Builds the four scenes of Virtual Instrument Phase 4 (plan §5.9): sound played and moved
    /// through channels, with the mappings the packages ship. Change the builder, not the scenes. Holds
    /// the names and numbers the scene tests read.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class VirtualInstrumentPhase4Builder
    {
        public const string Gestures = "gestures", Voices = "voices", Shared = "shared", Notes = "notes";
        /// <summary>Scene 4: the voices of the keys and those of the strikes, merged into <see cref="Voices"/>, as a channel has one operation that writes it.</summary>
        public const string KeyVoices = "keyVoices", StrikeVoices = "strikeVoices";
        public const int VoiceStreams = 8, SharedStreams = 32;

        public const string OneMappingScene = "1 One Mapping, Many Synths";
        public const string TugOfWarScene = "2 Tug Of War";
        public const string VoiceAndRoomScene = "3 Voice And Room";
        public const string KeysAndStrikesScene = "4 Keys And Strikes";
        public static readonly string[] SceneNames = { OneMappingScene, TugOfWarScene, VoiceAndRoomScene, KeysAndStrikesScene };

        public const string MaterialFolder = Phase4Root + "/Materials";
        public const string TakePath = Phase4Root + "/Takes/StrikesAndHolds.json";
        private const string FactoryPatches = "Packages/com.sonosthesia.sound/Factory/Patches/";
        private const string FactorySamples = "Packages/com.sonosthesia.sound/Factory/Samples/FactorySamples.asset";
        private const string Menu = "Sonosthesia/Virtual Instrument/Phase 4/";

        /// <summary>The four instruments of scene 1: name, factory patch, and what is added to the patch's level (dB) so that none drowns the others.</summary>
        public static readonly (string label, string patch, float trim)[] Instruments =
        {
            ("Subtractive\nTouch Lead", "TouchLead", -7f),
            ("Wavetable\nHollow Lead", "Wavetable/HollowLead", 3f),
            ("Semi-modular\nWire And Water", "SemiModular/WireAndWater", -8f),
            ("Resonator\nBronze Plate", "BronzePlate", 10f),
        };

        public const string DronePatch = "Wavetable/DriftStrings";
        public const string RoomPatch = "Wavetable/HollowLead";
        public const string KeysPatch = "Wavetable/SyncLead";
        /// <summary>The mix of the bus's reverb at rest in scene 3: low enough that a press can add to it.</summary>
        public const float RoomMix = 0.2f;
        public const float RoomDecay = 4.5f;

        public static string ScenePath(string scene) => $"{Phase4Root}/{scene}.unity";

        [MenuItem(Menu + "Create All", priority = 0)]
        public static void CreateAll()
        {
            if (AssetDatabase.LoadAssetAtPath<SoundMapping>(SoundMappings.NoteToVoicePath) == null) VirtualInstrumentSoundMappings.Write();
            WriteTake();
            CreateOneMapping();
            CreateTugOfWar();
            CreateVoiceAndRoom();
            CreateKeysAndStrikes();
        }

        // ------------------------------------------------------------------ parts

        private static SynthPatch Patch(string name) => SynthPatch.FromJson(File.ReadAllText(FactoryPatches + name + ".json"));

        private static T Child<T>(Transform parent, string name) where T : Component
        {
            GameObject made = new(name);
            made.transform.SetParent(parent, false);
            return made.AddComponent<T>();
        }

        private static ChannelDeclaration VoiceRow(string name = Voices) => new(name, SoundVoiceSchema.Name, "", VoiceStreams, VoiceStreams, ChannelFullPolicy.StealOldest);
        private static ChannelDeclaration SharedRow() => new(Shared, SoundSharedSchema.Name, "", 8, SharedStreams);
        private static ChannelDeclaration GestureRow() => new(Gestures, GestureSchema.Name, "", VoiceStreams, VoiceStreams, ChannelFullPolicy.StealOldest);

        private static (Scene scene, Transform root, Camera view) Stage(string name, Vector3 eye, Vector3 lookAt)
        {
            EnsureFolder(Phase4Root);
            SoundVoiceSchema.EnsureRegistered();
            SoundSharedSchema.EnsureRegistered();
            GestureSchema.EnsureRegistered();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Transform root = new GameObject(name).transform;
            Camera view = Camera(root, eye, lookAt);
            Sun(root);
            GameObject ground = Shape(PrimitiveType.Cube, "Floor", Lit(MaterialFolder, "Floor", new Color(0.18f, 0.18f, 0.2f)), root);
            ground.transform.localPosition = new Vector3(0f, -0.06f, 0f);
            ground.transform.localScale = new Vector3(6f, 0.02f, 4f);
            return (scene, root, view);
        }

        private static void Done(Scene scene, string name)
        {
            EditorSceneManager.SaveScene(scene, ScenePath(name));
            AssetDatabase.SaveAssets();
        }

        /// <summary>An instrument with a factory patch and its own audio source.</summary>
        private static T Instrument<T>(Transform parent, string name, string patch) where T : SynthGeneratorBase
        {
            GameObject made = new(name);
            made.transform.SetParent(parent, false);
            made.AddComponent<AudioSource>().playOnAwake = false;
            T synth = made.AddComponent<T>();
            switch (synth)
            {
                case WavetableSynthGenerator w:
                    w.tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(FactoryTables);
                    w.initialPatch = Patch(patch);
                    break;
                case SubtractiveSynthGenerator s:
                    s.initialPatch = Patch(patch);
                    break;
                case SemiModularSynthGenerator m:
                    m.tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(FactoryTables);
                    m.samples = AssetDatabase.LoadAssetAtPath<SampleSet>(FactorySamples);
                    m.initialPatch = Patch(patch);
                    break;
                case ResonatorGenerator r:
                    r.initialPatch = Patch(patch);
                    break;
                default: throw new ArgumentException($"{typeof(T).Name} has no patch here.");
            }
            return synth;
        }

        /// <summary>Adds decibels to the level that the patch of an instrument gives it.</summary>
        private static void Trim(SynthHostBase host, float db)
        {
            List<SoundReach> level = new();
            if (!SoundTargets.For(host).TryReachShared(SoundSharedSchema.Fields.Level, level, out string lack)) throw new InvalidOperationException(lack);
            host.TryGetSharedParameter(level[0].Target, out ParamInfo info);
            SynthPatch patch = host.CurrentPatch.Clone();
            patch.SetEntry(info.id, host.GetRest(level[0].Target) + db);
            if (!host.ApplyPatch(patch)) throw new InvalidOperationException($"{host.name}: its patch was refused.");
        }

        private static SoundMap Map(ControlChannelHub hub, string name, string input, string output, string mapping)
        {
            SoundMap map = Child<SoundMap>(hub.transform, name);
            map.Configure(input, output, AssetDatabase.LoadAssetAtPath<SoundMapping>(mapping));
            return map;
        }

        private static VoicePlayer Player(Transform parent, string name, SynthHostBase host)
        {
            VoicePlayer player = Child<VoicePlayer>(parent, name);
            player.Configure(Voices, host);
            return player;
        }

        private static GameObject Pad(Transform parent, string name, Material material, Vector3 place, Vector3 size)
        {
            GameObject pad = Shape(PrimitiveType.Cube, name, material, parent, collider: true);
            pad.transform.localPosition = place;
            pad.transform.localScale = size;
            return pad;
        }

        private static void Overlay(Transform root, string title, MonoBehaviour status, VoicePlayer[] voices, params SharedPlayer[] shared) =>
            Child<SoundOverlay>(root, "Overlay").Configure(title, status, Voices, voices, shared);

        // ------------------------------------------------------------------ 1 One Mapping, Many Synths

        /// <summary>
        /// The take of scene 1, a function of the time: eight strikes that go from soft, blunt and dark to
        /// hard and bright; then four holds that show one thing each, pressure, sliding, twisting
        /// and damping; then two notes together, one dark on the left and one bright on the right.
        /// </summary>
        public static ChannelTake MakeTake()
        {
            GestureSchema.EnsureRegistered();
            TakeBuilder take = new(GestureSchema.Schema, 1.0 / 30.0);
            float[] row = { 50f, 53f, 55f, 57f, 60f, 62f, 65f, 67f };
            for (int i = 0; i < row.Length; i++)
            {
                float hard = i / (row.Length - 1f), pitch = row[i];
                take.Hold(0.2 + 0.45 * i, 0.12, v => v.Set("pitch", pitch).Set("energy", 0.25f + 0.7f * hard).Set("hardness", hard).Set("brightness", hard).Set("lift", 0.3f));
            }
            void Held(double begin, float pitch, Action<float, TakeBuilder.Values> moves) => take.Stream(begin, begin + 1.7, (t, v) =>
            {
                if (t == 0) v.Set("pitch", pitch).Set("energy", 0.55f).Set("hardness", 0.45f).Set("brightness", 0.5f);
                moves(Mathf.Sin(Mathf.PI * (float)(t / 1.7)), v);
            });
            Held(4.2, 57f, (x, v) => v.Set("pressure", x));
            Held(6.2, 60f, (x, v) => v.Set("motion", x));
            Held(8.2, 62f, (x, v) => v.Set("twist", x));
            Held(10.2, 65f, (x, v) => v.Set("damping", x));
            foreach ((float pitch, float bright, float side) in new[] { (50f, 0.05f, -0.8f), (57f, 0.95f, 0.8f) })
                take.Hold(12.2, 1.8, v => v.Set("pitch", pitch).Set("energy", 0.6f).Set("hardness", 0.5f).Set("brightness", bright).Set("position", new Vector2(side, 0f)).Set("lift", 1f));
            take.Take.notes = "Strikes and holds for scene 1 of Virtual Instrument Phase 4, written by its builder.";
            return take.Take;
        }

        [MenuItem(Menu + "Write The Take", priority = 21)]
        public static void WriteTake()
        {
            EnsureFolder(Phase4Root + "/Takes");
            File.WriteAllText(TakePath, MakeTake().ToJson());
            AssetDatabase.ImportAsset(TakePath);
        }

        [MenuItem(Menu + OneMappingScene, priority = 60)]
        public static void CreateOneMapping()
        {
            if (!File.Exists(TakePath)) WriteTake();
            var (scene, root, _) = Stage(OneMappingScene, new Vector3(0f, 0.75f, -2.6f), new Vector3(0f, 0.32f, 0f));
            ControlChannelHub hub = Hub(root, GestureRow(), VoiceRow());
            TakePlayer take = Child<TakePlayer>(hub.transform, "Take Player");
            take.Configure(Gestures, AssetDatabase.LoadAssetAtPath<TextAsset>(TakePath), looping: true, silence: 2f);
            Map(hub, "Gesture To Voice", Gestures, Voices, GestureSoundMappings.ToVoicePath);

            Color[] colours = { new(0.85f, 0.5f, 0.3f), new(0.35f, 0.65f, 0.85f), new(0.5f, 0.75f, 0.4f), new(0.75f, 0.7f, 0.85f) };
            InstrumentLane[] lanes = new InstrumentLane[Instruments.Length];
            VoicePlayer[] players = new VoicePlayer[lanes.Length];
            for (int i = 0; i < lanes.Length; i++)
            {
                string name = Instruments[i].label.Replace("\n", ", "), patch = Instruments[i].patch;
                float trim = Instruments[i].trim;
                SynthHostBase host = i switch
                {
                    0 => Instrument<SubtractiveSynthGenerator>(root, name, patch),
                    1 => Instrument<WavetableSynthGenerator>(root, name, patch),
                    2 => Instrument<SemiModularSynthGenerator>(root, name, patch),
                    _ => Instrument<ResonatorGenerator>(root, name, patch),
                };
                Trim(host, trim);
                players[i] = Player(root, $"Voices of {name}", host);
                players[i].enabled = i == 0;
                GameObject foot = new($"Block {i + 1}");
                foot.transform.SetParent(root, false);
                foot.transform.localPosition = new Vector3(-0.45f + 0.3f * i, -0.05f, 0f);
                foot.transform.localScale = new Vector3(0.18f, 0.35f, 0.18f);
                GameObject block = Shape(PrimitiveType.Cube, "Body", Lit(MaterialFolder, $"Instrument {i + 1}", colours[i]), foot.transform);
                block.transform.localPosition = new Vector3(0f, 0.5f, 0f);
                lanes[i] = new InstrumentLane { label = Instruments[i].label, host = host, player = players[i], block = foot.transform };
            }
            InstrumentRound round = Child<InstrumentRound>(root, "Instrument Round");
            round.Configure(take, lanes);
            Overlay(root, "1 One Mapping, Many Synths: one take of strikes and holds, one mapping, four instruments in turn", round, players);
            Done(scene, OneMappingScene);
        }

        // ------------------------------------------------------------------ 2 Tug Of War

        public static readonly string[] PulledWords = { SoundWords.Brightness, SoundWords.Motion };
        /// <summary>The pads of scene 2: the word and how far a full press pulls it.</summary>
        public static readonly (string word, float amount)[] Pulls =
        {
            (SoundWords.Brightness, -0.7f), (SoundWords.Brightness, 0.7f), (SoundWords.Motion, -0.7f), (SoundWords.Motion, 0.7f),
        };
        public const float TugLoop = 34f;
        /// <summary>The script of scene 2: each way alone, then both at once, for each word; then a pad held while the knob moves.</summary>
        public static readonly PadStep[] TugSteps =
        {
            new(1, 3f, 6f), new(0, 6f, 6f), new(3, 14f, 6f), new(2, 17f, 6f), new(1, 25f, 7f, 0.6f),
        };
        public static readonly RestMove[] KnobMoves = { new(0, 27f, 3f, -0.7f) };

        [MenuItem(Menu + TugOfWarScene, priority = 61)]
        public static void CreateTugOfWar()
        {
            var (scene, root, view) = Stage(TugOfWarScene, new Vector3(0f, 1.5f, -1.75f), new Vector3(0f, 0.12f, 0.02f));
            ControlChannelHub hub = Hub(root, VoiceRow(), SharedRow());
            WavetableSynthGenerator synth = Instrument<WavetableSynthGenerator>(root, "Drone Synth", DronePatch);
            VoicePlayer voices = Player(root, "Voice Player", synth);
            Child<Drone>(hub.transform, "Drone").Configure(Voices, new[] { 45f, 52f, 57f }, 0.7f);
            SharedPlayer shared = Child<SharedPlayer>(root, "Shared Player");
            shared.Configure(Shared, synth);

            PressPad[] pads = new PressPad[Pulls.Length];
            for (int i = 0; i < pads.Length; i++)
            {
                var (word, amount) = Pulls[i];
                bool up = amount > 0f;
                Color idle = up ? new Color(0.42f, 0.25f, 0.12f) : new Color(0.12f, 0.24f, 0.4f), pressed = up ? new Color(1f, 0.65f, 0.25f) : new Color(0.35f, 0.65f, 1f);
                Material material = Lit(MaterialFolder, up ? "Pull Up" : "Pull Down", idle);
                GameObject made = Pad(root, $"Pad {i + 1}", material, new Vector3((i - 1.5f) * 0.3f + (i < 2 ? -0.05f : 0.05f), 0f, 0f), new Vector3(0.24f, 0.08f, 0.24f));
                PullPad pad = made.AddComponent<PullPad>();
                pad.Configure(Shared, word, amount, $"{word} {(up ? "up" : "down")}", made.GetComponent<Renderer>(), idle, pressed);
                pads[i] = pad;
            }
            PadPlayer player = Child<PadPlayer>(root, "Pad Player");
            player.Configure(pads, TugSteps, TugLoop, view);
            TugOfWar tug = Child<TugOfWar>(root, "Tug Of War");
            tug.Configure(synth, player, PulledWords, KnobMoves);
            Overlay(root, "2 Tug Of War: a held chord, and four pads that pull its words up or down", tug, Array.Empty<VoicePlayer>());
            Done(scene, TugOfWarScene);
        }

        // ------------------------------------------------------------------ 3 Voice And Room

        /// <summary>The pads of scene 3: a pitch and a brightness.</summary>
        public static readonly (float pitch, float brightness, string label)[] RoomPads =
        {
            (50f, 0.1f, "dark"), (57f, 0.9f, "bright"), (62f, 0.1f, "dark"), (65f, 0.9f, "bright"),
        };
        public const float RoomLoop = 20f;
        /// <summary>The script of scene 3: a light and a full press of one pad, then a dark and a bright one together, then all four.</summary>
        public static readonly PadStep[] RoomSteps =
        {
            new(1, 1f, 2f, 0.15f), new(1, 4f, 2.5f), new(0, 8.5f, 4f, 0.5f), new(3, 9.5f, 3f, 0.5f),
            new(0, 14.5f, 3f), new(1, 14.8f, 2.7f), new(2, 15.1f, 2.4f), new(3, 15.4f, 2.1f),
        };

        [MenuItem(Menu + VoiceAndRoomScene, priority = 62)]
        public static void CreateVoiceAndRoom()
        {
            var (scene, root, view) = Stage(VoiceAndRoomScene, new Vector3(-0.25f, 1.5f, -1.75f), new Vector3(-0.25f, 0.12f, 0.02f));
            ControlChannelHub hub = Hub(root, GestureRow(), VoiceRow(), SharedRow());
            Map(hub, "Gesture To Voice", Gestures, Voices, GestureSoundMappings.ToVoicePath);
            Map(hub, "Gesture To Shared", Gestures, Shared, GestureSoundMappings.ToSharedPath);

            WavetableSynthGenerator synth = Instrument<WavetableSynthGenerator>(root, "Synth", RoomPatch);
            // The room is the bus's: the patch's own reverb would be a second one.
            synth.initialPatch.SetEntry("ReverbOn", 0f);
            VoicePlayer voices = Player(root, "Voice Player", synth);
            SoundBus bus = Child<SoundBus>(root, "Room");
            bus.SetModule(0, ModuleType.Reverb);
            bus.SetCell(0, 0, RoomDecay);
            bus.SetMix(0, RoomMix);
            SoundSend send = synth.gameObject.AddComponent<SoundSend>();
            send.bus = bus;
            SharedPlayer shared = Child<SharedPlayer>(root, "Shared Player");
            shared.Configure(Shared, bus);

            PressPad[] pads = new PressPad[RoomPads.Length];
            for (int i = 0; i < pads.Length; i++)
            {
                var (pitch, brightness, label) = RoomPads[i];
                bool bright = brightness > 0.5f;
                Color idle = bright ? new Color(0.45f, 0.4f, 0.2f) : new Color(0.2f, 0.18f, 0.3f), pressed = bright ? new Color(1f, 0.95f, 0.6f) : new Color(0.5f, 0.4f, 0.8f);
                GameObject made = Pad(root, $"Pad {i + 1}", Lit(MaterialFolder, bright ? "Bright Pad" : "Dark Pad", idle), new Vector3((i - 1.5f) * 0.28f, 0f, 0f), new Vector3(0.24f, 0.08f, 0.24f));
                GesturePad pad = made.AddComponent<GesturePad>();
                pad.Configure(Gestures, pitch, 0.5f, 0.5f, brightness, label, made.GetComponent<Renderer>(), idle, pressed);
                pads[i] = pad;
            }
            PadPlayer player = Child<PadPlayer>(root, "Pad Player");
            player.Configure(pads, RoomSteps, RoomLoop, view);
            Overlay(root, "3 Voice And Room: each press shapes its own note, and all of them together open the room. By hand: the mouse, or keys 1 to 4; along a pad, the height makes everything brighter or darker",
                null, new[] { voices }, shared);
            Done(scene, VoiceAndRoomScene);
        }

        // ------------------------------------------------------------------ 4 Keys And Strikes

        public const int LowestKey = 36, KeyCount = 49;
        public const float KeysLoop = 8f;
        /// <summary>Two octaves under what the take was recorded at, so that strikes and keys are told apart.</summary>
        public const float StrikePitch = 40f;

        /// <summary>The notes of scene 4 as an MPE keyboard sends them: a slow line over E, each note with a bend, a pressure or a slide of its own.</summary>
        public static List<MidiPatternStep> KeysPattern() => new MidiPattern()
            .MpeConfiguration(0f, 0, 15)
            .MpeNote(0.1f, 1.8f, 1, 64, 0.8f, bendTo: 0f, pressurePeak: 0.9f)
            .MpeNote(1.1f, 1.6f, 2, 67, 0.4f, bendTo: 2f, pressurePeak: 0.3f)
            .MpeNote(2.6f, 1.8f, 3, 71, 0.9f, bendTo: -2f, pressurePeak: 0.6f)
            .MpeNote(4.1f, 1.8f, 4, 59, 0.6f, bendTo: 0f, pressurePeak: 1f, slideFrom: 0f, slideTo: 1f)
            .MpeNote(4.6f, 1.6f, 5, 66, 0.7f, bendTo: 1f, pressurePeak: 0.5f)
            .MpeNote(6.1f, 1.7f, 6, 64, 0.5f, bendTo: 0f, pressurePeak: 0.8f)
            .ToList();

        [MenuItem(Menu + KeysAndStrikesScene, priority = 63)]
        public static void CreateKeysAndStrikes()
        {
            MidiNoteSchema.EnsureRegistered();
            var (scene, root, _) = Stage(KeysAndStrikesScene, new Vector3(-0.3f, 0.95f, -1.9f), new Vector3(-0.3f, 0.1f, 0f));
            ControlChannelHub hub = Hub(root,
                new ChannelDeclaration(Notes, MidiNoteSchema.Name),
                new ChannelDeclaration(P1.Contacts, ChannelSchemas.CollisionName, "", 8, P1.ContactStreams),
                GestureRow(), VoiceRow(KeyVoices), VoiceRow(StrikeVoices), VoiceRow());
            Child<ChannelMerge>(hub.transform, "Keys And Strikes").Configure(Voices, null, KeyVoices, StrikeVoices);

            // The keys: a port when one is named, a pattern until then.
            GameObject midi = new("MIDI In");
            midi.transform.SetParent(root, false);
            MidiPortInput port = Child<MidiPortInput>(midi.transform, "Port");
            port.Configure("");
            MidiPatternInput pattern = Child<MidiPatternInput>(midi.transform, "Pattern");
            pattern.Configure("Keys", KeysPattern(), KeysLoop);
            MidiInputSwitch input = midi.AddComponent<MidiInputSwitch>();
            input.Configure(port, pattern);
            Child<MidiNoteSource>(hub.transform, "Note Source").Configure(Notes, input, MidiNoteDecoderSettings.Mpe);
            Map(hub, "Note To Voice", Notes, KeyVoices, SoundMappings.NoteToVoicePath);

            // The strikes: Phase 1's take of real contacts, through its mapping to gestures, an E of their own.
            TakePlayer take = Child<TakePlayer>(hub.transform, "Take Player");
            take.Configure(P1.Contacts, AssetDatabase.LoadAssetAtPath<TextAsset>(P1.StrikeTakePath), looping: true, silence: 1f);
            Child<GestureMap>(hub.transform, "Gesture Map").Configure(P1.Contacts, Gestures, AssetDatabase.LoadAssetAtPath<GestureMapping>(P1.CollisionMappingPath), StrikePitch);
            Map(hub, "Gesture To Voice", Gestures, StrikeVoices, GestureSoundMappings.ToVoicePath);

            WavetableSynthGenerator synth = Instrument<WavetableSynthGenerator>(root, "Synth", KeysPatch);
            VoicePlayer voices = Player(root, "Voice Player", synth);

            Color white = new(0.7f, 0.7f, 0.75f), black = new(0.1f, 0.1f, 0.13f), lit = new(1f, 0.7f, 0.3f);
            Material keyMaterial = Lit(MaterialFolder, "Key", white, 0.6f);
            Renderer[] keys = new Renderer[KeyCount];
            GameObject board = new("Keyboard");
            board.transform.SetParent(root, false);
            for (int k = 0; k < KeyCount; k++)
            {
                GameObject key = Shape(PrimitiveType.Cube, $"Key {LowestKey + k}", keyMaterial, board.transform);
                key.transform.localPosition = new Vector3((k - 0.5f * (KeyCount - 1)) * 0.028f, 0f, 0.12f);
                key.transform.localScale = new Vector3(0.024f, 0.04f, 0.22f);
                keys[k] = key.GetComponent<Renderer>();
            }
            board.AddComponent<ChannelKeys>().Configure(Notes, keys, LowestKey, white, black, lit);
            Material wood = Lit(MaterialFolder, "Bar", new Color(0.55f, 0.36f, 0.2f));
            GameObject bar = Shape(PrimitiveType.Cube, "Bar", wood, root);
            bar.transform.localPosition = new Vector3(0f, 0f, -0.2f);
            bar.transform.localScale = new Vector3(0.6f, 0.05f, 0.1f);
            bar.AddComponent<GestureFlash>().Configure(Gestures, bar.GetComponent<Renderer>(), wood.GetColor("_BaseColor"), new Color(1f, 0.8f, 0.4f));

            Overlay(root, "4 Keys And Strikes: played notes and struck contacts on one synth, each through its own mapping. Name a port on MIDI In/Port to play the keys yourself",
                null, new[] { voices });
            Done(scene, KeysAndStrikesScene);
        }
    }
}
