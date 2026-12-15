using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using Unity.GraphToolkit.Editor;
using Sonosthesia.Xas;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Timeline;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;
using Kit = Sonosthesia.Editor.Phase9DemoKit;

namespace Sonosthesia.Editor
{
    /// <summary>
    /// The Phase 9 display scenes (plan §9): D0 on the conformance fixture,
    /// committed and tested exactly; D1 to D8 on the imported demo track,
    /// one per family of signals. Each builder is a list of kit elements;
    /// what the track lacks is left out and logged. Output names of D0 are
    /// mirrored by <c>ControlSignalsPhase9SceneTests</c>: change both together.
    /// </summary>
    public static class Phase9DisplayScenes
    {
        public const string Folder = Kit.Root + "/Display";
        private const string Menu = MenuRoot + "Phase 9/Display/";

        public static readonly Color[] Clusters =
        {
            new(0.9f, 0.3f, 0.2f), new(0.2f, 0.5f, 0.95f), new(0.3f, 0.8f, 0.4f),
            new(0.95f, 0.75f, 0.2f), new(0.7f, 0.35f, 0.9f), new(0.2f, 0.85f, 0.85f)
        };

        public static readonly Color[] Roles =
        {
            new(0.35f, 0.55f, 0.95f), new(0.85f, 0.85f, 0.85f), new(0.95f, 0.25f, 0.3f),
            new(0.3f, 0.3f, 0.35f), new(0.95f, 0.6f, 0.2f), new(0.4f, 0.75f, 0.5f)
        };

        private static readonly Color Accent = new(1f, 0.55f, 0.2f);
        private static readonly Color Cool = new(0.3f, 0.7f, 1f);
        private static readonly string[] PitchClasses = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        [MenuItem(MenuRoot + "Phase 9/Create All")]
        public static void CreateAll()
        {
            FixtureShowcase();
            if (!Phase9DemoTrack.IsImported)
            {
                Debug.LogWarning("Phase 9: only D0 was built. Import a demo track (Phase 9 > Import Demo Track) for the others.");
                return;
            }
            Structure();
            MusicalTime();
            Harmony();
            Mood();
            Stems();
            Drums();
            Spectrum();
            Notes();
            Phase9PhysicsScenes.CreateAll();
        }

        // ---- D0 -------------------------------------------------------------

        public const string FixtureName = "00_FixtureShowcase";
        public const string FixtureTimelinePath = Folder + "/" + FixtureName + ".playable";

        private static (Xas2Analysis, TimelineAsset, AudioClip) Fixture()
        {
            Xas2Analysis analysis = ImportFixture();
            EnsureFolder(Folder);
            TimelineAsset timeline = NewTimeline(FixtureTimelinePath);
            Kit.AddXas2Clip(timeline, analysis);
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssets();
            return (analysis, timeline, null);
        }

        [MenuItem(Menu + "0 Fixture Showcase")]
        public static void FixtureShowcase()
        {
            Kit kit = Kit.Stage(Folder, FixtureName, "Fixture Showcase",
                "The conformance fixture: section, chord and title text from the file; bar, beat and bass note through Text Value; " +
                "glides between sections and chords; roles through a label map; eight spectrum bars; the timbre point; the kick light.",
                Fixture);

            // Text from the file.
            using (kit.Group("Text"))
            {
                kit.StreamLabel("Section Label", new Vector3(-5, 4.9f, 0), "structure.sections", "Section {label} · {bars:0} bars");
                kit.StreamLabel("Next Section Label", new Vector3(5, 4.9f, 0), "structure.sections", "next: {label}", Xas2TextWhich.Next);
                kit.StreamLabel("Chord Label", new Vector3(-5, 4.2f, 0), "harmony.chords", "{label}");
                kit.MetadataLabel("Title Label", new Vector3(5, 4.2f, 0), "title", "{0}");

                // Numbers as text.
                Xas2SegmentNode bars = kit.Segment("bar.bars", "number");
                Xas2EventsNode beats = kit.Events("beat.beats", "index");
                kit.ValueLabel("Bar And Beat", new Vector3(-5, 3.5f, 0), "bar {0} · beat {1}", 0.5f,
                    new TextArg(bars, Xas2SegmentNode.ValuePort, TextValueMode.Integer),
                    new TextArg(beats, Xas2EventsNode.PreviousValuePort, TextValueMode.Integer, add: 1));
                Xas2EventsNode bass = kit.Events("bass.notes", "pitch");
                kit.ValueLabel("Bass Note", new Vector3(5, 3.5f, 0), "bass {0}", 0.5f,
                    new TextArg(bass, Xas2EventsNode.PreviousValuePort, TextValueMode.NoteName));
            }

            // The section block: from one cluster's colour to the next over two bars.
            using (kit.Group("Section"))
            {
                Xas2GlideNode sections = kit.Glide("structure.sections", "cluster", "2 bars");
                SectionBlend(kit, sections, kit.Shape("Section Block", PrimitiveType.Cube, new Vector3(-8, 1, 0), Vector3.one * 1.6f, Color.white),
                    "section.block.color");
                kit.Label("structure.sections\nglide cluster", new Vector3(-8, -0.3f, -1.4f), 0.22f);
            }

            // The chord sphere: the root as a hue, the short way round the circle.
            using (kit.Group("Chord"))
            {
                Xas2GlideNode chords = kit.Glide("harmony.chords", "root", "1 beat", wrap: 12f);
                FromHsvNode hue = kit.Hue(kit.Times(chords, Xas2GlideNode.ValuePort, 1f / 12f), "Out");
                kit.DriveColour(kit.Shape("Chord Sphere", PrimitiveType.Sphere, new Vector3(-5.6f, 1, 0), Vector3.one * 1.5f, Color.gray, true),
                    hue, "Color", "chord.sphere.color", emissive: true, gain: 2f);
                kit.Label("harmony.chords\nglide root", new Vector3(-5.6f, -0.3f, -1.4f), 0.22f);
            }

            // The role block: a number per role through the label map.
            using (kit.Group("Role"))
            {
                Xas2SegmentNode roles = kit.Segment("structure.roles", "@label", labelMap: "intro=0, peak=1, break=2, outro=3");
                kit.DriveColour(kit.Shape("Role Block", PrimitiveType.Cube, new Vector3(-3.2f, 1, 0), Vector3.one * 1.6f, Color.white),
                    kit.Palette(Roles, roles, Xas2SegmentNode.ValuePort), "Out", "role.block.color");
                kit.Label("structure.roles\nlabel map", new Vector3(-3.2f, -0.3f, -1.4f), 0.22f);
            }

            // Eight spectrum bars from one node: its elements are the lanes of one wire.
            using (kit.Group("Spectrum"))
            {
                kit.Bars("Bars", Kit.Range(8), kit.ElementLanes("mix.spectrum", 0, 8), Xas2ElementsNode.LanePort, "spectrum.{i}",
                    i => new Kit.Element($"Spectrum {i}", new Vector3(-1.2f + i * 0.7f, 0, 0), Color.Lerp(Cool, Accent, i / 7f)),
                    maxHeight: 3f, width: 0.5f, label: false);
                kit.Label("mix.spectrum, XAS Elements", new Vector3(1.25f, -0.3f, -1.4f), 0.22f, width: 5f);
            }

            // The timbre point moves inside a box of 2 units.
            using (kit.Group("Timbre"))
            {
                Xas2ValueNode timbre = kit.Value("timbre.position", type: ControlValueTypeOption.Vector3);
                GameObject point = kit.Shape("Timbre Point", PrimitiveType.Sphere, new Vector3(5.5f, 0.4f, -0.4f), Vector3.one * 0.35f, Cool);
                kit.DrivePosition(point, kit.Times3(timbre, Xas2ValueNode.ValuePort, 2f), "Out", "timbre.point.position");
                kit.Shape("Timbre Box", PrimitiveType.Cube, new Vector3(6.5f, 1.4f, 1.8f), new Vector3(2.2f, 2.2f, 0.05f), new Color(0.2f, 0.21f, 0.25f));
                kit.Label("timbre.position", new Vector3(6.5f, -0.3f, -1.4f), 0.22f);
            }

            // The kick: a lamp and a light.
            using (kit.Group("Kick"))
            {
                Xas2EnvelopeNode kick = kit.Punch("drums.hits", "kick", scaleBy: "velocity");
                kit.Lamp("Kick Lamp", new Vector3(9, 1, 0), Accent, kick, Xas2EnvelopeNode.ValuePort);
                kit.Flash("Kick Light", new Vector3(9, 2.5f, -1.5f), Accent, kick, Xas2EnvelopeNode.ValuePort);
            }
            kit.Finish();
        }

