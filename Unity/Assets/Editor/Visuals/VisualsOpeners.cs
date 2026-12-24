using System.Linq;
using Sonosthesia.Visuals.Graphs;
using UnityEngine;
using Port = Sonosthesia.Visuals.Graphs.ShaderGraphEdit.Port;

namespace Sonosthesia.Visuals.Demos.Editor
{
    /// <summary>How each copied sample is opened (Design §7). Each edit is one of the four the design allows.</summary>
    public static class VisualsOpeners
    {
        private const string Shaders = VisualsPhase1.Folder + "/Shaders/";

        /// <summary>1, Multi-Strip Periodic Burst: launches from an event, and four values.</summary>
        public static void PeriodicRibbons(string path) => VfxGraphEdit.Edit(path, graph =>
        {
            VfxGraphEdit.Node spawn = graph.Context("VFXBasicSpawner");
            VfxGraphEdit.Node initialize = graph.Context("VFXBasicInitialize");
            VfxGraphEdit.Node update = graph.Context("VFXBasicUpdate");
            VfxGraphEdit.Node head = graph.Context("VFXPlanarPrimitiveOutput");

            graph.FloatAttribute("strength", "How hard a ribbon was launched, 0 to 1; 0 for the effect's own.");
            graph.Event("Launch", initialize);
            graph.Hlsl(initialize, Shaders + "PeriodicRibbons.hlsl", "Launch", -1,
                ("place", graph.Source("position")), ("tint", graph.Source("color")), ("strength", graph.Source("strength")));

            graph.Multiply(graph.Block(spawn, "VFXSpawnerBurst"), "Count",
                graph.Property("OwnSpawn", typeof(float), 1f, "1: the effect launches ribbons by itself, as shipped. 0: only events do."));
            graph.Expose(graph.Feeding(graph.Block(update, "Turbulence"), "Intensity"), "b", "Turbulence", "How strongly the ribbons are stirred towards their tips.");
            graph.Expose(graph.Feeding(graph.Block(update, "SetAttribute"), "_Size"), "b", "Width", "The ribbons' width at their root, in metres.");
            graph.Multiply(graph.Block(head, "SetAttribute", 1), "_Color",
                graph.Property("TipGlow", typeof(float), 1f, "The light at the ribbons' tips; 1 as shipped."));
            graph.Hlsl(graph.Context("VFXQuadStripOutput"), Shaders + "Glow.hlsl", "Shine", -1, ("glow", Glow(graph)));
        });

        /// <summary>3, Orient Advanced: the forces that hold the shards, a kick, and points they part around.</summary>
        public static void Swarm(string path) => VfxGraphEdit.Edit(path, graph =>
        {
            VfxGraphEdit.Node update = graph.Context("VFXBasicUpdate");
            VfxGraphEdit.Node output = graph.Context("VFXPlanarPrimitiveOutput");
            VfxGraphEdit.Node sphere = graph.Block(update, "ConformToSphere");
            VfxGraphEdit.Node turbulence = graph.Block(update, "Turbulence");

            graph.Expose("Sphere");
            graph.Expose(sphere, "attractionForce", "Attraction", "The force that draws a shard to the sphere.");
            graph.Expose(sphere, "stickForce", "StickForce", "The force that holds a shard on the sphere.");
            graph.Expose(turbulence, "Intensity", "Turbulence", "How strongly the shards are stirred.");
            // Unity's graph moves the noise with the total time. The phase is added to it: a Rate control resting at 0
            // speeds the noise up and slows it down without a jump.
            graph.AddTo(turbulence, "FieldTransform.position.y",
                graph.Property("TurbulencePhase", typeof(float), 0f, "Added to the seconds that move the noise. 0 as shipped."));
            VfxGraphEdit.Value size = graph.Property("Size", typeof(float), 1f, "The shards' size; 1 as shipped.");
            graph.Multiply(graph.Block(output, "SetAttribute"), "A", size);
            graph.Multiply(graph.Block(output, "SetAttribute"), "B", size);
            graph.Hlsl(output, Shaders + "Glow.hlsl", "Shine", -1, ("glow", Glow(graph)));
            graph.Hlsl(update, Shaders + "Swarm.hlsl", "Part", -1,
                ("points", graph.Property("Points", typeof(GraphicsBuffer), null, "The points of Visual Points.")),
                ("count", graph.Property("PointCount", typeof(int), 0, "How many points there are.")),
                ("toLocal", graph.WorldToLocal()),
                ("push", graph.Property("PointPush", typeof(float), 60f, "How hard a point pushes the shards away. Nothing without points.")),
                ("kick", graph.Property("Kick", typeof(float), 0f, "Throws the shards outward, in metres per second squared. 0 as shipped.")),
                ("centre", graph.Existing("Sphere", "sphere.transform.position")),
                ("step", graph.DeltaTime()));
        });

