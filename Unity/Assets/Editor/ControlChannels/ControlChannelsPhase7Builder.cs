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
    /// Builds the scene of Control Channels Phase 7 (plan §5.6) under
    /// <c>Assets/Scenes/ControlChannels/Phase7</c>, and holds its names and numbers for the tests.
    /// It uses the channels packages alone. Change the builder, not the scene.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlChannelsPhase7Builder
    {
        public const string Phase = "Phase7";
        public const string Menu = "Sonosthesia/Control Channels/Phase 7/";

        public const string PitchedTargets = "1 Pitched Targets";
        public static readonly string[] SceneNames = { PitchedTargets };

        public static string PhaseFolder => $"{SceneRoot}/{Phase}";
        public static string ScenePath(string name) => $"{PhaseFolder}/{name}.unity";

        public const string PadsChannel = "pads", KeysChannel = "keys", BarsChannel = "bars";
        public const float Tail = 0.6f;

        /// <summary>The five columns, and each row's pitches: one pentatonic scale an octave apart, so a column is one pitch class.</summary>
        public static readonly float[] ColumnX = { -1f, -0.5f, 0f, 0.5f, 1f };
        public static readonly float[] KeyPitches = { 48f, 50f, 52f, 55f, 57f };
        public static readonly float[] PadPitches = { 60f, 62f, 64f, 67f, 69f };
        public static readonly float[] BarPitches = { 72f, 74f, 76f, 79f, 81f };

        public const float PadsZ = 0.95f, KeysZ = 0f, BarsZ = -0.95f;
        public static readonly Vector3 PadSize = new(0.34f, 0.04f, 0.34f);
        public static readonly Vector3 KeySize = new(0.3f, 0.2f, 0.3f);
        public static readonly Vector3 BarSize = new(0.4f, 0.05f, 0.26f);
        /// <summary>The bars lean towards the camera so that a ball that strikes one rolls off it.</summary>
        public const float BarTilt = -20f;

        public static readonly int[] TapOrder = { 0, 2, 4, 1, 3 };
        public const float TapInterval = 0.5f, TapPress = 0.3f;
        public static readonly int[] HopOrder = { 0, 1, 2, 3, 4, 3, 2, 1 };
        public const float HopInterval = 0.6f, HopRise = 0.3f, ActorSize = 0.08f;
        /// <summary>Each ball is dropped on its bar every <see cref="DropPeriod"/> seconds, the first after <see cref="FirstDrop"/> plus <see cref="DropStagger"/> per column.</summary>
        public const float DropPeriod = 2.5f, FirstDrop = 0.4f, DropStagger = 0.5f, DropHeight = 0.6f, BallSize = 0.1f;

        [MenuItem(Menu + "Create All")]
        public static void CreateAll() => CreatePitchedTargets();

        private static TextMesh Text(string text, Vector3 position, float size, Vector3 euler, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            TextMesh mesh = Label(text, position, size, anchor);
            mesh.transform.rotation = Quaternion.Euler(euler);
            return mesh;
        }

        [MenuItem(Menu + PitchedTargets)]
        public static void CreatePitchedTargets()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Vector3 cameraEuler = new(45f, 0f, 0f);
            Camera camera = Stage(new Vector3(0f, 2.75f, -2.85f), cameraEuler, 34f);
            Material padMaterial = Lit(folder, "Pad", new Color(0.24f, 0.25f, 0.3f), smoothness: 0.3f);
            Material keyMaterial = Lit(folder, "Key", new Color(0.18f, 0.22f, 0.28f), smoothness: 0.2f);
            Material barMaterial = Lit(folder, "Bar", new Color(0.55f, 0.45f, 0.3f), smoothness: 0.5f);
            Material actorMaterial = Lit(folder, "Actor", new Color(0.9f, 0.9f, 0.95f), smoothness: 0.6f);
            Material ballMaterial = Lit(folder, "Ball", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Material lampMaterial = Lit(folder, "Lamp", Color.white, emissive: true, smoothness: 0.8f);

            Hub(new ChannelDeclaration(PadsChannel, ChannelSchemas.PitchedPointerName, initialStrands: 4, maximumStrands: 8, tail: Tail),
                new ChannelDeclaration(KeysChannel, ChannelSchemas.PitchedTouchName, initialStrands: 4, maximumStrands: 8, tail: Tail),
                new ChannelDeclaration(BarsChannel, ChannelSchemas.PitchedCollisionName, initialStrands: 8, maximumStrands: 16, tail: Tail));

            // Each target: an endpoint, its pitch, its source, and a label in front of it that shows the pitch.
            GameObject labels = new("Pitch Labels");
            void Pitched(GameObject target, float pitch, float z)
            {
                ContactPitch contactPitch = target.AddComponent<ContactPitch>();
                contactPitch.Configure(pitch);
                TextMesh text = Text("", new Vector3(target.transform.position.x, 0.02f, z - 0.25f), 0.011f, new Vector3(60f, 0f, 0f));
                text.name = $"{target.name} Pitch";
                text.transform.SetParent(labels.transform, true);
                text.gameObject.AddComponent<PitchLabel>().Configure(contactPitch, text);
            }

            // Pads, tapped by a scripted pointer.
            GameObject pads = new("Pads");
            Transform[] padTransforms = new Transform[ColumnX.Length];
            TargetTapper tapper = pads.AddComponent<TargetTapper>();
            for (int i = 0; i < ColumnX.Length; i++)
            {
                GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.name = $"Pad {i + 1}";
                pad.transform.SetParent(pads.transform, false);
                pad.transform.position = new Vector3(ColumnX[i], 0f, PadsZ);
                pad.transform.localScale = PadSize;
                pad.GetComponent<Renderer>().sharedMaterial = padMaterial;
                pad.AddComponent<InteractionEndpoint>();
                Pitched(pad, PadPitches[i], PadsZ);
                pad.AddComponent<PointerChannelSource>().ConfigureCollider(PadsChannel, pad.GetComponent<Collider>(), camera, tapper);
                padTransforms[i] = pad.transform;
            }
            tapper.Configure(padTransforms, TapOrder, camera, TapInterval, TapPress);

            // Keys: touch volumes a scripted actor dips into in turn.
            GameObject keys = new("Keys");
            Vector3[] keyPoints = new Vector3[ColumnX.Length];
            for (int i = 0; i < ColumnX.Length; i++)
            {
                GameObject key = GameObject.CreatePrimitive(PrimitiveType.Cube);
                key.name = $"Key {i + 1}";
                key.transform.SetParent(keys.transform, false);
                key.transform.position = new Vector3(ColumnX[i], 0.5f * KeySize.y, KeysZ);
                key.transform.localScale = KeySize;
                key.GetComponent<Renderer>().sharedMaterial = keyMaterial;
                Pitched(key, KeyPitches[i], KeysZ);
                key.AddComponent<TouchSource>().Configure(KeysChannel, key.GetComponent<Collider>());
                keyPoints[i] = key.transform.position;
            }
            GameObject actor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            actor.name = "Actor";
            actor.transform.localScale = Vector3.one * ActorSize;
            actor.GetComponent<Renderer>().sharedMaterial = actorMaterial;
            actor.AddComponent<TouchActor>();
            TargetHopper hopper = actor.AddComponent<TargetHopper>();
            hopper.Configure(keyPoints, HopOrder, HopInterval, HopRise);
            hopper.Place(0.0);

            // Bars, each struck by its own ball.
            GameObject bars = new("Bars");
            for (int i = 0; i < ColumnX.Length; i++)
            {
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = $"Bar {i + 1}";
                bar.transform.SetParent(bars.transform, false);
                bar.transform.SetPositionAndRotation(new Vector3(ColumnX[i], 0f, BarsZ), Quaternion.Euler(BarTilt, 0f, 0f));
                bar.transform.localScale = BarSize;
                bar.GetComponent<Renderer>().sharedMaterial = barMaterial;
                bar.AddComponent<InteractionEndpoint>();
                Pitched(bar, BarPitches[i], BarsZ);
                bar.AddComponent<CollisionChannelSource>().Configure(BarsChannel, 0f, 2f);

                GameObject dropper = new($"Dropper {i + 1}");
                dropper.transform.position = bar.transform.position + Vector3.up * DropHeight;
                dropper.AddComponent<BallDropper>().Configure(Vector2.zero, Vector2.zero, FirstDrop + DropStagger * i, DropPeriod, true, i + 1);
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = $"Ball {i + 1}";
                ball.transform.SetParent(dropper.transform, false);
                ball.transform.localScale = Vector3.one * BallSize;
                ball.GetComponent<Renderer>().sharedMaterial = ballMaterial;
                Rigidbody body = ball.AddComponent<Rigidbody>();
                body.mass = 0.2f;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }

            // The flash: over the target the stream names, the pitch the stream carries.
            GameObject flash = new("Flash");
            GameObject lamp = Shape(PrimitiveType.Sphere, "Lamp", lampMaterial, flash.transform);
            lamp.transform.localScale = Vector3.one * 0.08f;
            TextMesh reading = Label("", Vector3.zero, 0.012f, TextAnchor.LowerCenter);
            reading.name = "Pitch Read";
            reading.transform.SetParent(flash.transform, false);
            reading.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            reading.transform.localRotation = Quaternion.Euler(cameraEuler);
            flash.AddComponent<PitchFlash>().Configure(lamp.GetComponent<Renderer>(), reading, new Vector3(0f, 0.22f, 0f));
            GameObject flashPrefab = Prefab(flash, folder, "Flash");
            foreach (string channel in new[] { PadsChannel, KeysChannel, BarsChannel })
                new GameObject($"Flashes {channel}").AddComponent<StreamPool>().Configure(channel, flashPrefab, null, 4);

            Color rowColor = new(0.65f, 0.68f, 0.75f);
            Text("pads (pitchedPointer)", new Vector3(-1.32f, 0.02f, PadsZ), 0.009f, new Vector3(60f, 0f, 0f), TextAnchor.MiddleRight).color = rowColor;
            Text("keys (pitchedTouch)", new Vector3(-1.32f, 0.02f, KeysZ), 0.009f, new Vector3(60f, 0f, 0f), TextAnchor.MiddleRight).color = rowColor;
            Text("bars (pitchedCollision)", new Vector3(-1.32f, 0.02f, BarsZ), 0.009f, new Vector3(60f, 0f, 0f), TextAnchor.MiddleRight).color = rowColor;

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("1 Pitched Targets: fifteen targets, each with a Contact Pitch (the number in front of it). A scripted pointer taps " +
                           "the pads, an actor dips into the keys, balls strike the bars. Each contact's source writes the pitch of what it met " +
                           "in 'pitch'; the flash over the target shows the pitch read from the stream", true,
                    PadsChannel, KeysChannel, BarsChannel);
            Save(scene, ScenePath(PitchedTargets));
        }
    }
}
