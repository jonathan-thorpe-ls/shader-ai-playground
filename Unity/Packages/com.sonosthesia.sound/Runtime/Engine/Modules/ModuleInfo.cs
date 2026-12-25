// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.1, M2).

using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>What a cell's number stands for.</summary>
    public enum CellContent
    {
        Value,
        /// <summary>A place in the instrument's tables.</summary>
        Table,
        /// <summary>A place in the instrument's samples.</summary>
        Sample,
    }

    /// <summary>One cell of a module as a panel shows it.</summary>
    public sealed class ModuleCellInfo
    {
        /// <summary>The name a patch stores after the slot's, without spaces: <c>Slot1.Feedback</c>.</summary>
        public readonly string id;
        public readonly string label;
        public readonly ParamUnit unit;
        public readonly ParamTaper taper;
        public readonly ParamKind kind;
        public readonly string[] choices;
        public readonly CellContent content;

        public ModuleCellInfo(string label, ParamUnit unit = ParamUnit.None, ParamTaper taper = ParamTaper.Linear, ParamKind kind = ParamKind.Continuous, string[] choices = null,
            CellContent content = CellContent.Value)
        {
            this.content = content;
            this.label = label;
            this.unit = unit;
            this.taper = taper;
            this.kind = kind;
            this.choices = choices;
            id = label.Replace(" ", "").Replace("-", "");
        }
    }

    /// <summary>
    /// What a panel, a patch and the documentation need to know of a module (phase 8 plan §5.1):
    /// its name, a line on what it does, and its cells' labels. Managed; the audio thread reads
    /// <see cref="ModuleCatalogue"/>.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ModuleInfo
    {
        public readonly ModuleType type;
        public readonly string label, summary;
        public readonly IReadOnlyList<ModuleCellInfo> cells;

        ModuleInfo(ModuleType type, string label, string summary, params ModuleCellInfo[] cells)
        {
            this.type = type;
            this.label = label;
            this.summary = summary;
            this.cells = cells;
        }

        static ModuleCellInfo Percent(string label) => new ModuleCellInfo(label, ParamUnit.Percent);
        static ModuleCellInfo Hz(string label) => new ModuleCellInfo(label, ParamUnit.Hz, ParamTaper.Exponential);
        static ModuleCellInfo Seconds(string label) => new ModuleCellInfo(label, ParamUnit.Seconds, ParamTaper.Exponential);
        static ModuleCellInfo Decibels(string label) => new ModuleCellInfo(label, ParamUnit.Decibels);

        static ModuleCellInfo Choice(string label, params string[] choices) => new ModuleCellInfo(label, ParamUnit.None, ParamTaper.Linear, ParamKind.Choice, choices);

        static readonly string[] TableNames = TableSlotNames();

        static string[] TableSlotNames()
        {
            var names = new string[ModuleCatalogue.TableSlots];
            for (int i = 0; i < names.Length; i++) names[i] = "Slot " + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return names;
        }

        static ModuleCellInfo TableOf(string label) => new ModuleCellInfo(label, ParamUnit.None, ParamTaper.Linear, ParamKind.Choice, TableNames, CellContent.Table);
        static ModuleCellInfo SampleOf(string label) => new ModuleCellInfo(label, ParamUnit.None, ParamTaper.Linear, ParamKind.Choice, TableNames, CellContent.Sample);
        static ModuleCellInfo Cents(string label) => new ModuleCellInfo(label, ParamUnit.Cents);
        static ModuleCellInfo Copies() => Choice("Unison", "1", "2", "3", "4");
        static ModuleCellInfo RatioOf(string label) => new ModuleCellInfo(label, ParamUnit.None, ParamTaper.Exponential);

        static readonly ModuleInfo[] All =
        {
            new ModuleInfo(ModuleType.Off, "Off", "Nothing: the sound passes untouched."),
            new ModuleInfo(ModuleType.Chorus, "Chorus", "Two short delays that sweep apart: width and movement.", Hz("Rate"), Percent("Depth")),
            new ModuleInfo(ModuleType.Delay, "Delay", "One echo, repeated, each darker than the last.", Seconds("Time"), Percent("Feedback")),
            new ModuleInfo(ModuleType.Reverb, "Reverb", "A room of eight delay lines.", Seconds("Decay"), Percent("Damping")),
            new ModuleInfo(ModuleType.Equaliser, "Equaliser", "Low and high shelves and one band between them.", Decibels("Low"), Hz("Mid Frequency"), Decibels("Mid"), Decibels("High")),
            new ModuleInfo(ModuleType.Compressor, "Compressor", "Brings loud parts down, so that soft ones can come up.", Decibels("Threshold"), new ModuleCellInfo("Ratio", ParamUnit.None, ParamTaper.Exponential), Decibels("Make-up"), Seconds("Attack"), Seconds("Release"), Decibels("Knee")),
            new ModuleInfo(ModuleType.Plate, "Plate", "A dense, bright reverberation, as of a sheet of steel.", Seconds("Decay"), Percent("Damping"), Percent("Size"), new ModuleCellInfo("Pre-delay", ParamUnit.Seconds), Percent("Diffusion"), Hz("Bandwidth"), Percent("Modulation")),
            new ModuleInfo(ModuleType.Phaser, "Phaser", "Notches that sweep through the sound.", Hz("Centre"), Percent("Feedback"), Percent("Depth"), Hz("Rate"), Choice("Stages", "2", "4", "6", "8", "10", "12"), Percent("Spread")),
            new ModuleInfo(ModuleType.Flanger, "Flanger", "A very short delay that sweeps: a comb that moves.", Seconds("Delay"), Percent("Feedback"), Percent("Depth"), Hz("Rate"), Percent("Spread")),
            new ModuleInfo(ModuleType.Echoes, "Echoes", "Three echoes that repeat as a pattern.", new ModuleCellInfo("Time", ParamUnit.None, ParamTaper.Exponential), Percent("Feedback"), Percent("Spacing"), Hz("Low Cut"), Hz("High Cut"), Percent("Width"), Percent("Wobble"), Choice("Count In", "Seconds", "Beats")),
            new ModuleInfo(ModuleType.CombBank, "Comb Bank", "Six tuned lines: whatever passes rings as a chord.", new ModuleCellInfo("Tune", ParamUnit.Semitones), Percent("Feedback"), new ModuleCellInfo("Spread", ParamUnit.Cents), Hz("Damping"), Choice("Chord", "Unison", "Octaves", "Fifths", "Minor", "Major", "Suspended"), Percent("Width")),
            new ModuleInfo(ModuleType.Tube, "Tube", "A resonating length, entered at one point and heard at two.", Hz("Tune"), Percent("Feedback"), Hz("Damping"), Percent("Input"), Percent("Left Pickup"), Percent("Right Pickup"), Choice("Ends", "Alike", "One Inverted")),
            new ModuleInfo(ModuleType.Bodies, "Bodies", "Three resonating bodies, side by side.", Hz("Size"), Seconds("Decay"), Percent("Brightness"), Choice("Shape", "String", "Bar", "Plate"), Percent("Spread"), Percent("Drive")),
            new ModuleInfo(ModuleType.GrainDelay, "Grain Delay", "The last moments cut into grains, scattered and transposed.", new ModuleCellInfo("Rate", ParamUnit.Hz, ParamTaper.Exponential), Seconds("Length"), new ModuleCellInfo("Transpose", ParamUnit.Semitones), Percent("Feedback"), Seconds("Delay"), Percent("Jitter"), Hz("Tone"), Percent("Spread")),

            new ModuleInfo(ModuleType.Wave, "Wave", "One wavetable, bent or read along its frames.", Percent("Position"), Percent("Warp"), Cents("Detune"), Percent("Position Spread"), TableOf("Table"), Choice("Warp Mode", "None", "Bend", "Sync", "Mirror", "Squeeze", "Spectrum"), Copies()),
            new ModuleInfo(ModuleType.Double, "Double", "Two wavetables an interval apart, one fading into the other.", Percent("Position"), Percent("Second Position"), Percent("Balance"), new ModuleCellInfo("Interval", ParamUnit.Semitones), TableOf("Table"), TableOf("Second Table"), Cents("Detune"), Copies()),
            new ModuleInfo(ModuleType.Fm, "FM", "One wavetable that shakes the phase of another: from a shimmer to a bell.", new ModuleCellInfo("Index"), RatioOf("Ratio"), Percent("Position"), Percent("Modulator Position"), TableOf("Table"), TableOf("Modulator Table"), Cents("Detune"), Copies()),
            new ModuleInfo(ModuleType.Ring, "Ring", "Two wavetables multiplied: the sums and differences of their tones.", Percent("Amount"), RatioOf("Ratio"), Percent("Position"), Percent("Second Position"), TableOf("Table"), TableOf("Second Table"), Cents("Detune"), Copies()),
            new ModuleInfo(ModuleType.Cascade, "Cascade", "A wavetable and quieter copies of it higher up, as a stack.", Percent("Position"), Decibels("Falloff"), new ModuleCellInfo("Copies"), Percent("Stretch"), TableOf("Table"), Choice("Steps", "All", "Odd", "Octaves")),
            new ModuleInfo(ModuleType.CycleGrains, "Cycle Grains", "Short grains, one for each cycle of the note: a formant that stays while the pitch moves.", Hz("Formant"), Percent("Position"), new ModuleCellInfo("Overlap"), Percent("Scatter"), TableOf("Table"), Choice("Formant Is", "Fixed", "With The Note")),
            new ModuleInfo(ModuleType.Noise, "Noise", "Noise from dark to bright, dense or as single grains of dust.", Percent("Colour"), Hz("Density"), Choice("Kind", "White", "Velvet")),
            new ModuleInfo(ModuleType.Sample, "Sample", "A recording, tuned to the note.", Percent("Start"), Percent("Key Follow"), SampleOf("Sample"), Choice("Loop", "As Recorded", "Once")),
            new ModuleInfo(ModuleType.Grains, "Grains", "A recording in small pieces, from a place that can stand still.", Percent("Position"), new ModuleCellInfo("Speed"), Seconds("Size"), Percent("Scatter"), new ModuleCellInfo("Overlap"), new ModuleCellInfo("Pitch Scatter", ParamUnit.Semitones), SampleOf("Sample"), Percent("Key Follow")),

            new ModuleInfo(ModuleType.Filter, "Filter", "A clean filter of six shapes.", Hz("Cutoff"), Percent("Resonance"), Percent("Key Follow"), Choice("Response", "Low-pass 12", "Low-pass 24", "Band-pass", "High-pass 12", "High-pass 24", "Notch")),
            new ModuleInfo(ModuleType.Ladder, "Ladder", "A steep low-pass that thickens as it is driven, and whistles at the end of its resonance.", Hz("Cutoff"), Percent("Resonance"), Decibels("Drive"), Percent("Key Follow")),
            new ModuleInfo(ModuleType.Drive, "Drive", "A filter that saturates: the more it is pushed, the denser.", Hz("Cutoff"), Percent("Resonance"), Decibels("Drive"), Percent("Key Follow"), Choice("Response", "Low-pass", "Band-pass", "High-pass")),
            new ModuleInfo(ModuleType.Comb, "Comb", "A tuned echo so short that it is a tone: a string laid over the sound.", Hz("Frequency"), Percent("Feedback"), Hz("Damping"), Percent("Key Follow")),
            new ModuleInfo(ModuleType.LoopFilter, "Loop Filter", "A filter with something in its feedback: each time round, the sound is changed again.", Hz("Cutoff"), Percent("Feedback"), Percent("Amount"), Percent("Key Follow"), Choice("Kind", "Low-pass", "All-pass"), Choice("In The Loop", "Nothing", "Shaper", "Shift", "Ring Modulation")),
            new ModuleInfo(ModuleType.RingMod, "Ring Mod", "The sound times a sine: every tone splits in two.", Hz("Frequency"), Percent("Key Follow")),
            new ModuleInfo(ModuleType.FreqShift, "Frequency Shift", "Every tone moved by as many hertz: a harmony that comes apart.", new ModuleCellInfo("Shift", ParamUnit.Hz), Percent("Feedback")),
            new ModuleInfo(ModuleType.Shaper, "Shaper", "Drive, fold or crush.", Decibels("Drive"), Percent("Rate"), new ModuleCellInfo("Bits"), Choice("Mode", "Drive", "Fold", "Crush")),
            new ModuleInfo(ModuleType.TableShaper, "Table Shaper", "A wavetable as the curve the sound is bent by.", Decibels("Drive"), Percent("Position"), Percent("Detail"), TableOf("Table")),
            new ModuleInfo(ModuleType.InsertPhaser, "Phaser", "Notches that sweep through one channel.", Hz("Centre"), Percent("Feedback"), Percent("Depth"), Hz("Rate"), Choice("Stages", "2", "4", "6", "8", "10", "12")),
        };

        public static int Count => All.Length;

        public static ModuleInfo Of(ModuleType type)
        {
            foreach (ModuleInfo info in All)
                if (info.type == type) return info;
            throw new ArgumentOutOfRangeException(nameof(type), type, "not in the list of modules");
        }

        /// <summary>The names of the effects, by number: a slot's choices.</summary>
        public static string[] EffectLabels()
        {
            var labels = new string[ModuleCatalogue.EffectCount + 1];
            for (int i = 0; i < labels.Length; i++) labels[i] = All[i].label;
            return labels;
        }

        /// <summary>The names of the sources, by their place in <see cref="ModuleCatalogue.SourceAt"/>.</summary>
        public static string[] SourceLabels()
        {
            var labels = new string[ModuleCatalogue.SourceCount + 1];
            for (int i = 0; i < labels.Length; i++) labels[i] = Of(ModuleCatalogue.SourceAt(i)).label;
            return labels;
        }

        /// <summary>The names of the inserts, by their place in <see cref="ModuleCatalogue.InsertAt"/>.</summary>
        public static string[] InsertLabels()
        {
            var labels = new string[ModuleCatalogue.InsertCount + 1];
            for (int i = 0; i < labels.Length; i++) labels[i] = Of(ModuleCatalogue.InsertAt(i)).label;
            return labels;
        }

        /// <summary>The names of what an output slot can hold, by their place in <see cref="ModuleCatalogue.OutputAt"/>.</summary>
        public static string[] OutputLabels()
        {
            var labels = new string[ModuleCatalogue.OutputCount + 1];
            for (int i = 0; i < labels.Length; i++)
            {
                ModuleType type = ModuleCatalogue.OutputAt(i);
                // An effect and an insert may share a name: both are phasers.
                labels[i] = type == ModuleType.InsertPhaser ? "Plain Phaser" : Of(type).label;
            }
            return labels;
        }

        /// <summary>A cell as a parameter: its range from the catalogue, its label from here.</summary>
        public ParamInfo Describe(int cell, string idPrefix, ParamGroup group)
        {
            ParamSpec spec = ModuleCatalogue.Cell(type, cell);
            if (cell >= cells.Count) return new ParamInfo { id = idPrefix + "Cell" + (cell + 1), label = "", group = group, spec = spec, persist = false };
            ModuleCellInfo c = cells[cell];
            return new ParamInfo
            {
                id = idPrefix + c.id, label = c.label, group = group, unit = c.unit, taper = c.taper, kind = c.kind,
                choices = c.choices, persist = true, spec = spec,
            };
        }
    }
}