        // The points of Visual Points, for a block that reads them.
        private static (string, VfxGraphEdit.Value)[] Points(VfxGraphEdit graph) => new[]
        {
            ("points", graph.Property("Points", typeof(GraphicsBuffer), null, "The points of Visual Points.")),
            ("count", graph.Property("PointCount", typeof(int), 0, "How many points there are.")),
            ("toLocal", graph.WorldToLocal())
        };

        private static VfxGraphEdit.Value Glow(VfxGraphEdit graph) =>
            graph.Property("Glow", typeof(float), 1f, "The brightness of the colours; 1 as shipped.");

        private static VfxGraphEdit.Value OwnSpawn(VfxGraphEdit graph, string what) =>
            graph.Property("OwnSpawn", typeof(float), 1f, $"1: {what}, as shipped. 0: only events do.");

        /// <summary>2, Multi-Strip Spawn Rate: the curl and its pace, width, a tint, and points the ribbons lean towards.</summary>
        public static void FlowingRibbons(string path) => VfxGraphEdit.Edit(path, graph =>
        {
            VfxGraphEdit.Node output = graph.Context("VFXQuadStripOutput");
            graph.Expose(graph.At(14, "Multiply"), "b", "Curl", "How far the ribbons are carried by the noise, in metres.");
            graph.AddTo(graph.At(20, "Add"), "c", graph.Property("CurlPhase", typeof(float), 0f, "Added to what moves the noise. 0 as shipped."));
            graph.Multiply(graph.Block(output, "SetAttribute"), "_Size", graph.Property("Width", typeof(float), 1f, "The ribbons' width; 1 as shipped."));
            graph.Hlsl(output, Shaders + "Glow.hlsl", "Tint", -1,
                ("tint", graph.Property("Tint", typeof(Color), Color.white, "Multiplies Unity's colours. White as shipped.")));
            graph.Hlsl(graph.Context("VFXBasicUpdate"), Shaders + "FlowingRibbons.hlsl", "Lean", -1, Points(graph).Concat(new[]
            {
                ("pull", graph.Property("PointPull", typeof(float), 14f, "How hard a point draws the ribbons. Nothing without points.")),
                ("step", graph.DeltaTime())
            }).ToArray());
        });