        /// <summary>From and To into two palettes, mixed by Mix: the colour of a glide between clusters.</summary>
        private static void SectionBlend(Kit kit, Xas2GlideNode glide, GameObject block, string output)
        {
            SelectNNode from = kit.Palette(Clusters, glide, Xas2GlideNode.FromPort);
            SelectNNode to = kit.Palette(Clusters, glide, Xas2GlideNode.ToPort);
            var lerp = kit.Node<LerpNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Color);
            kit.Wire(from, "Out", lerp, "A");
            kit.Wire(to, "Out", lerp, "B");
            kit.Wire(glide, Xas2GlideNode.MixPort, lerp, "T");
            kit.DriveColour(block, lerp, "Out", output);
        }

        // ---- D1 -------------------------------------------------------------

        [MenuItem(Menu + "1 Structure")]
        public static void Structure()
        {
            Kit kit = Kit.Stage(Folder, "01_Structure", "Structure",
                "Sections, roles, phrases, drops and builds. Section colour glides over two bars; the drop column rises over four.",
                Kit.DemoTrack);
            using (kit.Group("Text"))
            {
                if (kit.Has("section labels", "structure.sections"))
                {
                    string occurrence = kit.HasAttribute("structure.sections", "occurrence") ? " · time {occurrence:0}" : "";
                    kit.StreamLabel("Section Label", new Vector3(-5, 4.9f, 0), "structure.sections", "Section {label}" + occurrence + " · {bars:0} bars");
                    kit.StreamLabel("Next Section Label", new Vector3(5, 4.9f, 0), "structure.sections", "next: {label}", Xas2TextWhich.Next);
                }
                if (kit.Has("role label", "structure.roles"))
                    kit.StreamLabel("Role Label", new Vector3(-5, 4.2f, 0), "structure.roles", "role: {label}");
                kit.MetadataLabel("Form Label", new Vector3(-5, 2.8f, 0), "structure.form", "form {0}");

                var args = new List<TextArg>();
                if (kit.Has("phrase number", "structure.phrases"))
                    args.Add(new TextArg(kit.Segment("structure.phrases", "index"), Xas2SegmentNode.ValuePort, TextValueMode.Integer));
                if (kit.Has("bar number", "bar.bars"))
                    args.Add(new TextArg(kit.Segment("bar.bars", "number"), Xas2SegmentNode.ValuePort, TextValueMode.Integer));
                if (args.Count == 2)
                    kit.ValueLabel("Phrase And Bar", new Vector3(-5, 3.5f, 0), "phrase {0} · bar {1}", 0.5f, args.ToArray());
            }

            using (kit.Group("Section"))
            if (kit.Has("section block", "structure.sections"))
            {
                SectionBlend(kit, kit.Glide("structure.sections", "cluster", "2 bars"),
                    kit.Shape("Section Block", PrimitiveType.Cube, new Vector3(-8, 1, 0), Vector3.one * 1.6f, Color.white), "section.block.color");
                kit.Label("structure.sections\ncluster", new Vector3(-8, -0.3f, -1.4f), 0.22f);
                if (kit.HasAttribute("structure.sections", "intensity"))
                    kit.Bar("section intensity", new Vector3(-6, 0, 0), Accent, kit.Glide("structure.sections", "intensity", "1 bar"),
                        Xas2GlideNode.ValuePort, maxHeight: 2f);
                Xas2SegmentNode section = kit.Segment("structure.sections", unit: Xas2Unit.Bar);
                kit.Meter("section progress", new Vector3(4, 3.9f, 0), Cool, section, Xas2SegmentNode.ProgressPort, 3f);
                var ceiling = kit.Node<QuantiseNode>("Mode", ControlQuantiseMode.Ceiling);
                kit.Wire(section, Xas2SegmentNode.RemainingPort, ceiling, "In");
                kit.ValueLabel("Bars Left", new Vector3(8.7f, 3.9f, 0), "{0} bars left", 0.45f,
                    new TextArg(ceiling, "Out", TextValueMode.Integer));
            }
            using (kit.Group("Role"))
            if (kit.Has("role block", "structure.roles"))
            {
                Xas2SegmentNode roles = kit.Segment("structure.roles", "@label",
                    labelMap: "intro=0, main=1, peak=2, break=3, build=4, outro=5");
                kit.DriveColour(kit.Shape("Role Block", PrimitiveType.Cube, new Vector3(-3.8f, 1, 0), Vector3.one * 1.6f, Color.white),
                    kit.Palette(Roles, roles, Xas2SegmentNode.ValuePort), "Out", "role.block.color");
                kit.Label("structure.roles", new Vector3(-3.8f, -0.3f, -1.4f), 0.22f);
            }
            using (kit.Group("Drops"))
            if (kit.Has("drop column", "structure.drops"))
            {
                kit.Bar("structure.drops approach", new Vector3(-1.4f, 0, 0), new Color(0.95f, 0.3f, 0.5f),
                    kit.Approach("structure.drops", "4 bars"), Xas2ApproachNode.ValuePort);
                Xas2EventsNode drops = kit.Events("structure.drops", unit: Xas2Unit.Bar);
                kit.ValueLabel("Drop In", new Vector3(-1.4f, 3.4f, 0), "drop in {0:0.0} bars", 0.32f,
                    new TextArg(drops, Xas2EventsNode.UntilPort));
            }
            using (kit.Group("Builds"))
            if (kit.Has("build lamp", "structure.builds"))
            {
                Xas2SegmentNode builds = kit.Segment("structure.builds");
                kit.Lamp("structure.builds active", new Vector3(1.2f, 1, 0), new Color(0.95f, 0.8f, 0.2f), builds, Xas2SegmentNode.ActivePort);
                kit.Meter("build progress", new Vector3(4, 3.3f, 0), new Color(0.95f, 0.8f, 0.2f), builds, Xas2SegmentNode.ProgressPort, 3f);
            }
            using (kit.Group("Novelty"))
            if (kit.Has("novelty bar", "structure.novelty"))
                kit.Bar("structure.novelty", new Vector3(3.2f, 0, 0), Cool, kit.Value("structure.novelty"), Xas2ValueNode.ValuePort);
            using (kit.Group("Phrase"))
            if (kit.Has("phrase meter", "phrase.position"))
            {
                Xas2MusicalTimeNode time = kit.MusicalTime();
                var fract = kit.Node<FractNode>();
                kit.Wire(time, Xas2MusicalTimeNode.PhrasePositionPort, fract, "In");
                kit.Meter("phrase position", new Vector3(4, 2.7f, 0), new Color(0.6f, 0.9f, 0.6f), fract, "Out", 3f);
            }
            kit.Finish();
        }

