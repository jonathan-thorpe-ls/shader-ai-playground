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
    /// Builds the two scenes of Control Channels Phase 6 (plan §5.5) under
    /// <c>Assets/Scenes/ControlChannels/Phase6</c>, and holds their names and numbers for the
    /// tests. Both use the channels packages alone. Change the builder, not the scene.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlChannelsPhase6Builder
    {
        public const string Phase = "Phase6";
        public const string Menu = "Sonosthesia/Control Channels/Phase 6/";

        public const string StrikeDetail = "1 Strike Detail";
        public const string TouchDetail = "2 Touch Detail";
        public static readonly string[] SceneNames = { StrikeDetail, TouchDetail };

        public static string PhaseFolder => $"{SceneRoot}/{Phase}";
        public static string ScenePath(string name) => $"{PhaseFolder}/{name}.unity";

        [MenuItem(Menu + "Create All")]
        public static void CreateAll()
        {
            CreateStrikeDetail();
            CreateTouchDetail();
        }

        private static LineRenderer Line(string name, Transform parent, Material material, Color color, float width)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled = false;
            return line;
        }

        private static Transform Bar(string name, Transform parent, Material material, float x)
        {
            GameObject bar = Shape(PrimitiveType.Cube, name, material, parent);
            bar.transform.localPosition = new Vector3(x, 0f, 0f);
            bar.transform.localScale = new Vector3(0.04f, 0.002f, 0.04f);
            return bar.transform;
        }

        private static TextMesh Text(string text, Transform parent, Vector3 local, float size, TextAnchor anchor, Color? color = null)
        {
            TextMesh mesh = Label(text, Vector3.zero, size, anchor);
            mesh.transform.SetParent(parent, false);
            mesh.transform.localPosition = local;
            if (color.HasValue) mesh.color = color.Value;
            return mesh;
        }

        // ---------------------------------------------------------------- 1 Strike Detail

        public const float StrikeTail = 6f;
        public const float StrikePeriod = 1f;
        public const float StrikeTravel = 0.2f;
        public const float StrikerRadius = 0.06f;
        public static readonly Vector3 StrikeTarget = new(0f, 0f, -0.1f);
        public const float PlateSharpness = 0.3f, PlateHardness = 0.9f;
        public const float StrikerSharpness = 0.8f, StrikerHardness = 0.6f;
        /// <summary>The bounciness of the striker and the plate, and the bounce threshold the scene sets (m/s).</summary>
        public const float StrikeBounce = 0.7f, StrikeBounceThreshold = 0.2f;
        public const int Columns = 8;
        public static readonly Vector3 ColumnsOrigin = new(-0.91f, 0.01f, 0.5f);
        public static readonly Vector3 ColumnSpacing = new(0.26f, 0f, 0f);
        /// <summary>Metres of bar per unit: incidence, momentum (kg·m/s), part speed (m/s).</summary>
        public const float IncidenceBar = 0.4f, MomentumBar = 0.06f, PartSpeedBar = 0.15f;
        public static readonly Color IncidenceColor = new(0.3f, 0.85f, 0.8f);
        public static readonly Color MomentumColor = new(1f, 0.62f, 0.25f);
        public static readonly Color PartColor = new(0.7f, 0.5f, 1f);

        [MenuItem(Menu + StrikeDetail)]
        public static void CreateStrikeDetail()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0f, 0.85f, -1.75f), new Vector3(20f, 0f, 0f));
            Material plateMaterial = Lit(folder, "Plate", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.3f);
            Material strikerMaterial = Lit(folder, "Striker", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Material incidence = Lit(folder, "Incidence", IncidenceColor, smoothness: 0.5f);
            Material momentum = Lit(folder, "Momentum", MomentumColor, smoothness: 0.5f);
            Material part = Lit(folder, "Part Speed", PartColor, smoothness: 0.5f);
            Material lines = Lines(folder, "Line");
            // Both bounce (combined by their maximum), and the scene lowers PhysX's bounce threshold
            // from the project's 2 m/s while it plays, so that every strike of the sweep comes back
            // at StrikeBounce of its speed along the normal (Design §20.20, S5).
            PhysicsMaterial bouncy = Bouncy(folder, "Striker Bounce", StrikeBounce);
            PhysicsMaterial plateBounce = Bouncy(folder, "Plate Bounce", StrikeBounce);

            Hub(new ChannelDeclaration("collision", ChannelSchemas.CollisionName, initialStrands: 8, maximumStrands: 16, tail: StrikeTail));
            new GameObject("Bounce Threshold").AddComponent<PhysicsBounceThreshold>().Configure(StrikeBounceThreshold);

            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "Plate";
            plate.transform.position = new Vector3(0f, -0.05f, 0f);
            plate.transform.localScale = new Vector3(1.4f, 0.1f, 0.8f);
            plate.GetComponent<Renderer>().sharedMaterial = plateMaterial;
            plate.GetComponent<Collider>().sharedMaterial = plateBounce;
            plate.AddComponent<InteractionEndpoint>();
            plate.AddComponent<ContactProfile>().Configure(PlateSharpness, PlateHardness);
            plate.AddComponent<CollisionChannelSource>().Configure("collision", 0f, 2f);

            GameObject striker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            striker.name = "Striker";
            striker.transform.position = new Vector3(0f, 2f, 0f);
            striker.transform.localScale = Vector3.one * (2f * StrikerRadius);
            striker.GetComponent<Renderer>().sharedMaterial = strikerMaterial;
            striker.GetComponent<Collider>().sharedMaterial = bouncy;
            striker.AddComponent<InteractionEndpoint>();
            striker.AddComponent<ContactProfile>().Configure(StrikerSharpness, StrikerHardness);
            Rigidbody body = striker.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            TextMesh caption = Label("", new Vector3(0f, 0.62f, 0.4f), 0.009f, TextAnchor.LowerCenter);
            caption.name = "Caption";
            new GameObject("Launcher").AddComponent<StrikeLauncher>()
                .Configure(body, StrikeTarget, StrikePeriod, StrikeTravel, StrikerRadius, caption);

            // A strike: two lines at the contact, and a column of three bars in the row behind the plate.
            GameObject prefab = new("Strike");
            LineRenderer normalLine = Line("Normal", prefab.transform, lines, new Color(0.45f, 0.9f, 1f), 0.012f);
            LineRenderer tangentLine = Line("Tangent", prefab.transform, lines, new Color(1f, 0.75f, 0.35f), 0.012f);
            prefab.AddComponent<ContactArrows>().Configure(normalLine, tangentLine, 0.08f, 1.5f);
            GameObject column = new("Column");
            column.transform.SetParent(prefab.transform, false);
            Transform incidenceBar = Bar("Incidence", column.transform, incidence, -0.07f);
            Transform momentumBar = Bar("Momentum", column.transform, momentum, 0f);
            Transform partBar = Bar("Part Speed", column.transform, part, 0.07f);
            TextMesh reading = Text("", column.transform, new Vector3(0f, -0.02f, -0.03f), 0.0045f, TextAnchor.UpperCenter);
            column.SetActive(false);
            prefab.AddComponent<StreamColumn>().Configure(column.transform);
            prefab.AddComponent<StreamBars>().Configure(0.5f, 0.05f,
                new StreamBars.Bar(ChannelSchemas.CollisionFields.Incidence, incidenceBar, IncidenceBar),
                new StreamBars.Bar(ChannelSchemas.CollisionFields.Momentum, momentumBar, MomentumBar),
                new StreamBars.Bar(ChannelSchemas.CollisionFields.PartSpeed, partBar, PartSpeedBar));
            prefab.AddComponent<StreamText>().Configure(reading, "{0:0.00}\n{1:0.0} m/s\n{2:0.00} kg",
                ChannelSchemas.CollisionFields.Incidence, ChannelSchemas.CollisionFields.ApproachSpeed, ChannelSchemas.CollisionFields.Mass);
            GameObject strikePrefab = Prefab(prefab, folder, "Strike");

            GameObject row = new("Columns");
            row.transform.position = ColumnsOrigin;
            row.AddComponent<ColumnRow>().Configure(Columns, ColumnSpacing);
            new GameObject("Strikes").AddComponent<StreamPool>().Configure("collision", strikePrefab, row.transform, 12);
            TextMesh legend = Label("incidence", ColumnsOrigin + new Vector3(-0.16f, 0.3f, 0f), 0.006f, TextAnchor.MiddleRight);
            legend.color = IncidenceColor;
            Label("momentum", ColumnsOrigin + new Vector3(-0.16f, 0.24f, 0f), 0.006f, TextAnchor.MiddleRight).color = MomentumColor;
            Label("part speed", ColumnsOrigin + new Vector3(-0.16f, 0.18f, 0f), 0.006f, TextAnchor.MiddleRight).color = PartColor;

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("1 Strike Detail: a striker meets the plate once a second while the angle, then the speed, then its mass sweeps. " +
                           "At the contact: the normal (blue) as long as the speed along it, the tangent (orange) as long as the speed across. " +
                           "Behind: a column per strike, incidence, momentum and the speed it parted at", true, "collision");
            Save(scene, ScenePath(StrikeDetail));
        }

        // ---------------------------------------------------------------- 2 Touch Detail

        public const float TouchTail = 1.5f;
        public static readonly Vector3 PadSize = new(1.0f, 0.1f, 0.6f);
        public const float PadSharpness = 0.2f, PadHardness = 0.8f;
        public const float ActorSize = 0.06f;
        public static readonly float[] Lanes = { -0.2f, 0f, 0.2f };
        /// <summary>The three actors: name, sharpness, hardness, mass (kg), colour. They differ only by their profiles.</summary>
        public static readonly (string name, float sharpness, float hardness, float mass, Color color)[] Actors =
        {
            ("Sharp Hard Light", 0.9f, 0.9f, 0.05f, new Color(0.95f, 0.85f, 0.4f)),
            ("Middle", 0.5f, 0.5f, 0.2f, new Color(0.85f, 0.6f, 0.3f)),
            ("Blunt Soft Heavy", 0.1f, 0.1f, 0.8f, new Color(0.7f, 0.4f, 0.35f)),
        };
        /// <summary>Where a touch begins, about: the press scripts come down to x = -0.45 m.</summary>
        public const float EntryX = -0.46f;
        public static readonly Vector3 ReadoutOffset = new(1.02f, -0.07f, 0f);
        /// <summary>Metres of bar per unit: depth (m), slide (m), twist (degrees), part speed (m/s).</summary>
        public const float DepthBar = 7f, SlideBar = 0.4f, TwistBar = 0.0007f, PartBar = 0.25f;
        public static readonly Color DepthColor = new(0.3f, 0.85f, 0.8f);
        public static readonly Color SlideColor = new(1f, 0.62f, 0.25f);
        public static readonly Color TwistColor = new(0.55f, 0.85f, 0.35f);

        [MenuItem(Menu + TouchDetail)]
        public static void CreateTouchDetail()
        {
            Scene scene = NewScene();
            string folder = Folder(Phase);
            Stage(new Vector3(0.08f, 0.72f, -1.0f), new Vector3(30f, 0f, 0f));
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material depth = Lit(folder, "Depth", DepthColor, smoothness: 0.5f);
            Material slide = Lit(folder, "Slide", SlideColor, smoothness: 0.5f);
            Material twist = Lit(folder, "Twist", TwistColor, smoothness: 0.5f);
            Material part = Lit(folder, "Part Speed", PartColor, smoothness: 0.5f);

            Hub(new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: 8, maximumStrands: 16, tail: TouchTail));

            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad";
            pad.transform.localScale = PadSize;
            pad.GetComponent<Renderer>().sharedMaterial = padMaterial;
            pad.AddComponent<ContactProfile>().Configure(PadSharpness, PadHardness);
            pad.AddComponent<TouchSource>().Configure("touch", pad.GetComponent<Collider>());

            GameObject actors = new("Actors");
            for (int i = 0; i < Actors.Length; i++)
            {
                var a = Actors[i];
                GameObject actor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                actor.name = a.name;
                actor.transform.SetParent(actors.transform, false);
                actor.transform.localScale = Vector3.one * ActorSize;
                actor.GetComponent<Renderer>().sharedMaterial = Lit(folder, a.name, a.color, smoothness: 0.6f);
                actor.AddComponent<TouchActor>();
                actor.AddComponent<ContactProfile>().Configure(a.sharpness, a.hardness, a.mass);
                PressScript press = actor.AddComponent<PressScript>();
                press.Configure(pad.transform, 0.5f * PadSize.y, 0.5f * ActorSize, Lanes[i]);
                press.Place(0.0);
            }

            // A readout per touch, beside the pad in the actor's lane: four bars and its profile.
            GameObject prefab = new("Readout");
            prefab.AddComponent<StreamPlacement>().Configure(StreamPlacementMode.Vector3Field, ChannelSchemas.TouchFields.StartPosition,
                added: ReadoutOffset);
            Transform depthBar = Bar("Depth", prefab.transform, depth, 0f);
            Transform slideBar = Bar("Slide", prefab.transform, slide, 0.07f);
            Transform twistBar = Bar("Twist", prefab.transform, twist, 0.14f);
            Transform partBar = Bar("Part Speed", prefab.transform, part, 0.21f);
            prefab.AddComponent<StreamBars>().Configure(0.2f, 0.04f,
                new StreamBars.Bar(ChannelSchemas.TouchFields.Depth, depthBar, DepthBar),
                new StreamBars.Bar(ChannelSchemas.TouchFields.Slide, slideBar, SlideBar),
                new StreamBars.Bar(ChannelSchemas.TouchFields.Twist, twistBar, TwistBar, true),
                new StreamBars.Bar(ChannelSchemas.TouchFields.PartSpeed, partBar, PartBar));
            TextMesh reading = Text("", prefab.transform, new Vector3(-0.05f, 0.02f, 0f), 0.0045f, TextAnchor.MiddleRight);
            prefab.AddComponent<StreamText>().Configure(reading, "sharp {0:0.0}  hard {1:0.0}\n{2:0.00} kg  incidence {3:0.00}",
                ChannelSchemas.TouchFields.ActorSharpness, ChannelSchemas.TouchFields.ActorHardness,
                ChannelSchemas.TouchFields.Mass, ChannelSchemas.TouchFields.Incidence);
            GameObject readoutPrefab = Prefab(prefab, folder, "Readout");
            new GameObject("Readouts").AddComponent<StreamPool>().Configure("touch", readoutPrefab, null, 6);

            // Over the back lane's readout, a name per bar.
            Vector3 legend = new(EntryX + ReadoutOffset.x, 0.3f, Lanes[^1] + 0.08f);
            Label("depth", legend, 0.0045f, TextAnchor.LowerCenter).color = DepthColor;
            Label("slide", legend + new Vector3(0.07f, 0.04f, 0f), 0.0045f, TextAnchor.LowerCenter).color = SlideColor;
            Label("twist", legend + new Vector3(0.14f, 0f, 0f), 0.0045f, TextAnchor.LowerCenter).color = TwistColor;
            Label("part speed", legend + new Vector3(0.21f, 0.04f, 0f), 0.0045f, TextAnchor.LowerCenter).color = PartColor;

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("2 Touch Detail: three actors, alike but for their profiles, come down at a slant into the pad, press 2 cm, " +
                           "slide 30 cm, turn half a turn and lift. Beside each lane: depth, slide, twist and the speed it left at, " +
                           "and the profile read off the stream", true, "touch");
            Save(scene, ScenePath(TouchDetail));
        }
    }
}