        /// <summary>4, Sample Mesh: a statue that can be held, and dissolved by a plane, by chance and by points.</summary>
        public static void DissolvingLion(string path) => VfxGraphEdit.Edit(path, graph =>
        {
            VfxGraphEdit.Node spawn = graph.Context("VFXBasicSpawner"), initialize = graph.Context("VFXBasicInitialize"), update = graph.Context("VFXBasicUpdate");
            graph.Event("Restore", initialize);
            graph.Multiply(graph.Block(spawn, "VFXSpawnerBurst"), "Count", OwnSpawn(graph, "the statue is made again every six seconds"));
            graph.Multiply(graph.At(12, "Multiply"), "c", graph.Property("Wind", typeof(float), 1f, "The wind that takes the grains; 1 as shipped."));
            graph.Multiply(graph.At(18, "Multiply"), "b", graph.Property("Stir", typeof(float), 1f, "The turbulence that takes the grains; 1 as shipped."));
            graph.Hlsl(update, Shaders + "DissolvingLion.hlsl", "Dissolve", 0, Points(graph).Concat(new[]
            {
                ("hold", graph.Property("Hold", typeof(float), 0f, "1: the statue does not dissolve by itself. 0 as shipped.")),
                ("plane", graph.Property("Plane", typeof(float), 0f, "How much of the statue the plane has taken, 0 to 1. 0 as shipped.")),
                ("knock", graph.Property("Knock", typeof(float), 0f, "The share of the grains knocked loose in a second. 0 as shipped.")),
                ("fling", graph.Property("PointFling", typeof(float), 5f, "The speed a point gives the grains it knocks loose. Nothing without points.")),
                ("time", graph.TotalTime()), ("step", graph.DeltaTime())
            }).ToArray());
            graph.Hlsl(graph.Context("VFXURPLitPlanarPrimitiveOutput"), Shaders + "Glow.hlsl", "Shine", -1, ("glow", Glow(graph)));
        });

        /// <summary>5, Strip GPU Event: mushrooms planted by an event, their rise, their caps and their spores.</summary>
        public static void Mushrooms(string path) => VfxGraphEdit.Edit(path, graph =>
        {
            VfxGraphEdit.Node initialize = graph.Context("VFXBasicInitialize", "Initialize Particles"), update = graph.Context("VFXBasicUpdate", "Update Particles");
            VfxGraphEdit.Node caps = graph.Context("VFXComposedParticleOutput", "Mushroom Mesh");
            graph.FloatAttribute("strength", "How strongly a mushroom was planted, 0 to 1; 0 for the effect's own.");
            graph.Event("Grow", initialize);
            graph.Hlsl(initialize, Shaders + "Mushrooms.hlsl", "Plant", -1, ("place", graph.Source("position")), ("strength", graph.Source("strength")));
            graph.Multiply(graph.Block(graph.Context("VFXBasicSpawner"), "VFXSpawnerBurst"), "Count", OwnSpawn(graph, "a cluster grows every nine seconds"));
            graph.Multiply(graph.At(5, "Multiply"), "d", graph.Property("Rise", typeof(float), 1f, "How fast the mushrooms rise; 1 as shipped."));
            graph.Multiply(graph.Block(caps, "SetAttribute"), "_Scale", graph.Property("CapSize", typeof(float), 1f, "The size of the caps; 1 as shipped."));
            // Unity's caps burst once, at half their life. The same burst can be asked for at any time.
            graph.AlsoWhile(graph.Block(update, "TriggerEvent", 2), graph.Property("Spores", typeof(float), 0f, "Above 0, every cap gives off spores. 0 as shipped."));
            VfxGraphEdit.Value glow = Glow(graph);
            graph.Hlsl(caps, Shaders + "Glow.hlsl", "Shine", -1, ("glow", glow));
            graph.Hlsl(graph.Context("VFXURPLitQuadStripOutput", "Mushroom Stem strip"), Shaders + "Glow.hlsl", "Shine", -1, ("glow", glow));
        });

        /// <summary>6, Pivot Advanced: petals that are held, open faster, and are shed by chance or by a point.</summary>
        public static void Roses(string path) => VfxGraphEdit.Edit(path, graph =>
        {
            VfxGraphEdit.Node initialize = graph.At(1, "VFXBasicInitialize"), update = graph.Context("VFXBasicUpdate"), petals = graph.At(49, "VFXComposedParticleOutput");
            graph.Event("Bloom", initialize);
            graph.Multiply(graph.Block(graph.At(0, "VFXBasicSpawner"), "VFXSpawnerConstantRate"), "Rate", OwnSpawn(graph, "petals open without end"));
            graph.Expose(graph.Block(update, "Turbulence"), "Intensity", "Wind", "How strongly the falling petals are stirred.");
            graph.Hlsl(update, Shaders + "Roses.hlsl", "Shed", 0, Points(graph).Concat(new[]
            {
                ("hold", graph.Property("Hold", typeof(float), 0f, "1: open petals stay until they are shed. 0 as shipped.")),
                ("pace", graph.Property("Pace", typeof(float), 1f, "How fast a petal opens; 1 as shipped.")),
                ("shed", graph.Property("Shed", typeof(float), 0f, "The share of the petals shed in a second. 0 as shipped.")),
                ("fling", graph.Property("PointFling", typeof(float), 1.4f, "How far a point throws the petals it touches. Nothing without points.")),
                ("time", graph.TotalTime()), ("step", graph.DeltaTime())
            }).ToArray());
            graph.Hlsl(petals, Shaders + "Glow.hlsl", "Shine", -1, ("glow", Glow(graph)));
        });