        // ---- D2 -------------------------------------------------------------

        [MenuItem(Menu + "2 Musical Time")]
        public static void MusicalTime()
        {
            Kit kit = Kit.Stage(Folder, "02_MusicalTime", "Musical Time",
                "Bars, beats and tempo. The arm swings once per two beats, the hand turns once per bar, a lamp lights per beat of the bar; " +
                "the sixteenth ticker uses an envelope with memory, so it is exact only when played.",
                Kit.DemoTrack);
            Xas2MusicalTimeNode time = kit.MusicalTime();
            using (kit.Group("Text"))
            {
                if (kit.Has("bar, beat and tempo label", "bar.bars", "beat.beats", "beat.tempo"))
                    kit.ValueLabel("Bar Beat Tempo", new Vector3(-4.5f, 4.9f, 0), "bar {0} · beat {1} · {2:0} BPM", 0.55f,
                        new TextArg(kit.Segment("bar.bars", "number"), Xas2SegmentNode.ValuePort, TextValueMode.Integer),
                        new TextArg(kit.Events("beat.beats", "index"), Xas2EventsNode.PreviousValuePort, TextValueMode.Integer, add: 1),
                        new TextArg(time, Xas2MusicalTimeNode.BeatTempoPort, step: 1f));
                if (kit.Has("metre label", "bar.bars"))
                    kit.StreamLabel("Metre Label", new Vector3(4.5f, 4.9f, 0), "bar.bars", "metre {label}");
                if (kit.Has("feel label", "beat.feel"))
                    kit.StreamLabel("Feel Label", new Vector3(-4.5f, 4.3f, 0), "beat.feel", "feel: {label}", size: 0.45f);
            }

            using (kit.Group("Metronome"))
            if (kit.Has("metronome", "beat.position"))
            {
                // Position × 0.5 → phase 0..1 per two beats → × 2π → sin → ±30 degrees.
                var phase = kit.Node<PhaseNode>();
                kit.Wire(time, Xas2MusicalTimeNode.BeatPositionPort, phase, "Position");
                SetPort(phase, "Rate", 0.5f);
                var sin = kit.Node<SinNode>();
                kit.Wire(kit.Times(phase, "Out", 2f * Mathf.PI), "Out", sin, "In");
                GameObject arm = Pivoted(kit, "Metronome Arm", new Vector3(-7, 0.2f, 0), new Vector3(0.12f, 3f, 0.12f), Accent);
                kit.DriveRotation(arm, kit.RollDegrees(kit.Times(sin, "Out", 30f), "Out"), "Rotation", "metronome.rotation");
                kit.Label("beat.position", new Vector3(-7, -0.3f, -1.4f), 0.22f);

                // Sixteenths: a grid trigger on the beat position into an envelope (memory).
                var grid = kit.Node<GridTriggerNode>();
                kit.Wire(time, Xas2MusicalTimeNode.BeatPositionPort, grid, "Position");
                SetPort(grid, "Division", 0.25f);
                var envelope = kit.Node<EnvelopeNode>();
                kit.Wire(grid, "Step", envelope, "Trigger");
                kit.Bar("sixteenths", new Vector3(9f, 0, 0), Cool, envelope, "Out", maxHeight: 1.5f, memory: true);
            }
            using (kit.Group("Beats"))
            if (kit.Has("beat lamps", "beat.beats"))
            {
                Xas2EnvelopeNode beat = kit.Punch("beat.beats", decay: "250 ms");
                var modulo = kit.Node<ModuloNode>();
                kit.Wire(kit.Events("beat.beats", "index"), Xas2EventsNode.PreviousValuePort, modulo, "In");
                SetPort(modulo, "Divisor", 4f);
                // One lane per beat of the bar, keyed 1 to 4: the envelope goes to the lane of the current beat.
                string[] beats = { "1", "2", "3", "4" };
                var dispatch = kit.Node<LaneSwitchNode>(ControlLaneNode.TypeOption, ControlValueTypeOption.Float,
                    ControlLaneNode.LanesOption, "1..4", "Rest", ControlSwitchRest.Default);
                kit.Wire(beat, Xas2EnvelopeNode.ValuePort, dispatch, "In");
                kit.Wire(modulo, "Out", dispatch, ControlLaneNode.IndexPort);
                // The first beat's colour differs: a wire of colours rather than a gradient.
                kit.Lamps("Lamps", beats, kit.ColourWire(new[] { Accent, Cool, Cool, Cool }, beats), "Out", dispatch, "Out", "beat.{i}",
                    i => new Kit.Element($"beat {i + 1}", new Vector3(-4.5f + i * 1.1f, 1, 0), i == 0 ? Accent : Cool), size: 0.7f);
                if (kit.HasAttribute("beat.beats", "weight"))
                    kit.Flash("Downbeat Light", new Vector3(-3, 3, -2), Accent, kit.Punch("beat.beats", minimums: "weight=3"),
                        Xas2EnvelopeNode.ValuePort);
            }
            using (kit.Group("Bar Hand"))
            if (kit.Has("bar hand", "bar.position"))
            {
                var fract = kit.Node<FractNode>();
                kit.Wire(time, Xas2MusicalTimeNode.BarPositionPort, fract, "In");
                GameObject hand = Pivoted(kit, "Bar Hand", new Vector3(0.5f, 2.2f, 0), new Vector3(0.1f, 1.4f, 0.1f), Color.white);
                kit.Shape("Bar Dial", PrimitiveType.Cylinder, new Vector3(0.5f, 2.2f, 0.15f), new Vector3(3f, 0.02f, 3f), new Color(0.2f, 0.21f, 0.25f))
                    .transform.rotation = Quaternion.Euler(90, 0, 0);
                kit.DriveRotation(hand, kit.RollDegrees(kit.Times(fract, "Out", -360f), "Out"), "Rotation", "bar.hand.rotation");
                kit.Label("bar.position", new Vector3(0.5f, 0.4f, -0.6f), 0.22f);
            }
            using (kit.Group("Positions"))
            {
                float y = 3.9f;
                foreach (string port in new[] { Xas2MusicalTimeNode.PhrasePositionPort, Xas2MusicalTimeNode.SectionPositionPort })
                {
                    string signal = port == Xas2MusicalTimeNode.PhrasePositionPort ? "phrase.position" : "section.position";
                    if (!kit.Has(signal + " meter", signal))
                        continue;
                    var fract = kit.Node<FractNode>();
                    kit.Wire(time, port, fract, "In");
                    kit.Meter(signal, new Vector3(4, y, 0), new Color(0.6f, 0.9f, 0.6f), fract, "Out", 3.5f);
                    y -= 0.6f;
                }
            }
            using (kit.Group("Confidence"))
            {
                // One XAS Value for the three signals: {i}.confidence over a list.
                string[] all = { "pulse", "beat", "bar" };
                string[] keys = all.Where(key => kit.Has(key + ".confidence", key + ".confidence")).ToArray();
                if (keys.Length > 0)
                    kit.Bars("Bars", keys, kit.WithLanes(kit.Value("{i}.confidence"), keys), Xas2ValueNode.ValuePort, "{i}.confidence",
                        i => new Kit.Element(keys[i] + ".confidence", new Vector3(3.2f + 1.9f * Array.IndexOf(all, keys[i]), 0, 0),
                            new Color(0.6f, 0.6f, 0.9f)), maxHeight: 2f);
            }
            kit.Finish();
        }

