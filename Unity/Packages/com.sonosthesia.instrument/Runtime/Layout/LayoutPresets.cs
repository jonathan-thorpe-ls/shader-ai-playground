using System;
using Sonosthesia.Instrument.Pitch;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// The ten presets that ship (plan §5.10, D20; the two on curves since Phase 3), as definitions made in code: the Editor
    /// writes them as <see cref="LayoutPreset"/> assets, and a run-time tool can make them
    /// directly. Each is a starting point, at the scale of a hand (metres).
    /// </summary>
    public static class LayoutPresets
    {
        public const string Keyboard = "keyboard", Marimba = "marimba", Harp = "harp", Handpan = "handpan",
            GridInFourths = "grid-in-fourths", Spiral = "spiral", Dome = "dome", DrumKit = "drum-kit",
            CurvedBars = "curved-bars", CurvedHarp = "curved-harp";

        public static readonly string[] Ids = { Keyboard, Marimba, Harp, Handpan, GridInFourths, Spiral, Dome, DrumKit, CurvedBars, CurvedHarp };

        public static string Title(string id) => id switch
        {
            Keyboard => "Keyboard (two octaves)",
            Marimba => "Marimba",
            Harp => "Harp",
            Handpan => "Handpan",
            GridInFourths => "Grid in fourths",
            Spiral => "Spiral",
            Dome => "Dome",
            DrumKit => "Drum kit",
            CurvedBars => "Bars on a curve",
            CurvedHarp => "Harp between two curves",
            _ => id,
        };

        public static string Description(string id) => id switch
        {
            Keyboard => "Two octaves of C major on 12 equal steps as touch keys: the other keys of the octave are ghosts.",
            Marimba => "Fifteen bars of C major from C4, struck: each bar's length follows a bar's law (1/√f).",
            Harp => "Fifteen strings of C major from C3 on an arc, touched: each string's length follows a string's law (1/f).",
            Handpan => "D minor around a centre: the ding (D3) in the middle and eight notes on a ring, touched.",
            GridInFourths => "Eight columns of semitones, each row a fourth above the one below, from C3: a grid controller's layout.",
            Spiral => "Three octaves of semitones from C3 on a spiral: the same note name lies on the same spoke.",
            Dome => "Slendro (a gamelan's tuning, five notes) on a dome around the player, three periods from below the root, touched.",
            DrumKit => "A kit placed by hand, each piece's pitch its General MIDI drum name: struck.",
            CurvedBars => "Fifteen bars of C major from C4 along an S, struck: each bar's length follows a bar's law (1/√f). Drag the curve's ends and handles to give it another shape.",
            CurvedHarp => "Fifteen upright strings of C major from C3 between a level curve and one that rises towards the low strings, touched: the curves decide the lengths, and the scale the pitches.",
            _ => "",
        };

        /// <summary>A new definition of a preset, or null for an id that is not one.</summary>
        public static LayoutDefinition Make(string id)
        {
            switch (id)
            {
                case Keyboard:
                {
                    LayoutDefinition d = New(ArrangementKind.Keyboard, "12-edo", "ionian", "C4", 60f, 0, 15, ElementTemplates.Key);
                    return d;
                }
                case Marimba:
                {
                    LayoutDefinition d = New(ArrangementKind.Line, "12-edo", "ionian", "C4", 60f, 0, 15, ElementTemplates.Bar);
                    d.line.start = new Vector3(-0.42f, 0f, 0f);
                    d.line.end = new Vector3(0.42f, 0f, 0f);
                    d.sizeByPitch = new SizeByPitch { mode = SizeMode.Bar, lengthAtLowest = 0.38f, least = 0.05f, greatest = 1f, axis = LayoutAxis.Z };
                    return d;
                }
                case Harp:
                {
                    LayoutDefinition d = New(ArrangementKind.Line, "12-edo", "ionian", "C3", 48f, 0, 15, ElementTemplates.String);
                    d.line.start = new Vector3(-0.3f, 0f, 0f);
                    d.line.end = new Vector3(0.3f, 0f, 0f);
                    d.line.bend = 70f;
                    d.sizeByPitch = new SizeByPitch { mode = SizeMode.String, lengthAtLowest = 0.6f, least = 0.08f, greatest = 1f, axis = LayoutAxis.Y };
                    return d;
                }
                case Handpan:
                {
                    LayoutDefinition d = New(ArrangementKind.Ring, "12-edo", "aeolian", "D3", 50f, 0, 9, ElementTemplates.Pad);
                    d.templates[0].size = new Vector3(0.08f, 0.02f, 0.08f);
                    d.ring.radius = 0.2f;
                    d.ring.centre = true;
                    return d;
                }
                case GridInFourths:
                {
                    LayoutDefinition d = New(ArrangementKind.Grid, "12-edo", "chromatic", "C3", 48f, 0, 0, ElementTemplates.Pad);
                    d.grid.columns = 8;
                    d.grid.rows = 4;
                    d.grid.columnStep = 1;
                    d.grid.rowStep = 5;
                    d.grid.cell = new Vector2(0.07f, 0.07f);
                    return d;
                }
                case Spiral:
                {
                    LayoutDefinition d = New(ArrangementKind.Spiral, "12-edo", "chromatic", "C3", 48f, 0, 37, ElementTemplates.Pad);
                    d.templates[0].size = new Vector3(0.035f, 0.012f, 0.035f);
                    d.spiral.radius = 0.1f;
                    d.spiral.growthPerPeriod = 0.08f;
                    return d;
                }
                case Dome:
                {
                    LayoutDefinition d = New(ArrangementKind.Dome, "slendro-kanyut-mesem", "", "D4", 62f, -5, 15, ElementTemplates.Pad);
                    d.templates[0].size = new Vector3(0.08f, 0.015f, 0.08f);
                    d.dome.radius = 0.6f;
                    d.dome.capAngle = 150f;
                    d.dome.axis = new Vector3(0f, 0.4f, 1f);
                    d.dome.facingIn = true;
                    return d;
                }
                case DrumKit:
                {
                    LayoutDefinition d = New(ArrangementKind.Free, "12-edo", "", "C4", 60f, 0, 0, ElementTemplates.DrumHead);
                    d.templates.Clear();
                    d.templates.Add(ElementTemplates.Make(ElementTemplates.DrumHead, "kick", new Vector3(0.45f, 0.2f, 0.45f)));
                    d.templates.Add(ElementTemplates.Make(ElementTemplates.DrumHead, "drum", new Vector3(0.28f, 0.08f, 0.28f)));
                    d.templates.Add(ElementTemplates.Make(ElementTemplates.DrumHead, "cymbal", new Vector3(0.36f, 0.008f, 0.36f)));
                    d.templates[2].sharpness = 0.8f;
                    d.templates[2].hardness = 0.9f;
                    d.defaultTemplate = "drum";
                    // Front (−z) is the player's side; the pieces at a seated player's reach.
                    Free(d, "Kick", "kick", new Vector3(0f, 0.1f, 0.2f), 0);
                    Free(d, "Snare", "drum", new Vector3(-0.3f, 0.45f, -0.05f), 0);
                    Free(d, "Hi-Hat", "cymbal", new Vector3(-0.58f, 0.6f, 0.05f), 1);
                    Free(d, "High Tom", "drum", new Vector3(-0.15f, 0.62f, 0.2f), 0);
                    Free(d, "Mid Tom", "drum", new Vector3(0.17f, 0.62f, 0.2f), 0);
                    Free(d, "Floor Tom", "drum", new Vector3(0.45f, 0.42f, -0.02f), 0);
                    Free(d, "Crash", "cymbal", new Vector3(-0.4f, 0.85f, 0.42f), 1);
                    Free(d, "Ride", "cymbal", new Vector3(0.62f, 0.78f, 0.3f), 1);
                    return d;
                }
                case CurvedBars:
                {
                    LayoutDefinition d = New(ArrangementKind.Curve, "12-edo", "ionian", "C4", 60f, 0, 15, ElementTemplates.Bar);
                    // Narrow and short enough for the bends: no bar lies in the next.
                    d.templates[0].size.x = 0.04f;
                    d.curve.start = new Vector3(-0.5f, 0f, 0f);
                    d.curve.startHandle = new Vector3(0.4f, 0f, 0.5f);
                    d.curve.end = new Vector3(0.5f, 0f, 0f);
                    d.curve.endHandle = new Vector3(-0.4f, 0f, -0.5f);
                    d.sizeByPitch = new SizeByPitch { mode = SizeMode.Bar, lengthAtLowest = 0.24f, least = 0.05f, greatest = 1f, axis = LayoutAxis.Z };
                    return d;
                }
                case CurvedHarp:
                {
                    LayoutDefinition d = New(ArrangementKind.TwoCurves, "12-edo", "ionian", "C3", 48f, 0, 15, ElementTemplates.String);
                    // Both bow away from the player, as the arc of the other harp does.
                    d.twoCurves.a = new CurveShape(new Vector3(-0.3f, 0f, 0f), new Vector3(0.2f, 0f, 0.13f), new Vector3(0.3f, 0f, 0f), new Vector3(-0.2f, 0f, 0.13f));
                    d.twoCurves.b = new CurveShape(new Vector3(-0.3f, 0.62f, 0f), new Vector3(0.15f, 0.04f, 0.1f), new Vector3(0.3f, 0.2f, 0f), new Vector3(-0.25f, -0.02f, 0.16f));
                    d.twoCurves.longAxis = LayoutAxis.Y;
                    return d;
                }
                default: return null;
            }
        }

        private static LayoutDefinition New(ArrangementKind kind, string tuning, string scale, string root, float rootNote, int firstStep, int stepCount, string template)
        {
            LayoutDefinition d = new() { arrangement = kind };
            d.pitches.tuning = tuning;
            d.pitches.scale = scale;
            d.pitches.root = new TypedPitch(root, rootNote);
            d.pitches.rangeMode = RangeMode.Steps;
            d.pitches.firstStep = firstStep;
            d.pitches.stepCount = stepCount;
            d.templates.Clear();
            d.templates.Add(ElementTemplates.Make(template));
            d.defaultTemplate = template;
            return d;
        }

        /// <summary>A piece placed by hand, its pitch a drum name of General MIDI.</summary>
        private static void Free(LayoutDefinition d, string drum, string template, Vector3 position, int classIndex)
        {
            NameTable drums = NameTable.GeneralMidiPercussion();
            float note = drums.TryGet(drum, out double found) ? (float)found : 60f;
            d.free.slots.Add(new FreeSlot
            {
                id = d.free.NextId(), name = drum, position = position, pitch = new TypedPitch(drum, note),
                classIndex = classIndex, template = template,
            });
        }

        /// <summary>Throws if an id is unknown: for builders, which name presets in code.</summary>
        public static LayoutDefinition MakeOrThrow(string id) => Make(id) ?? throw new ArgumentException($"No preset '{id}'.", nameof(id));
    }
}