        /// <summary>7, Trigger Event on Collide: darts thrown at a place, the shaking of those that stick, the light of the score.</summary>
        public static void Darts(string path) => VfxGraphEdit.Edit(path, graph =>
        {
            VfxGraphEdit.Node initialize = graph.At(1, "VFXBasicInitialize");
            graph.FloatAttribute("strength", "1 for a dart thrown by an event; 0 for the effect's own.");
            graph.Event("Throw", initialize);
            graph.Multiply(graph.Block(graph.At(0, "VFXBasicSpawner"), "VFXSpawnerBurst"), "Count", OwnSpawn(graph, "darts are thrown by themselves"));
            graph.Hlsl(initialize, Shaders + "Darts.hlsl", "Throw", -1, ("place", graph.Source("position")), ("tint", graph.Source("color")),
                ("strength", graph.Source("strength")), ("flight", graph.Property("Flight", typeof(float), 0.3f, "Seconds a thrown dart is in the air.")));
            graph.Multiply(graph.At(14, "Multiply"), "b", graph.Property("Shake", typeof(float), 1f, "How far a dart that strikes shakes; 1 as shipped."));
            graph.Multiply(graph.At(53, "Multiply"), "b", graph.Property("ScoreGlow", typeof(float), 1f, "The light of the score; 1 as shipped."));
            graph.Hlsl(graph.At(3, "VFXComposedParticleOutput"), Shaders + "Glow.hlsl", "Shine", -1, ("glow", Glow(graph)));
        });

        /// <summary>8, TexIndex Advanced: a clock of its own, tearing, lightning, and a hologram that can be held.</summary>
        public static void Hologram(string path) => VfxGraphEdit.Edit(path, graph =>
        {
            graph.Retime(graph.Property("OwnTime", typeof(float), 1f, "1: the picture flickers with the time, as shipped. 0: with the phase alone."),
                graph.Property("Phase", typeof(float), 0f, "Added to the seconds that move the flicker. 0 as shipped."));
            VfxGraphEdit.Node lightning = graph.At(72, "VFXBasicInitialize");
            graph.Event("Lightning", lightning);
            graph.Multiply(graph.Block(graph.At(71, "VFXBasicSpawner"), "VFXSpawnerConstantRate"), "Rate", OwnSpawn(graph, "lightning strikes for the first seconds of each round"));
            VfxGraphEdit.Value hold = graph.Property("Hold", typeof(float), 0f, "1: the hologram stays when it has been built. 0 as shipped.");
            foreach (int update in new[] { 2, 23, 27, 36, 52, 126 })
                graph.Hlsl(graph.At(update, "VFXBasicUpdate"), Shaders + "HologramUpdate.hlsl", "Hold", -1, ("hold", hold));
            graph.Hlsl(graph.At(27, "VFXBasicUpdate"), Shaders + "HologramSpin.hlsl", "Spin", -1,
                ("spin", graph.Property("Spin", typeof(float), 0f, "Turns the cube, in degrees per second squared. 0 as shipped.")), ("step", graph.DeltaTime()));
            (string, VfxGraphEdit.Value)[] tear = Points(graph).Concat(new[]
            {
                ("tear", graph.Property("Tear", typeof(float), 0f, "How far the picture's slices are pulled apart, in metres. 0 as shipped.")),
                ("step", graph.Property("TearStep", typeof(float), 0f, "Another number, other slices.")),
                ("toss", graph.Property("PointToss", typeof(float), 0.45f, "How far a point tears the picture around it. Nothing without points."))
            }).ToArray();
            VfxGraphEdit.Value glow = Glow(graph);
            foreach ((int output, string type) in new[]
                     {
                         (3, "VFXPlanarPrimitiveOutput"), (97, "VFXPlanarPrimitiveOutput"), (106, "VFXPlanarPrimitiveOutput"), (37, "VFXPlanarPrimitiveOutput"),
                         (53, "VFXPlanarPrimitiveOutput"), (57, "VFXPlanarPrimitiveOutput"), (128, "VFXPlanarPrimitiveOutput"),
                         (28, "VFXComposedParticleOutput"), (29, "VFXComposedParticleOutput")
                     })
            {
                VfxGraphEdit.Node drawn = graph.At(output, type);
                if (type == "VFXPlanarPrimitiveOutput")
                {
                    graph.Hlsl(drawn, Shaders + "Hologram.hlsl", "Tear", -1, tear);
                    graph.Hlsl(drawn, Shaders + "Glow.hlsl", "Shine", -1, ("glow", glow));
                }
                else graph.Hlsl(drawn, Shaders + "HologramCubes.hlsl", "Jolt", -1, tear.Where(t => t.Item1 is "tear" or "step").ToArray());
            }
        });