        /// <summary>A thin bar that turns about its foot.</summary>
        private static GameObject Pivoted(Kit kit, string name, Vector3 foot, Vector3 size, Color colour)
        {
            var pivot = new GameObject(name);
            pivot.transform.position = foot;
            GameObject rod = kit.Shape(name + " Rod", PrimitiveType.Cube, foot, size, colour);
            rod.transform.SetParent(pivot.transform, false);
            rod.transform.localPosition = new Vector3(0, size.y * 0.5f, 0);
            return pivot;
        }

        // ---- D3 -------------------------------------------------------------

        [MenuItem(Menu + "3 Harmony")]
        public static void Harmony()
        {
            Kit kit = Kit.Stage(Folder, "03_Harmony", "Harmony",
                "Twelve chroma spheres on the circle of fifths, a pointer at harmony.fifths, the chord as a hue that glides the short way round.",
                Kit.DemoTrack);
            var centre = new Vector3(-5.5f, 2.65f, 0.5f);
            const float radius = 1.9f;
            using (kit.Group("Chroma"))
            if (kit.Has("chroma spheres", "harmony.chroma"))
            {
                // The twelve pitch classes are the lanes of one wire, keyed 0 to 11.
                Xas2ElementsNode chroma = kit.ElementLanes("harmony.chroma", 0, 12);
                var spheres = new List<GameObject>();
                for (int p = 0; p < 12; p++)
                {
                    float turn = (7 * p % 12) / 12f;
                    Vector3 at = centre + radius * new Vector3(Mathf.Cos(2 * Mathf.PI * turn), Mathf.Sin(2 * Mathf.PI * turn), 0);
                    spheres.Add(kit.Shape("chroma " + PitchClasses[p], PrimitiveType.Sphere, at, Vector3.one * 0.55f,
                        Color.HSVToRGB(turn, 0.7f, 0.9f)));
                    Kit.NewLabel(PitchClasses[p], centre + (radius + 0.75f) * (at - centre) / radius + new Vector3(0, 0, -0.3f), 0.28f, Kit.Dim);
                }
                kit.LaneGroup("Spheres", spheres);
                kit.DriveScales(spheres, kit.Remap(chroma, Xas2ElementsNode.LanePort, 0, 1, 0.35f, 1.4f), "Out", "chroma.{i}.scale", Kit.Range(12));
            }
            using (kit.Group("Fifths"))
            if (kit.Has("fifths pointer", "harmony.fifths"))
            {
                Xas2ValueNode fifths = kit.Value("harmony.fifths", Xas2ValueMode.Circle, type: ControlValueTypeOption.Vector2);
                var split = kit.Node<SplitNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector2);
                kit.Wire(fifths, Xas2ValueNode.ValuePort, split, "In");
                var compose = kit.Node<ComposeNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
                kit.Wire(kit.Times(split, "X", radius * 0.6f), "Out", compose, "X");
                kit.Wire(kit.Times(split, "Y", radius * 0.6f), "Out", compose, "Y");
                kit.DrivePosition(kit.Shape("Fifths Pointer", PrimitiveType.Sphere, centre + new Vector3(0, 0, -0.2f), Vector3.one * 0.3f, Color.white),
                    compose, "Out", "fifths.pointer.position");
            }
            using (kit.Group("Chord"))
            if (kit.Has("centre sphere", "harmony.chords"))
            {
                bool fifths = kit.HasAttribute("harmony.chords", "fifths");
                Xas2GlideNode hue = fifths
                    ? kit.Glide("harmony.chords", "fifths", "1 beat", wrap: 1f, minimums: "root=0")
                    : kit.Glide("harmony.chords", "root", "1 beat", wrap: 12f, minimums: "root=0");
                INode hueNode = fifths ? (INode)hue : kit.Times(hue, Xas2GlideNode.ValuePort, 1f / 12f);
                string huePort = fifths ? Xas2GlideNode.ValuePort : "Out";
                var hsv = kit.Hue(hueNode, huePort);
                if (kit.Has("saturation from majorness", "harmony.majorness"))
                    kit.Wire(kit.Remap(kit.Value("harmony.majorness"), Xas2ValueNode.ValuePort, 0, 1, 0.35f, 1f), "Out", hsv, "Saturation");
                kit.DriveColour(kit.Shape("Chord Sphere", PrimitiveType.Sphere, centre, Vector3.one * 1.3f, Color.gray, true),
                    hsv, "Color", "chord.sphere.color", emissive: true, gain: 2f);
                kit.Flash("Chord Light", centre + new Vector3(0, 0, -2f), Color.white, kit.Punch("harmony.chords", decay: "600 ms"),
                    Xas2EnvelopeNode.ValuePort);
                kit.StreamLabel("Chord Label", new Vector3(6.5f, 3.9f, 0), "harmony.chords", "chord {label}");
                kit.StreamLabel("Next Chord Label", new Vector3(6.5f, 3.3f, 0), "harmony.chords", "→ {label}", Xas2TextWhich.Next, size: 0.45f);
                if (kit.HasAttribute("harmony.chords", "bass"))
                    kit.ValueLabel("Chord Bass", new Vector3(6.5f, 2.8f, 0), "bass {0}", 0.4f,
                        new TextArg(kit.Segment("harmony.chords", "bass"), Xas2SegmentNode.ValuePort, TextValueMode.PitchClass));
            }
            using (kit.Group("Key"))
            {
                if (kit.Has("key label", "harmony.key"))
                    kit.StreamLabel("Key Label", new Vector3(6.5f, 5.0f, 0), "harmony.key", "key {label}", size: 0.5f);
                kit.MetadataLabel("Metadata Key Label", new Vector3(6.5f, 4.5f, 0), "harmony.key", "file key: {0}", 0.3f);
            }
            using (kit.Group("Qualities"))
            {
                string[] all = { "majorness", "tension", "clarity" };
                string[] keys = all.Where(key => kit.Has("harmony." + key, "harmony." + key)).ToArray();
                if (keys.Length > 0)
                    kit.Bars("Bars", keys, kit.WithLanes(kit.Value("harmony.{i}"), keys), Xas2ValueNode.ValuePort, "harmony.{i}", i =>
                    {
                        float x = -1.2f + 1.9f * Array.IndexOf(all, keys[i]);
                        return new Kit.Element("harmony." + keys[i], new Vector3(x, 0, 0), Color.Lerp(Cool, Accent, (x + 1.2f) / 3.8f));
                    });
            }
            using (kit.Group("Rate"))
            if (kit.Has("change rate", "harmony.rate"))
                kit.ValueLabel("Change Rate", new Vector3(6.5f, 2.3f, 0), "{0:0.0} changes per bar", 0.35f,
                    new TextArg(kit.Value("harmony.rate", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort));
            kit.Finish();
        }

        // ---- D4 -------------------------------------------------------------