        private const string Surfaces = Shaders + "Surfaces.hlsl";

        /// <summary>The board of scene 7, which Unity draws beside its effect: how bright it is.</summary>
        public static void DartBoard(string path) => ShaderGraphEdit.Edit(path, graph =>
            graph.Through(graph.Output("SurfaceDescription.BaseColor"), "Base Color", Port.Color, Surfaces, "Shine", ("Glow", Port.Float, graph.Float("Glow", "_Glow", 1f), null)));

        /// <summary>9, Hex Grid: the scale and the lines, and light from a spectrum and from points.</summary>
        public static void HexTiles(string path) => ShaderGraphEdit.Edit(path, graph =>
        {
            ShaderGraphEdit.Node grid = graph.Find("Hex Grid");
            ShaderGraphEdit.Node scale = graph.Expose(grid, "Scale", "Scale", "_Scale");
            graph.Expose(grid, "LineWidth", "Line Width", "_LineWidth");
            ShaderGraphEdit.Node light = graph.Hlsl(Shaders + "HexTiles.hlsl", "HexTiles",
                new[]
                {
                    ("World", Port.Vector3), ("UV", Port.Vector2), ("Scale", Port.Vector2), ("Grid", Port.Float), ("TileID", Port.Float),
                    ("LowBand", Port.Color), ("HighBand", Port.Color), ("PointColor", Port.Color),
                    ("RingSpeed", Port.Float), ("RingWidth", Port.Float), ("RingLife", Port.Float)
                },
                new[] { ("Light", Port.Color) });
            graph.Connect(graph.WorldPosition(), null, light, "World");
            graph.Connect(graph.Uv(), null, light, "UV");
            graph.Connect(scale, null, light, "Scale");
            graph.Connect(grid, "Grid", light, "Grid");
            graph.Connect(grid, "TileID", light, "TileID");
            graph.Connect(graph.Colour("Low Band", "_LowBand", new Color(1f, 0.12f, 0.03f)), null, light, "LowBand");
            graph.Connect(graph.Colour("High Band", "_HighBand", new Color(0.05f, 0.35f, 1f)), null, light, "HighBand");
            graph.Connect(graph.Colour("Point Colour", "_PointColor", new Color(1f, 0.85f, 0.5f)), null, light, "PointColor");
            graph.Connect(graph.Float("Ring Speed", "_RingSpeed", 6f), null, light, "RingSpeed");
            graph.Connect(graph.Float("Ring Width", "_RingWidth", 0.35f), null, light, "RingWidth");
            graph.Connect(graph.Float("Ring Life", "_RingLife", 1.5f), null, light, "RingLife");
            graph.Connect(light, "Light", graph.Output("SurfaceDescription.Emission"), "Emission");
        });

        // Emission of Unity's own colour: nothing at rest. The base colour must have been read before.
        private static void Emit(ShaderGraphEdit graph, ShaderGraphEdit.Node colour, string output, float contrast = 1f)
        {
            ShaderGraphEdit.Node light = graph.Hlsl(Surfaces, "Emit",
                new[] { ("Base", Port.Color), ("World", Port.Vector3), ("Tint", Port.Color), ("Glow", Port.Float), ("PointGlow", Port.Float), ("Contrast", Port.Float) },
                new[] { ("Out", Port.Color) });
            graph.Connect(colour, output, light, "Base");
            graph.Connect(graph.WorldPosition(), null, light, "World");
            graph.Connect(graph.Colour("Tint", "_Tint", Color.white), null, light, "Tint");
            graph.Connect(graph.Float("Glow", "_Glow", 0f), null, light, "Glow");
            graph.Connect(graph.Float("Point Glow", "_PointGlow", 0.8f), null, light, "PointGlow");
            graph.Connect(graph.Float("Contrast", "_Contrast", contrast), null, light, "Contrast");
            graph.Connect(light, "Out", graph.Output("SurfaceDescription.Emission"), "Emission");
        }

        /// <summary>10, Gerstner Wave: a phase, the height and the sharpness of the three waves, rings of what falls in, light in the crests.</summary>
        public static void Ocean(string path)
        {
            // Unity's wave reads the time inside its sub graph.
            ShaderGraphEdit.Edit(path.Replace(".shadergraph", ".shadersubgraph"), graph =>
                graph.Through(graph.At(9, "MultiplyNode"), "B", Port.Float, Surfaces, "Drift",
                    ("Own", Port.Float, graph.Float("OwnTime", "_OwnTime", 1f), null), ("Phase", Port.Float, graph.Float("Phase", "_Phase", 0f), null)));
            ShaderGraphEdit.Edit(path, graph =>
            {
                ShaderGraphEdit.Node sum = graph.At(15, "AddNode");
                ShaderGraphEdit.Node[] waves = { graph.At(9, "SubGraphNode"), graph.At(10, "SubGraphNode"), graph.At(11, "SubGraphNode") };
                ShaderGraphEdit.Node height = graph.Float("Height", "_Height", 1f), sharpness = graph.Float("Sharpness", "_Sharpness", 1f), phase = graph.Float("Phase", "_Phase", 0f);
                foreach (ShaderGraphEdit.Node wave in waves)
                {
                    graph.Through(wave, "WaveHeight", Port.Float, Surfaces, "Scaled", ("Factor", Port.Float, height, null));
                    graph.Through(wave, "PeakSharpness", Port.Float, Surfaces, "Scaled", ("Factor", Port.Float, sharpness, null));
                    graph.Connect(phase, null, wave, "Phase");
                }
                ShaderGraphEdit.Node world = graph.WorldPosition(), centre = graph.ObjectNode();
                graph.Through(sum, "B", Port.Vector3, Surfaces, "Ripple", ("World", Port.Vector3, world, null),
                    ("Height", Port.Float, graph.Float("Ripple", "_Ripple", 0.1f), null));
                ShaderGraphEdit.Node light = graph.Hlsl(Surfaces, "Crests", new[]
                {
                    ("World", Port.Vector3), ("Centre", Port.Vector3), ("Tint", Port.Color), ("Glow", Port.Float), ("Crest", Port.Float), ("RingGlow", Port.Float)
                }, new[] { ("Out", Port.Color) });
                graph.Connect(graph.WorldPosition(), null, light, "World");
                graph.Connect(graph.ObjectNode(), "Position", light, "Centre");
                graph.Connect(graph.Colour("Tint", "_Tint", new Color(0.25f, 0.7f, 1f)), null, light, "Tint");
                graph.Connect(graph.Float("Glow", "_Glow", 0f), null, light, "Glow");
                graph.Connect(graph.Float("Crest", "_Crest", 0.22f), null, light, "Crest");
                graph.Connect(graph.Float("Ring Glow", "_RingGlow", 0.4f), null, light, "RingGlow");
                graph.Connect(light, "Out", graph.Output("SurfaceDescription.Emission"), "Emission");
            });
        }