        [MenuItem(Menu + "4 Mood and Direction")]
        public static void Mood()
        {
            Kit kit = Kit.Stage(Folder, "04_MoodAndDirection", "Mood and Direction",
                "The mood as a point (valence across, arousal up) and where it will be four bars on; tension; accents by level; the climax approaching.",
                Kit.DemoTrack);
            var centre = new Vector3(-5, 2.4f, 0.6f);
            const float half = 2.0f;
            using (kit.Group("Mood"))
            {
                kit.Shape("Mood Plane", PrimitiveType.Cube, centre + new Vector3(0, 0, 0.1f), new Vector3(half * 2, half * 2, 0.05f), new Color(0.17f, 0.18f, 0.22f));
                Kit.NewLabel("excited", centre + new Vector3(0, half + 0.25f, 0), 0.26f, Kit.Dim);
                Kit.NewLabel("calm", centre + new Vector3(0, -half - 0.25f, 0), 0.26f, Kit.Dim);
                Kit.NewLabel("negative", centre + new Vector3(-half - 0.7f, 0, 0), 0.26f, Kit.Dim);
                Kit.NewLabel("positive", centre + new Vector3(half + 0.7f, 0, 0), 0.26f, Kit.Dim);
                if (kit.Has("mood marker", "mood.valence", "mood.arousal"))
                {
                    foreach ((string name, string offset, Color colour) in new[] { ("Mood", (string)null, Accent), ("Mood Ahead", "4 bars", new Color(0.5f, 0.5f, 0.6f)) })
                    {
                        var compose = kit.Node<ComposeNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
                        kit.Wire(kit.Times(kit.Value("mood.valence", Xas2ValueMode.Raw, offset: offset), Xas2ValueNode.ValuePort, half), "Out", compose, "X");
                        kit.Wire(kit.Times(kit.Value("mood.arousal", Xas2ValueMode.Raw, offset: offset), Xas2ValueNode.ValuePort, half), "Out", compose, "Y");
                        kit.DrivePosition(kit.Shape(name + " Marker", PrimitiveType.Sphere, centre + new Vector3(0, 0, -0.2f),
                            Vector3.one * (offset == null ? 0.45f : 0.3f), colour), compose, "Out", Kit.Slug(name) + ".position");
                    }
                    kit.ValueLabel("Mood Values", new Vector3(-5, 5.15f, 0), "valence {0:+0.00;-0.00} · arousal {1:+0.00;-0.00}", 0.4f,
                        new TextArg(kit.Value("mood.valence", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, step: 0.01f),
                        new TextArg(kit.Value("mood.arousal", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, step: 0.01f));
                }
            }
            using (kit.Group("Timbre"))
            if (kit.Has("timbre point", "timbre.position"))
            {
                var corner = new Vector3(0.2f, 0.3f, 0);
                kit.Shape("Timbre Panel", PrimitiveType.Cube, corner + new Vector3(1.1f, 1.1f, 1.6f), new Vector3(2.4f, 2.4f, 0.05f), new Color(0.17f, 0.18f, 0.22f));
                Xas2ValueNode timbre = kit.Value("timbre.position", type: ControlValueTypeOption.Vector3);
                GameObject point = kit.Shape("Timbre Point", PrimitiveType.Sphere, corner, Vector3.one * 0.4f, Color.white);
                kit.DrivePosition(point, kit.Times3(timbre, Xas2ValueNode.ValuePort, 2.2f), "Out", "timbre.point.position");
                var split = kit.Node<SplitNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
                kit.Wire(timbre, Xas2ValueNode.ValuePort, split, "In");
                var colour = kit.Node<ComposeNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Color);
                kit.Wire(split, "X", colour, "R");
                kit.Wire(split, "Y", colour, "G");
                kit.Wire(split, "Z", colour, "B");
                SetPort(colour, "A", 1f);
                kit.DriveColour(point, colour, "Out", "timbre.point.color");
                kit.Label("timbre.position", new Vector3(1.3f, -0.3f, -1.4f), 0.22f);
            }
            using (kit.Group("Tension"))
            {
                // Signals with no common pattern: the whole name is the key.
                string[] all = { "director.tension", "harmony.tension", "mix.roughness" };
                string[] keys = all.Where(signal => kit.Has(signal, signal)).ToArray();
                if (keys.Length > 0)
                    kit.Bars("Bars", keys, kit.WithLanes(kit.Value("{i}"), keys), Xas2ValueNode.ValuePort, "{i}", i =>
                    {
                        float x = 3.6f + 1.8f * Array.IndexOf(all, keys[i]);
                        return new Kit.Element(keys[i], new Vector3(x, 0, 0), Color.Lerp(Cool, Accent, (x - 3.6f) / 3.6f));
                    });
            }
            using (kit.Group("Accents"))
            if (kit.Has("accent lamps", "director.accents"))
            {
                // One envelope per level, from Minimums level={i}; the colour ramps from cool to warm.
                string[] levels = { "1", "2", "3", "4", "5" };
                Vector3 At(int lane) => new(3.4f + (lane + 1) * 0.95f, 4.1f, 0);
                kit.Lamps("Lamps", levels, kit.ColourRamp(Cool, Accent, levels), "Out",
                    kit.WithLanes(kit.Punch("director.accents", minimums: "level={i}", decay: "400 ms"), levels), Xas2EnvelopeNode.ValuePort,
                    "accent.level.{i}", i => new Kit.Element($"accent level {i + 1}", At(i), Color.Lerp(Cool, Accent, i / 4f)), size: 0.5f,
                    label: false);
                for (int lane = 0; lane < levels.Length; lane++)
                    Kit.NewLabel(levels[lane], At(lane) + new Vector3(0, -0.5f, -0.3f), 0.24f, Kit.Dim);
                kit.Label("director.accents by level", new Vector3(6.25f, 3.2f, 0), 0.24f, width: 5f);
                kit.ValueLabel("Strong Accents", new Vector3(6.25f, 5.1f, 0), "{0} strong accents so far", 0.35f,
                    new TextArg(kit.Events("director.accents", minimums: "level=4"), Xas2EventsNode.CountPort, TextValueMode.Integer));
            }
            using (kit.Group("Climax"))
            if (kit.Has("climax ring", "director.climaxes"))
            {
                GameObject ring = kit.Shape("Climax Ring", PrimitiveType.Cylinder, new Vector3(8.2f, 0.05f, 0), new Vector3(1.2f, 0.05f, 1.2f), Accent);
                kit.DriveScale(ring, kit.Remap(kit.Approach("director.climaxes", "8 bars"), Xas2ApproachNode.ValuePort, 0, 1, 0.3f, 1.6f), "Out",
                    "climax.ring.scale");
                kit.ValueLabel("Climax In", new Vector3(8.2f, 1.2f, 0), "climax in {0:0} bars", 0.32f,
                    new TextArg(kit.Events("director.climaxes", unit: Xas2Unit.Bar), Xas2EventsNode.UntilPort, step: 1f));
            }
            kit.Finish();
        }

        // ---- D5 -------------------------------------------------------------

        [MenuItem(Menu + "5 Stems and Layers")]
        public static void Stems()
        {
            Kit kit = Kit.Stage(Folder, "05_StemsAndLayers", "Stems and Layers",
                "One column per stem: its loudness, grey when the stem is silent, a marker at its brightness, a lamp on its onsets, rings when it comes in or goes out.",
                Kit.DemoTrack);
            // The stems are the lanes: one request per stem from each node ({i} in its signal), one row of objects per element.
            List<string> stems = kit.Stems;
            float X(string stem) => (stems.IndexOf(stem) - (stems.Count - 1) * 0.5f) * 3.2f;
            Color ColourOf(string stem) => Clusters[stems.IndexOf(stem) % Clusters.Length];
            string[] Names(IEnumerable<string> keys) => keys.Select(Kit.Slug).ToArray();
            using (kit.Group("Stems"))
            {
                List<GameObject> columns = kit.Bars("Columns", stems, kit.WithLanes(kit.Window("{i}.loudness", "100 ms"), stems),
                    Xas2WindowNode.ValuePort, "{i}.loudness", i => new Kit.Element(stems[i] + ".loudness", new Vector3(X(stems[i]), 0, 0), Color.white),
                    width: 0.9f, names: Names(stems));

                // Grey when silent: from grey to the stem's colour by its .active.
                List<string> active = stems.Where(stem => kit.Has(stem + " colour", stem + ".active")).ToList();
                if (active.Count > 0)
                {
                    var greyed = kit.Node<LerpNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Color);
                    SetPort(greyed, "A", new Color(0.3f, 0.3f, 0.32f, 1f));
                    kit.Wire(kit.ColourWire(active.Select(ColourOf).ToArray(), active), "Out", greyed, "B");
                    kit.Wire(kit.WithLanes(kit.Value("{i}.active"), active), Xas2ValueNode.ValuePort, greyed, "T");
                    kit.DriveColours(active.Select(stem => columns[stems.IndexOf(stem)]).ToList(), greyed, "Out", "{i}.colour", active,
                        Names(active));
                }

                List<string> bright = stems.Where(stem => kit.Has(stem + " brightness", stem + ".brightness")).ToList();
                if (bright.Count > 0)
                {
                    List<GameObject> markers = bright.Select(stem =>
                        kit.Shape(stem + " brightness", PrimitiveType.Sphere, new Vector3(X(stem) + 0.8f, 0.2f, 0), Vector3.one * 0.3f, Color.white)).ToList();
                    kit.LaneGroup("Brightness", markers);
                    kit.DrivePositions(markers, kit.Along(kit.WithLanes(kit.Value("{i}.brightness"), bright), Xas2ValueNode.ValuePort, new Vector3(0, 3f, 0)),
                        "Out", "{i}.brightness.position", bright, Names(bright));
                }

                // Scale By cannot vary by lane: one row per value of it.
                List<string> onsets = stems.Where(stem => kit.Has(stem + " onsets", stem + ".onsets")).ToList();
                foreach ((string scaleBy, List<string> keys) in Kit.Partition(onsets, stem => kit.HasAttribute(stem + ".onsets", "strength") ? "strength" : ""))
                    kit.Lamps(scaleBy.Length > 0 ? "Onsets" : "Onsets Unscaled", keys, kit.ColourWire(keys.Select(ColourOf).ToArray(), keys), "Out",
                        kit.WithLanes(kit.Punch("{i}.onsets", scaleBy: scaleBy), keys), Xas2EnvelopeNode.ValuePort, "{i}.onsets",
                        i => new Kit.Element(keys[i] + ".onsets", new Vector3(X(keys[i]), 4.3f, 0), ColourOf(keys[i])), size: 0.6f, names: Names(keys));

                if (kit.Has("layer rings", "layers.changes"))
                {
                    foreach ((string label, float height) in new[] { ("in", 0.05f), ("out", 0.15f) })
                    {
                        List<GameObject> rings = stems.Select(stem => kit.Shape($"{stem} {label}", PrimitiveType.Cylinder, new Vector3(X(stem), height, 0),
                            new Vector3(1.6f, 0.03f, 1.6f), label == "in" ? new Color(0.4f, 0.9f, 0.5f) : new Color(0.9f, 0.4f, 0.4f))).ToList();
                        kit.LaneGroup(label == "in" ? "Rings In" : "Rings Out", rings);
                        kit.DriveScales(rings,
                            kit.Remap(kit.WithLanes(kit.Punch("layers.changes", label, "{i}", decay: "1 s"), stems), Xas2EnvelopeNode.ValuePort, 0, 1, 0.01f, 1.4f),
                            "Out", "{i}." + label + ".scale", stems, Names(stems));
                    }
                }
            }
            using (kit.Group("Layers"))
            if (kit.Has("layer count", "layers.count"))
                kit.ValueLabel("Layer Count", new Vector3(0, 5f, 0), "{0} layers", 0.55f,
                    new TextArg(kit.Value("layers.count", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, TextValueMode.Integer, add: 0.5f));
            kit.Finish();
        }

        // ---- D6 -------------------------------------------------------------

        [MenuItem(Menu + "6 Drums")]
        public static void Drums()
        {
            Kit kit = Kit.Stage(Folder, "06_Drums", "Drums",
                "A pad per drum class, punched by its hits and scaled by velocity, with its count; the pattern, feel and fills; density and rates.",
                Kit.DemoTrack);
            using (kit.Group("Pads"))
            if (kit.Has("pads", "drums.hits"))
            {
                // The drum classes are the lanes: Label {i} gives one envelope and one count per class.
                string[] classes = Phase9DemoTrack.Labels(kit.Catalogue, "drums.hits");
                string[] names = classes.Select(Kit.Slug).ToArray();
                string scale = kit.HasAttribute("drums.hits", "velocity") ? "velocity" : "";
                float X(int i) => -7.5f + i * 2.1f;
                Color ColourOf(int i) => Clusters[i % Clusters.Length];
                Xas2EnvelopeNode hit = kit.WithLanes(kit.Punch("drums.hits", "{i}", scaleBy: scale, decay: "200 ms"), classes);
                var pads = new List<GameObject>();
                for (int i = 0; i < classes.Length; i++)
                {
                    GameObject pad = kit.Shape(classes[i] + " pad", PrimitiveType.Cylinder, new Vector3(X(i), 0.8f, 0), new Vector3(1.4f, 0.2f, 1.4f),
                        ColourOf(i) * 0.3f, true);
                    pad.transform.rotation = Quaternion.Euler(-70, 0, 0);
                    pads.Add(pad);
                    kit.Label(classes[i], new Vector3(X(i), -0.3f, -1.4f), 0.28f);
                }
                kit.LaneGroup("Pads", pads);
                kit.DriveScales(pads, kit.Remap(hit, Xas2EnvelopeNode.ValuePort, 0, 1, 1f, 1.35f), "Out", "{i}.pad.scale", classes, names);
                MultiplyScalarNode glow = kit.GlowLanes(kit.ColourWire(Enumerable.Range(0, classes.Length).Select(ColourOf).ToArray(), classes), "Out",
                    hit, Xas2EnvelopeNode.ValuePort);
                kit.DriveColours(pads, glow, "Color", "{i}.pad.glow", classes, names, emissive: true, gain: 3f);
                kit.ValueLabels("Counts", classes, kit.WithLanes(kit.Events("drums.hits", label: "{i}"), classes), Xas2EventsNode.CountPort,
                    "{i}.count", "{0}", 0.35f, i => new Kit.Element(classes[i] + " count", new Vector3(X(i), 2.1f, 0)), TextValueMode.Integer,
                    names: names);
            }
            using (kit.Group("Text"))
            {
                if (kit.Has("pattern label", "drums.patterns"))
                    kit.StreamLabel("Pattern Label", new Vector3(-4, 4.9f, 0), "drums.patterns", "pattern {label}");
                if (kit.Has("feel label", "beat.feel"))
                    kit.StreamLabel("Feel Label", new Vector3(4, 4.9f, 0), "beat.feel", "feel: {label}");
            }
            using (kit.Group("Fills"))
            {
                if (kit.Has("fills", "drums.fills"))
                {
                    kit.Lamp("drums.fills", new Vector3(3.6f, 3.4f, 0), Accent, kit.Segment("drums.fills"), Xas2SegmentNode.ActivePort, size: 0.6f);
                    string bar = kit.HasAttribute("drums.fills", "bar") ? ", bar {bar:0}" : "";
                    kit.StreamLabel("Fill Label", new Vector3(4, 4.25f, 0), "drums.fills", "fill" + bar, size: 0.4f);
                }
                if (kit.Has("blast lamp", "drums.blast"))
                    kit.Lamp("drums.blast", new Vector3(5.4f, 3.4f, 0), new Color(1f, 0.2f, 0.2f), kit.Segment("drums.blast"), Xas2SegmentNode.ActivePort, size: 0.6f);
            }
            using (kit.Group("Rates"))
            {
                float column = 2.4f;
                foreach (string signal in new[] { "drums.density", "drums.syncopation" })
                {
                    if (kit.Has(signal, signal))
                        kit.Bar(signal, new Vector3(column, 0, 0), Cool, kit.Value(signal), Xas2ValueNode.ValuePort, maxHeight: 2.4f);
                    column += 1.9f;
                }
                if (kit.Has("hit rate", "drums.hits"))
                    kit.Bar("drums.hits rate", new Vector3(column, 0, 0), Accent, kit.Rate("drums.hits"), Xas2RateNode.ValuePort, maxHeight: 2.4f,
                        inMax: 12f);
                column += 1.9f;
                if (kit.Has("kick rate", "drums.kick.rate"))
                {
                    kit.Bar("drums.kick.rate", new Vector3(column, 0, 0), Clusters[0], kit.Value("drums.kick.rate"), Xas2ValueNode.ValuePort, maxHeight: 2.4f);
                    kit.ValueLabel("Kick Rate", new Vector3(column, 2.9f, 0), "{0:0.00} kicks/s", 0.3f,
                        new TextArg(kit.Value("drums.kick.rate", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort));
                }
            }
            kit.Finish();
        }

        // ---- D7 -------------------------------------------------------------

        [MenuItem(Menu + "7 Spectrum")]
        public static void Spectrum()
        {
            Kit kit = Kit.Stage(Folder, "07_Spectrum", "Spectrum",
                "The spectrum in 24 bars and in 8 groups of 3 behind them (an XAS Elements each, its elements as lanes); the seven bands; onsets by band; readouts; " +
                "the loudness of the past bar and of the coming one.",
                Kit.DemoTrack);
            using (kit.Group("Spectrum"))
            {
                if (kit.Has("spectrum", "mix.spectrum") && kit.Catalogue.TryGetComponent("mix.spectrum", out Xas2ComponentInfo info))
                {
                    // One XAS Elements for the 24 bars, one for the groups of 3: each a wire of lanes.
                    int dimension = info.Dimension;
                    int bands = Mathf.Min(24, dimension);
                    kit.Bars("Bars", Kit.Range(bands), kit.ElementLanes("mix.spectrum", 0, bands), Xas2ElementsNode.LanePort, "band.{i}",
                        i => new Kit.Element($"band {i}", new Vector3(-9.2f + i * 0.38f, 0, -0.4f), Color.Lerp(Cool, Accent, i / 23f)),
                        maxHeight: 3.2f, width: 0.3f, label: false);
                    if (dimension % 3 == 0)
                    {
                        int groups = Mathf.Min(16, dimension / 3);
                        kit.Bars("Groups", Kit.Range(groups), kit.ElementLanes("mix.spectrum", 0, groups, group: 3), Xas2ElementsNode.LanePort, "group.{i}",
                            g => new Kit.Element($"group {g}", new Vector3(-9.2f + (g * 3 + 1) * 0.38f, 0, 0.8f), new Color(0.3f, 0.32f, 0.4f)),
                            maxHeight: 3.6f, width: 1.05f, label: false);
                    }
                }
                kit.Label("mix.spectrum: 24 bars, 8 groups of 3 behind", new Vector3(-4.8f, -0.3f, -1.4f), 0.22f, width: 6f);
            }
            using (kit.Group("Bands"))
            {
                // One XAS Value for the seven bands: mix.band.{i} over a list.
                string[] all = { "sub", "bass", "lowmid", "mid", "highmid", "presence", "air" };
                string[] keys = all.Where(band => kit.Has("mix.band." + band, "mix.band." + band)).ToArray();
                float X(string band) => 0.5f + 0.85f * Array.IndexOf(all, band);
                if (keys.Length > 0)
                    kit.Bars("Bars", keys, kit.WithLanes(kit.Value("mix.band.{i}"), keys), Xas2ValueNode.ValuePort, "mix.band.{i}",
                        i => new Kit.Element("mix.band." + keys[i], new Vector3(X(keys[i]), 0, 0), Color.Lerp(Cool, Accent, (X(keys[i]) - 0.5f) / 5f)),
                        maxHeight: 2.5f, width: 0.5f, label: false);
                foreach (string band in keys)
                    Kit.NewLabel(band, new Vector3(X(band), -0.3f, -1.4f), 0.2f, Kit.Dim, width: 0.9f);
                kit.Label("mix.band.*", new Vector3(3.05f, -0.75f, -1.4f), 0.22f);
            }
            using (kit.Group("Onsets"))
            if (kit.Has("onset lamps", "mix.onsets"))
            {
                // Channel {i}: one envelope per channel; the colour ramps from warm to cool.
                string[] channels = { "full", "low", "mid", "high" };
                Vector3 At(int i) => new(6.8f + i * 0.9f, 3.6f, 0);
                kit.Lamps("Lamps", channels, kit.ColourRamp(Accent, Cool, channels), "Out",
                    kit.WithLanes(kit.Punch("mix.onsets", channel: "{i}", decay: "200 ms"), channels), Xas2EnvelopeNode.ValuePort, "onsets.{i}",
                    i => new Kit.Element("onsets " + channels[i], At(i), Color.Lerp(Accent, Cool, i / 3f)), size: 0.5f, label: false);
                for (int i = 0; i < channels.Length; i++)
                    Kit.NewLabel(channels[i], At(i) + new Vector3(0, -0.5f, -0.3f), 0.22f, Kit.Dim);
                kit.Label("mix.onsets by channel", new Vector3(8.15f, 2.7f, 0), 0.24f, width: 4f);
            }
            void Readout(List<TextArg> args, List<string> parts, string signal, string format)
            {
                if (!kit.Has(signal + " readout", signal))
                    return;
                parts.Add(format.Replace("{0", "{" + args.Count));
                args.Add(new TextArg(kit.Value(signal, Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, step: 0.01f));
            }
            using (kit.Group("Readouts"))
            {
                var first = new List<TextArg>();
                var formats = new List<string>();
                Readout(first, formats, "mix.loudness", "{0:0.0} LUFS");
                Readout(first, formats, "mix.brightness", "{0:0} Hz");
                Readout(first, formats, "mix.noisiness", "noise {0:0.00}");
                Readout(first, formats, "mix.percussiveness", "perc {0:0.00}");
                if (first.Count > 0)
                    kit.ValueLabel("Readout 1", new Vector3(3, 5f, 0), string.Join(" · ", formats), 0.36f, first.ToArray());
                var second = new List<TextArg>();
                var formats2 = new List<string>();
                Readout(second, formats2, "mix.width", "width {0:0.00}");
                Readout(second, formats2, "mix.roughness", "rough {0:0.00}");
                Readout(second, formats2, "mix.flux", "flux {0:0.00}");
                if (second.Count > 0)
                    kit.ValueLabel("Readout 2", new Vector3(3, 4.45f, 0), string.Join(" · ", formats2), 0.36f, second.ToArray());
            }
            using (kit.Group("Balance"))
            if (kit.Has("balance pointer", "mix.balance"))
            {
                kit.Shape("Balance Rail", PrimitiveType.Cube, new Vector3(3.5f, 3.6f, 0.3f), new Vector3(4f, 0.05f, 0.05f), Kit.Dim);
                kit.DrivePosition(kit.Shape("Balance Pointer", PrimitiveType.Sphere, new Vector3(3.5f, 3.6f, 0), Vector3.one * 0.3f, Color.white),
                    kit.Along(kit.Value("mix.balance", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, new Vector3(2f, 0, 0)), "Out",
                    "balance.position");
                kit.Label("mix.balance", new Vector3(3.5f, 3.15f, 0), 0.22f);
            }
            using (kit.Group("Windows"))
            if (kit.Has("past and coming", "mix.loudness"))
            {
                kit.Bar("past bar", new Vector3(7.1f, 0, 0), Kit.Dim, kit.Window("mix.loudness", "1 bar", Xas2Alignment.Trailing),
                    Xas2WindowNode.ValuePort, maxHeight: 2.5f, width: 0.7f);
                kit.Bar("coming bar", new Vector3(8.9f, 0, 0), Accent, kit.Window("mix.loudness", "1 bar", Xas2Alignment.Leading),
                    Xas2WindowNode.ValuePort, maxHeight: 2.5f, width: 0.7f);
                kit.Label("mix.loudness windows", new Vector3(8f, -0.75f, -1.4f), 0.22f, width: 4f);
            }
            kit.Finish();
        }

        // ---- D8 -------------------------------------------------------------

        [MenuItem(Menu + "8 Notes")]
        public static void Notes()
        {
            Kit kit = Kit.Stage(Folder, "08_Notes", "Notes",
                "A lane for the bass and one for the lead: the pitch as height and hue, the note names, the pitch class on twelve keys, voicing and note rate. " +
                "The sphere's size uses Attack Release, which has memory.",
                Kit.DemoTrack);
            var lanes = new List<string>();
            List<string> stems = kit.Stems;
            if (stems.Contains("bass"))
                lanes.Add("bass");
            string lead = stems.Find(s => s != "bass" && (s.Contains("voc") || s.Contains("vox") || s.Contains("melod") || s.Contains("lead") || s.Contains("sing")));
            if (lead != null)
                lanes.Add(lead);
            for (int lane = 0; lane < lanes.Count; lane++)
            using (kit.Group(lanes[lane]))
            {
                string stem = lanes[lane];
                float x0 = lane == 0 ? -8.5f : 0.4f;
                if (!kit.Has(stem + " lane", stem + ".pitch", stem + ".notes"))
                    continue;
                GameObject sphere = kit.Shape(stem + " note", PrimitiveType.Sphere, new Vector3(x0 + 0.8f, 0.4f, 0), Vector3.one * 0.6f, Color.white);
                kit.DrivePosition(sphere, kit.Along(kit.Value(stem + ".pitch"), Xas2ValueNode.ValuePort, new Vector3(0, 3.2f, 0)), "Out",
                    $"{stem}.note.position");
                Xas2EventsNode notes = kit.Events(stem + ".notes", "pitch");
                // A node without Value: its Active is 1 while a note sounds (with Value it would be the pitch).
                Xas2EventsNode sounding = kit.Events(stem + ".notes");
                var smooth = kit.Node<AttackReleaseNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Float, "Attack", 0.02f, "Release", 0.3f);
                kit.Wire(sounding, Xas2EventsNode.ActivePort, smooth, "In");
                kit.DriveScale(sphere, kit.Remap(smooth, "Out", 0, 1, 0.5f, 1.3f), "Out", $"{stem}.note.scale", memory: true);
                Xas2ValueNode raw = kit.Value(stem + ".pitch", Xas2ValueMode.Raw);
                var pitchClass = kit.Node<ModuloNode>();
                kit.Wire(raw, Xas2ValueNode.ValuePort, pitchClass, "In");
                SetPort(pitchClass, "Divisor", 12f);
                kit.DriveColour(sphere, kit.Hue(kit.Times(pitchClass, "Out", 1f / 12f), "Out"), "Color", $"{stem}.note.color");
                kit.Label(stem + ".pitch", new Vector3(x0 + 0.8f, -0.3f, -1.4f), 0.24f);
                kit.ValueLabel(stem + " names", new Vector3(x0 + 3.5f, 4.9f, 0), stem + " {0} → {1}", 0.5f,
                    new TextArg(notes, Xas2EventsNode.PreviousValuePort, TextValueMode.NoteName),
                    new TextArg(notes, Xas2EventsNode.NextValuePort, TextValueMode.NoteName));

                var round = kit.Node<QuantiseNode>("Mode", ControlQuantiseMode.Round);
                kit.Wire(notes, Xas2EventsNode.PreviousValuePort, round, "In");
                var key = kit.Node<ModuloNode>();
                kit.Wire(round, "Out", key, "In");
                SetPort(key, "Divisor", 12f);
                // Twelve keys as the lanes of one wire (0 to 11); the outputs are named by pitch class, so the Output has
                // its own Lanes (c, c.sharp, ...). The hue per lane is the lane's index over twelve.
                string[] pitchLanes = Kit.Range(12);
                var keys = kit.Node<LaneSwitchNode>(ControlLaneNode.TypeOption, ControlValueTypeOption.Float, ControlLaneNode.LanesOption, "0..11",
                    "Rest", ControlSwitchRest.Default);
                kit.Wire(sounding, Xas2EventsNode.ActivePort, keys, "In");
                kit.Wire(key, "Out", keys, ControlLaneNode.IndexPort);
                var index = kit.Node<LaneNumbersNode>(ControlLaneNode.LanesOption, "0..11", ControlLaneNode.ValueOption, ControlLaneNumber.Index);
                FromHsvNode hues = kit.Hue(kit.Times(index, "Out", 1f / 12f), "Out", saturation: 0.7f);
                kit.Lamps("Keys", pitchLanes, hues, "Color", keys, "Out", Kit.Slug(stem) + ".{i}", p => new Kit.Element($"{stem} {PitchClasses[p]}",
                        new Vector3(x0 + 2f + p * 0.45f, PitchClasses[p].Length > 1 ? 1.1f : 0.6f, 0), Color.HSVToRGB(p / 12f, 0.7f, 1f)),
                    size: 0.38f, gain: 2f, label: false, names: PitchClasses.Select(Kit.Slug).ToArray());
                if (kit.Has(stem + " voicing", stem + ".voicing"))
                    kit.Bar(stem + ".voicing", new Vector3(x0 + 7.4f, 0, 0), Cool, kit.Value(stem + ".voicing"), Xas2ValueNode.ValuePort, maxHeight: 2.5f,
                        width: 0.5f);
                kit.ValueLabel(stem + " rate", new Vector3(x0 + 3.5f, 4.3f, 0), "{0:0.0} notes/s", 0.36f,
                    new TextArg(kit.Rate(stem + ".notes"), Xas2RateNode.ValuePort));
            }
            kit.Finish();
        }
    }
}