        /// <summary>11, Animated Flag: a phase in the place of the clock, points that hold the cloth, light.</summary>
        public static void Flag(string path) => ShaderGraphEdit.Edit(path, graph =>
        {
            ShaderGraphEdit.Node sum = graph.At(20, "AddNode"), place = graph.At(15, "CombineNode");
            graph.Through(sum, "B", Port.Float, Surfaces, "Drift",
                ("Own", Port.Float, graph.Float("Own Motion", "_OwnMotion", 1f), null), ("Phase", Port.Float, graph.Float("Phase", "_Phase", 0f), null));
            graph.Through(place, "B", Port.Float, Surfaces, "Hold", ("World", Port.Vector3, graph.WorldPosition(), null),
                ("Press", Port.Float, graph.Float("Press", "_Press", 0.12f), null));
            ShaderGraphEdit.Node light = graph.Hlsl(Surfaces, "Folds",
                new[] { ("World", Port.Vector3), ("Centre", Port.Vector3), ("Tint", Port.Color), ("Glow", Port.Float), ("Depth", Port.Float), ("PointGlow", Port.Float) },
                new[] { ("Out", Port.Color) });
            graph.Connect(graph.WorldPosition(), null, light, "World");
            graph.Connect(graph.ObjectNode(), "Position", light, "Centre");
            graph.Connect(graph.Colour("Tint", "_Tint", Color.white), null, light, "Tint");
            graph.Connect(graph.Float("Glow", "_Glow", 0f), null, light, "Glow");
            graph.Connect(graph.Float("Depth", "_Depth", 0.25f), null, light, "Depth");
            graph.Connect(graph.Float("Point Glow", "_PointGlow", 0.8f), null, light, "PointGlow");
            graph.Connect(light, "Out", graph.Output("SurfaceDescription.Emission"), "Emission");
        });

        /// <summary>12, Bend Deformer: each blade leans its own way, with a sway, the ring of a pulse and points that part it.</summary>
        public static void Grass(string path) => ShaderGraphEdit.Edit(path, graph =>
        {
            ShaderGraphEdit.Node bend = graph.Find("Bend Deformer"), amount = graph.At(9, "PropertyNode");
            ShaderGraphEdit.Node root = graph.ObjectNode(), sway = graph.Float("Sway", "_Sway", 0f), phase = graph.Float("Phase", "_Phase", 0f), gust = graph.Float("Gust", "_Gust", 0f);
            graph.Through(bend, "BendDirection", Port.Vector2, Surfaces, "LeanTo", ("Amount", Port.Float, amount, null), ("Root", Port.Vector3, root, "Position"),
                ("Sway", Port.Float, sway, null), ("Phase", Port.Float, phase, null), ("Gust", Port.Float, gust, null));
            graph.Through(bend, "BendIntensity", Port.Float, Surfaces, "LeanBy", ("Root", Port.Vector3, root, "Position"),
                ("Sway", Port.Float, sway, null), ("Phase", Port.Float, phase, null), ("Gust", Port.Float, gust, null));
            ShaderGraphEdit.Node light = graph.Hlsl(Surfaces, "Tips",
                new[] { ("World", Port.Vector3), ("Root", Port.Vector3), ("Tint", Port.Color), ("Glow", Port.Float), ("RingGlow", Port.Float) }, new[] { ("Out", Port.Color) });
            graph.Connect(graph.WorldPosition(), null, light, "World");
            graph.Connect(graph.ObjectNode(), "Position", light, "Root");
            graph.Connect(graph.Colour("Tint", "_Tint", new Color(0.45f, 1f, 0.4f)), null, light, "Tint");
            graph.Connect(graph.Float("Glow", "_Glow", 0f), null, light, "Glow");
            graph.Connect(graph.Float("Ring Glow", "_RingGlow", 0f), null, light, "RingGlow");
            graph.Connect(light, "Out", graph.Output("SurfaceDescription.Emission"), "Emission");
        });

        /// <summary>13, SDF Shapes: the size, the sides and the roundness of the shapes, a swelling near a point, light.</summary>
        public static void Shapes(string path) => ShaderGraphEdit.Edit(path, graph =>
        {
            ShaderGraphEdit.Node shape = graph.At(9, "KeywordNode"), size = graph.Float("Size", "_Size", 1f), swell = graph.Float("Swell", "_Swell", 0.7f), centre = graph.ObjectNode();
            ShaderGraphEdit.Node[] shapes = { graph.At(10, "SubGraphNode"), graph.At(11, "SubGraphNode"), graph.At(12, "SubGraphNode"), graph.At(13, "SubGraphNode"), graph.At(14, "SubGraphNode") };
            foreach (ShaderGraphEdit.Node part in shapes)
                graph.Through(part, "WidthHeight", Port.Vector2, Surfaces, "Swell", ("Factor", Port.Float, size, null), ("Centre", Port.Vector3, centre, "Position"),
                    ("Swell", Port.Float, swell, null));
            ShaderGraphEdit.Node sides = graph.Expose(shapes[1], "Sides", "Sides", "_Sides");
            graph.Connect(sides, null, shapes[3], "Sides");
            graph.Expose(shapes[3], "Roundness", "Roundness", "_Roundness");
            graph.Expose(shapes[4], "Radius", "Radius", "_Radius");
            Emit(graph, shape, "Out");
        });

        /// <summary>14, Flow Mapping: the strength of the flow, a phase in the place of the clock, points it runs away from, light.</summary>
        public static void Flow(string path) => ShaderGraphEdit.Edit(path, graph =>
        {
            ShaderGraphEdit.Node flow = graph.Find("UV Flow Map"), colour = graph.At(13, "LerpNode");
            graph.Expose(flow, "Strength", "Strength", "_Strength");
            graph.Through(flow, "Flow Time", Port.Float, Surfaces, "Drift",
                ("Own", Port.Float, graph.Float("Own Motion", "_OwnMotion", 1f), null), ("Phase", Port.Float, graph.Float("Phase", "_Phase", 0f), null));
            graph.Through(flow, "Flow Map", Port.Vector3, Surfaces, "Push", ("World", Port.Vector3, graph.WorldPosition(), null),
                ("Push", Port.Float, graph.Float("Push", "_Push", 2f), null));
            Emit(graph, colour, "Out", 3f);
        });

        /// <summary>15, Interior Cubemapping: the light of each room.</summary>
        public static void Windows(string path) => ShaderGraphEdit.Edit(path, graph =>
        {
            ShaderGraphEdit.Node lights = graph.At(24, "MultiplyNode");
            graph.Through(lights, "B", Port.Float, Surfaces, "Rooms",
                ("Object", Port.Vector3, graph.ObjectPosition(), null), ("World", Port.Vector3, graph.WorldPosition(), null),
                ("Count", Port.Float, graph.Float("Rooms", "_Rooms", 4f), null), ("Own", Port.Float, graph.Float("Own Lights", "_OwnLights", 1f), null),
                ("Low", Port.Float, graph.Float("Low", "_Low", 0f), null), ("Middle", Port.Float, graph.Float("Middle", "_Middle", 0f), null),
                ("High", Port.Float, graph.Float("High", "_High", 0f), null), ("Step", Port.Float, graph.Float("Step", "_Step", 0f), null),
                ("Share", Port.Float, graph.Float("Share", "_Share", 0.5f), null));
        });
    }
}
