// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.4, M2).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>
    /// Every type of node, and the only place that says what ports and options one has: the builder,
    /// the window and the tests read it. The modules of <see cref="ModuleCatalogue"/> are here with
    /// nothing written by hand; the rest are the graph's own operations.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class SoundNodeCatalogue
    {
        public const string Sources = "Sources", Inserts = "Inserts", Effects = "Effects", Notes = "Notes", Shape = "Shape", Audio = "Audio",
            Control = "Control", Ends = "Ends";

        /// <summary>The seconds a value takes to reach a new one, for a value that is edited while it is heard.</summary>
        const float Smoothing = 0.01f;

        public const float LowestPitch = 0f, HighestPitch = 135f, DefaultPitch = 48f;
        /// <summary>The longest <c>Delay Line</c> and <c>Feedback</c>, in seconds.</summary>
        public const float LongestDelay = 4f;

        static readonly List<SoundNodeInfo> Types = new List<SoundNodeInfo>();
        static readonly Dictionary<string, SoundNodeInfo> ById = new Dictionary<string, SoundNodeInfo>(StringComparer.Ordinal);

        public static IReadOnlyList<SoundNodeInfo> All => Types;
        public static bool TryFind(string id, out SoundNodeInfo info)
        {
            info = null;
            return id != null && ById.TryGetValue(id, out info);
        }

        public static SoundNodeInfo Of(string id) => TryFind(id, out SoundNodeInfo info) ? info : throw new ArgumentException("no such node: " + id);

        static SoundNodeCatalogue()
        {
            AddNotes();
            AddShapes();
            AddAudio();
            AddControl();
            AddEnds();
            AddModules();
        }

        // ------------------------------------------------------------------ the graph's own

        static void AddNotes()
        {
            Node("Note", "Note", Notes, GraphOp.Alias, "The note being played. All that follows it runs once for each note, until a Voice Mix.")
                .Out("Pitch", PortKind.Control, "The note number, with glide and bend.")
                .Out("Velocity", PortKind.Control, "How hard it was struck, 0 to 1.")
                .Out("Gate", PortKind.Gate, "On while the key is held.")
                .Out("X", PortKind.Control, "The finger's movement across, -1 to 1.")
                .Out("Y", PortKind.Control, "The finger's movement along, -1 to 1.")
                .Out("Random", PortKind.Control, "A number of the note's own, -1 to 1.");
            Node("VoiceMix", "Voice Mix", Notes, GraphOp.VoiceMix, "The sum of the notes: the border between what each note has and what they share.")
                .AudioIn("Left", required: true).AudioIn("Right", rest: PortRest.LeftSide)
                .In("Level", 0f, 2f, 1f, ParamUnit.None, "How loud each note is.")
                .In("Pan", -1f, 1f, 0f, ParamUnit.None, "Where each note is, from left to right.")
                .Number("Tail", 0f, 30f, 4f, "The most seconds a note may ring once it is released and its envelopes have ended.")
                .Out("Left", PortKind.Audio, "The notes, left.").Out("Right", PortKind.Audio, "The notes, right.");
            Node("Mode", "Mode", Notes, GraphOp.Mode, "How notes follow one another. Without this node, up to eight sound together.")
                .In("Glide", 0f, 5f, 0f, ParamUnit.Seconds, "The time to reach the next note's pitch.", taper: ParamTaper.Power)
                .Choice("Voices", 0, "Poly: eight at once. Mono: one, its envelopes started by each. Legato: one, its envelopes started when none is held.", "Poly", "Mono", "Legato");
        }

        static void AddShapes()
        {
            Node("Envelope", "Envelope", Shape, GraphOp.Envelope, "A shape drawn in points, up to 64 of them, that can wait and loop.")
                .GateIn("Gate", PortRest.NoteGate)
                .Text("Points", NodeOptionKind.Envelope, EnvelopeText.Default, "Its points: time, level and curve.")
                .Text("Name", NodeOptionKind.Text, "", "A name puts it in the panel and in patches.")
                .Out("Out", PortKind.Control, "0 to 1.");
            Node("Adsr", "ADSR", Shape, GraphOp.Adsr, "The plain envelope: attack, decay, sustain, release.")
                .GateIn("Gate", PortRest.NoteGate)
                .In("Attack", 0.001f, 20f, 0.005f, ParamUnit.Seconds, "To the top.", ParamTaper.Exponential)
                .In("Decay", 0.001f, 20f, 0.2f, ParamUnit.Seconds, "From the top to the sustain.", ParamTaper.Exponential)
                .In("Sustain", 0f, 1f, 0.7f, ParamUnit.Percent, "The level while the gate is on.")
                .In("Release", 0.001f, 20f, 0.3f, ParamUnit.Seconds, "To nothing, once the gate is off.", ParamTaper.Exponential)
                .Out("Out", PortKind.Control, "0 to 1.");
            Node("Modulator", "Modulator", Shape, GraphOp.Modulator, "A slow oscillator or a sequence of steps. One that nothing of a note feeds is shared by all notes.")
                .In("Rate", 0.01f, 50f, 1f, ParamUnit.Hz, "Cycles, or steps, a second.", ParamTaper.Exponential)
                .GateIn("Reset", PortRest.Nothing, "Each start begins the cycle again.")
                .Choice("Kind", 0, "An oscillator, or steps.", "LFO", "Steps")
                .Choice("Shape", 0, "The oscillator's shape.", "Sine", "Triangle", "Ramp Up", "Ramp Down", "Square", "Sample And Hold", "Smooth Random")
                .Toggle("Sync", 0f, "Follows the tempo, by the division, instead of the rate.")
                .Choice("Division", 4, "One cycle, or one step, in musical time.", DivisionNames())
                .Text("Steps", NodeOptionKind.Steps, "1 0 0.5 0", "The steps' values, -1 to 1, up to sixteen.")
                .Number("Glide", 0f, 1f, 0f, "How much of a step is spent reaching it.")
                .Out("Out", PortKind.Control, "-1 to 1.").Out("Gate", PortKind.Gate, "On while the value is above 0, started again by each cycle or step.");
            Node("Slew", "Slew", Shape, GraphOp.Slew, "Follows a value slowly.")
                .In("In", -100000f, 100000f, 0f, ParamUnit.None, "What is followed.")
                .In("Rise", 0f, 20f, 0.1f, ParamUnit.Seconds, "The time it needs upwards.", ParamTaper.Power)
                .In("Fall", 0f, 20f, 0.1f, ParamUnit.Seconds, "The time it needs downwards.", ParamTaper.Power)
                .Out("Out", PortKind.Control, "The value, slower.");
            Node("SampleAndHold", "Sample And Hold", Shape, GraphOp.SampleAndHold, "Takes a value at each start of the gate, and keeps it until the next.")
                .In("In", -100000f, 100000f, 0f, ParamUnit.None, "What is taken.")
                .GateIn("Trigger", PortRest.NoteGate)
                .Out("Out", PortKind.Control, "The value kept.");
            Node("Follower", "Follower", Shape, GraphOp.Follower, "How loud a sound is, as a value.")
                .AudioIn("In", required: true)
                .In("Attack", 0.001f, 5f, 0.005f, ParamUnit.Seconds, "How fast it rises.", ParamTaper.Exponential)
                .In("Release", 0.001f, 5f, 0.1f, ParamUnit.Seconds, "How fast it falls.", ParamTaper.Exponential)
                .Out("Out", PortKind.Control, "0 for silence, 1 for the loudest.");
        }

        static void AddAudio()
        {
            Node("Oscillator", "Oscillator", Sources, GraphOp.Oscillator, "A plain oscillator: saw, pulse, triangle or sine, free of aliasing.")
                .In("Pitch", LowestPitch, HighestPitch, DefaultPitch, ParamUnit.Semitones, "The note number it plays. Unconnected, the note's.", rest: PortRest.NotePitch)
                .In("Detune", -96f, 96f, 0f, ParamUnit.Semitones, "Added to the pitch.")
                .In("Width", 0.01f, 0.99f, 0.5f, ParamUnit.Percent, "How long the pulse is high.")
                .Choice("Shape", 0, "Its wave.", "Saw", "Pulse", "Triangle", "Sine")
                .Out("Out", PortKind.Audio, "The sound.");
            Node("PlainNoise", "Plain Noise", Sources, GraphOp.Noise, "White noise.").Out("Out", PortKind.Audio, "The sound.");
            Node("PlainFilter", "Plain Filter", Inserts, GraphOp.Filter, "The subtractive synthesizer's filter, 12 dB an octave.")
                .AudioIn("In", required: true)
                .In("Cutoff", 20f, 20000f, 2000f, ParamUnit.Hz, "Where it cuts.", ParamTaper.Exponential)
                .In("Resonance", 0f, 1f, 0f, ParamUnit.Percent, "How much it rings there.")
                .Choice("Response", 0, "What passes.", "Low-pass", "Band-pass", "High-pass")
                .Out("Out", PortKind.Audio, "The sound.");
            Node("PlainLadder", "Plain Ladder", Inserts, GraphOp.Ladder, "The subtractive synthesizer's ladder, 24 dB an octave.")
                .AudioIn("In", required: true)
                .In("Cutoff", 20f, 20000f, 2000f, ParamUnit.Hz, "Where it cuts.", ParamTaper.Exponential)
                .In("Resonance", 0f, 1f, 0f, ParamUnit.Percent, "How much it rings there; it whistles at the end.")
                .Out("Out", PortKind.Audio, "The sound.");

            Builder mix = Node("Mix", "Mix", Audio, GraphOp.Mix, "Up to four sounds added, each at its level.");
            foreach (string input in new[] { "A", "B", "C", "D" }) mix.AudioIn(input);
            foreach (string input in new[] { "A", "B", "C", "D" }) mix.In("Level" + input, 0f, 4f, 1f, ParamUnit.None, "The level of " + input + ".", label: "Level " + input);
            mix.Out("Out", PortKind.Audio, "The sum.");
            Node("Amp", "Amp", Audio, GraphOp.Amp, "A sound made louder or softer. An envelope here is what ends a note.")
                .AudioIn("In", required: true)
                .In("Gain", 0f, 16f, 1f, ParamUnit.None, "What the sound is multiplied by.")
                .Out("Out", PortKind.Audio, "The sound.");
            Node("Multiply", "Multiply Audio", Audio, GraphOp.MultiplyAudio, "Two sounds multiplied, sample by sample.")
                .AudioIn("A", required: true).AudioIn("B", required: true)
                .Out("Out", PortKind.Audio, "The product.");
            Node("Pan", "Pan", Audio, GraphOp.Pan, "One sound placed between left and right.")
                .AudioIn("In", required: true)
                .In("Pan", -1f, 1f, 0f, ParamUnit.None, "-1 for left, 1 for right.")
                .Out("Left", PortKind.Audio, "Left.").Out("Right", PortKind.Audio, "Right.");
            Node("Crossfade", "Crossfade", Audio, GraphOp.Crossfade, "From one sound to another.")
                .AudioIn("A").AudioIn("B")
                .In("Mix", 0f, 1f, 0.5f, ParamUnit.Percent, "0 for A, 1 for B.")
                .Choice("Law", 0, "Linear for sounds that are alike, equal power for others.", "Linear", "Equal Power")
                .Out("Out", PortKind.Audio, "The mixture.");
            Node("DelayLine", "Delay Line", Audio, GraphOp.DelayLine, "A sound, later.")
                .AudioIn("In", required: true)
                .In("Time", 0f, LongestDelay, 0.25f, ParamUnit.Seconds, "How much later. Moved, it bends the pitch.", ParamTaper.Power)
                .Number("Longest", 0.01f, LongestDelay, 1f, "The most it can be, in seconds: what memory is kept for.")
                .Out("Out", PortKind.Audio, "The sound, later.");
            Node("Feedback", "Feedback", Audio, GraphOp.FeedbackRead, "The only way to make a loop: what goes in comes out later, softly limited so that no loop runs away.")
                .AudioIn("In", required: true)
                .In("Time", 0f, LongestDelay, 0.25f, ParamUnit.Seconds, "Once round, at least 34 samples.", ParamTaper.Power)
                .In("Pitch", LowestPitch, HighestPitch, DefaultPitch, ParamUnit.Semitones, "Tuned, the loop rings at this note number. Unconnected, the note's.", rest: PortRest.NotePitch)
                .In("Gain", -1f, 1f, 0.9f, ParamUnit.None, "How much of it comes back.")
                .Toggle("Tuned", 0f, "Once round is one cycle of the pitch, instead of the time.")
                .Number("Longest", 0.01f, LongestDelay, 1f, "The most the time can be, in seconds: what memory is kept for.")
                .Out("Out", PortKind.Audio, "What went in, later.");
            Node("DcBlock", "DC Block", Audio, GraphOp.DcBlock, "Takes away what stands still in a sound.")
                .AudioIn("In", required: true).Out("Out", PortKind.Audio, "The sound, around 0.");
            Node("ToAudio", "To Audio", Audio, GraphOp.ToAudio, "A value as a sound, moved smoothly.")
                .In("In", -16f, 16f, 0f, ParamUnit.None, "The value.").Out("Out", PortKind.Audio, "The value, every sample.");
        }

        static void AddControl()
        {
            Node("Constant", "Constant", Control, GraphOp.Alias, "A value for several inputs.")
                .In("Value", -100000f, 100000f, 0f, ParamUnit.None, "The value.").Out("Out", PortKind.Control, "The value.");
            Node("Parameter", "Parameter", Control, GraphOp.Alias, "A value of the instrument: in its panel, in its patches, and open to streams.")
                .Text("Name", NodeOptionKind.Text, "", "Its name, unique in the graph.")
                .Text("Group", NodeOptionKind.Text, "", "The part of the panel it is in.")
                .Number("Default", -100000f, 100000f, 0.5f, "Where it starts.")
                .Number("Minimum", -100000f, 100000f, 0f, "The least it can be.")
                .Number("Maximum", -100000f, 100000f, 1f, "The most it can be.")
                .Choice("Unit", 0, "What it is counted in.", Enum.GetNames(typeof(ParamUnit)))
                .Choice("Taper", 0, "How the control moves over the range.", Enum.GetNames(typeof(ParamTaper)))
                .Toggle("PerNote", 0f, "Can be moved for one note alone, by a finger or an object.", "Per Note")
                .Out("Out", PortKind.Control, "The value.");
            Binary("Add", "Add", GraphOp.Add, "A + B.", 0f);
            Binary("Times", "Multiply", GraphOp.Times, "A times B.", 1f);
            Node("Scale", "Scale", Control, GraphOp.Scale, "One range put on another. It goes on beyond the ends: Clamp holds it.")
                .In("In", -100000f, 100000f, 0f, ParamUnit.None, "The value.")
                .In("InMin", -100000f, 100000f, 0f, ParamUnit.None, "Where the first range starts.", label: "In Min")
                .In("InMax", -100000f, 100000f, 1f, ParamUnit.None, "Where it ends.", label: "In Max")
                .In("OutMin", -100000f, 100000f, 0f, ParamUnit.None, "Where the second range starts.", label: "Out Min")
                .In("OutMax", -100000f, 100000f, 1f, ParamUnit.None, "Where it ends.", label: "Out Max")
                .Out("Out", PortKind.Control, "The value in the second range.");
            Node("Clamp", "Clamp", Control, GraphOp.Clamp, "Held between two values.")
                .In("In", -100000f, 100000f, 0f, ParamUnit.None, "The value.")
                .In("Min", -100000f, 100000f, 0f, ParamUnit.None, "The least.").In("Max", -100000f, 100000f, 1f, ParamUnit.None, "The most.")
                .Out("Out", PortKind.Control, "The value, held.");
            Node("Curve", "Curve", Control, GraphOp.Curve, "Bends the way from 0 to 1.")
                .In("In", -1f, 1f, 0f, ParamUnit.None, "The value; below 0 it is bent alike.")
                .In("Bend", -1f, 1f, 0f, ParamUnit.None, "Above 0 it starts slowly, below 0 fast.")
                .Out("Out", PortKind.Control, "The value, bent.");
            Node("Quantise", "Quantise", Control, GraphOp.Quantise, "The nearest step.")
                .In("In", -100000f, 100000f, 0f, ParamUnit.None, "The value.").In("Step", 0f, 100000f, 1f, ParamUnit.None, "The size of a step; 0 for none.")
                .Out("Out", PortKind.Control, "The nearest step.");
            Node("Compare", "Compare", Control, GraphOp.Compare, "On while A is above B.")
                .In("A", -100000f, 100000f, 0f, ParamUnit.None, "The value.").In("B", -100000f, 100000f, 0f, ParamUnit.None, "What it must pass.")
                .Out("Gate", PortKind.Gate, "On while A is above B.");
            Node("Octaves", "Octaves", Control, GraphOp.Octaves, "A frequency moved by octaves: how an envelope should open a filter.")
                .In("In", 0f, 100000f, 1000f, ParamUnit.Hz, "The frequency, or any ratio.").In("Shift", -16f, 16f, 0f, ParamUnit.Octaves, "How many octaves.")
                .Out("Out", PortKind.Control, "The frequency moved.");
            Node("Decibels", "Decibels", Control, GraphOp.Decibels, "Decibels as a gain.")
                .In("In", -120f, 24f, 0f, ParamUnit.Decibels, "Decibels.").Out("Out", PortKind.Control, "1 for 0 dB.");
            Node("PitchToHz", "Pitch To Hz", Control, GraphOp.PitchToHz, "A note number as a frequency.")
                .In("Pitch", LowestPitch, HighestPitch, DefaultPitch, ParamUnit.Semitones, "The note number. Unconnected, the note's.", rest: PortRest.NotePitch)
                .Out("Out", PortKind.Control, "The frequency.");
        }

        static void AddEnds()
        {
            Node("AudioIn", "Audio In", Ends, GraphOp.AudioIn, "The sound this effect is applied to. A graph with this node is an effect.")
                .Out("Left", PortKind.Audio, "Left.").Out("Right", PortKind.Audio, "Right.");
            Node("Output", "Output", Ends, GraphOp.Output, "What is heard. Every graph has one.")
                .AudioIn("Left", required: true).AudioIn("Right", rest: PortRest.LeftSide);
        }

        // ------------------------------------------------------------------ the modules

        /// <summary>The id of a module's node: its type's name, which no operation of the graph's own has.</summary>
        public static string IdOf(ModuleType type) => type.ToString();

        static void AddModules()
        {
            for (int i = 1; i <= ModuleCatalogue.SourceCount; i++) Module(ModuleCatalogue.SourceAt(i), Sources, GraphOp.Source);
            for (int i = 1; i <= ModuleCatalogue.InsertCount; i++) Module(ModuleCatalogue.InsertAt(i), Inserts, GraphOp.Insert);
            for (int i = 1; i <= ModuleCatalogue.EffectCount; i++) Module((ModuleType)i, Effects, GraphOp.Effect);
        }

        static void Module(ModuleType type, string group, GraphOp op)
        {
            ModuleInfo info = ModuleInfo.Of(type);
            Builder b = Node(IdOf(type), info.label, group, op, info.summary);
            b.info.module = type;
            if (op == GraphOp.Source)
                b.In("Pitch", LowestPitch, HighestPitch, DefaultPitch, ParamUnit.Semitones, "The note number it plays. Unconnected, the note's.", rest: PortRest.NotePitch)
                    .In("Transpose", -96f, 96f, 0f, ParamUnit.Semitones, "Added to the pitch.")
                    .AudioIn("Mod", modulates: true)
                    .In("ModAmount", 0f, 1f, 0f, ParamUnit.Percent, "How much that sound moves this one, sample by sample.", label: "Mod Amount")
                    .In("ModPitch", LowestPitch, HighestPitch, DefaultPitch, ParamUnit.Semitones, "The note number of that sound, which decides how bright this one may be. Unconnected, the note's.",
                        rest: PortRest.NotePitch, label: "Mod Pitch");
            else
            {
                if (op == GraphOp.Insert) b.AudioIn("In", required: true);
                else b.AudioIn("Left", required: true).AudioIn("Right", rest: PortRest.LeftSide);
                if (FollowsPitch(info))
                    b.In("Pitch", LowestPitch, HighestPitch, 60f, ParamUnit.Semitones, "The note number that its key follow follows. Unconnected, the note's.", rest: PortRest.NotePitch);
            }
            for (int k = 0; k < info.cells.Count; k++)
            {
                ModuleCellInfo c = info.cells[k];
                ParamSpec spec = ModuleCatalogue.Cell(type, k);
                if (spec.smoothingSeconds > 0f) b.Port(c.id, c.label, spec, c.unit, c.taper, c.label + ".");
                else b.CellOption(c, spec, k);
            }
            if (op != GraphOp.Source)
                b.In("Mix", 0f, 1f, ModuleCatalogue.DefaultMix(type), ParamUnit.Percent, "How much of the sound goes through it.")
                    .In("Level", 0f, 4f, 1f, ParamUnit.None, "The level of what comes out of it.");
            if (op == GraphOp.Effect) b.Out("Left", PortKind.Audio, "Left.").Out("Right", PortKind.Audio, "Right.");
            else b.Out("Out", PortKind.Audio, "The sound.");
        }

        static bool FollowsPitch(ModuleInfo info)
        {
            foreach (ModuleCellInfo c in info.cells) if (c.id == "KeyFollow") return true;
            return false;
        }

        // ------------------------------------------------------------------ how they are written

        static string[] DivisionNames()
        {
            var names = new string[SyncDivisions.Count];
            for (int i = 0; i < names.Length; i++) names[i] = ((SyncDivision)i).ToString();
            return names;
        }

        static Builder Node(string id, string label, string group, GraphOp op, string summary)
        {
            var info = new SoundNodeInfo { id = id, label = label, group = group, op = op, summary = summary };
            Types.Add(info);
            ById.Add(id, info);
            return new Builder { info = info };
        }

        static void Binary(string id, string label, GraphOp op, string summary, float rest) =>
            Node(id, label, Control, op, summary)
                .In("A", -100000f, 100000f, rest, ParamUnit.None, "One value.").In("B", -100000f, 100000f, rest, ParamUnit.None, "The other.")
                .Out("Out", PortKind.Control, summary);

        struct Builder
        {
            public SoundNodeInfo info;

            public Builder In(string id, float min, float max, float defaultValue, ParamUnit unit, string summary, ParamTaper taper = ParamTaper.Linear,
                PortRest rest = PortRest.Value, string label = null)
            {
                info.inputs.Add(new NodePortInfo
                {
                    id = id, label = label ?? id, kind = PortKind.Control, unit = unit, taper = taper, rest = rest, summary = summary,
                    spec = new ParamSpec(min, max, defaultValue, Smoothing),
                });
                return this;
            }

            public Builder Port(string id, string label, ParamSpec spec, ParamUnit unit, ParamTaper taper, string summary)
            {
                info.inputs.Add(new NodePortInfo { id = id, label = label, kind = PortKind.Control, unit = unit, taper = taper, summary = summary, spec = spec });
                return this;
            }

            public Builder AudioIn(string id, bool required = false, PortRest rest = PortRest.Nothing, bool modulates = false)
            {
                info.inputs.Add(new NodePortInfo
                {
                    id = id, label = id, kind = PortKind.Audio, rest = rest, required = required, modulates = modulates,
                    summary = modulates ? "A sound that moves this one." : rest == PortRest.LeftSide ? "The right side; unconnected, the left's." : "A sound.",
                });
                return this;
            }

            public Builder GateIn(string id, PortRest rest, string summary = null)
            {
                info.inputs.Add(new NodePortInfo { id = id, label = id, kind = PortKind.Gate, rest = rest, summary = summary ?? "What starts it. Unconnected, the note." });
                return this;
            }

            public Builder Out(string id, PortKind kind, string summary)
            {
                info.outputs.Add(new NodePortInfo { id = id, label = id, kind = kind, summary = summary });
                return this;
            }

            public Builder Choice(string id, int defaultChoice, string summary, params string[] choices)
            {
                info.options.Add(new NodeOptionInfo { id = id, label = id, kind = NodeOptionKind.Choice, choices = choices, max = choices.Length - 1, defaultValue = defaultChoice, summary = summary });
                return this;
            }

            public Builder Toggle(string id, float defaultValue, string summary, string label = null)
            {
                info.options.Add(new NodeOptionInfo { id = id, label = label ?? id, kind = NodeOptionKind.Toggle, max = 1f, defaultValue = defaultValue, summary = summary });
                return this;
            }

            public Builder Number(string id, float min, float max, float defaultValue, string summary)
            {
                info.options.Add(new NodeOptionInfo { id = id, label = id, kind = NodeOptionKind.Number, min = min, max = max, defaultValue = defaultValue, summary = summary });
                return this;
            }

            public Builder Text(string id, NodeOptionKind kind, string defaultText, string summary)
            {
                info.options.Add(new NodeOptionInfo { id = id, label = id, kind = kind, defaultText = defaultText, summary = summary });
                return this;
            }

            public Builder CellOption(ModuleCellInfo c, ParamSpec spec, int cell)
            {
                bool named = c.content != CellContent.Value;
                info.options.Add(new NodeOptionInfo
                {
                    id = c.id, label = c.label, cell = cell, min = spec.min, max = spec.max, defaultValue = spec.defaultValue, defaultText = "",
                    kind = c.content == CellContent.Table ? NodeOptionKind.Table : c.content == CellContent.Sample ? NodeOptionKind.Sample
                        : c.kind == ParamKind.Choice ? NodeOptionKind.Choice : c.kind == ParamKind.Toggle ? NodeOptionKind.Toggle : NodeOptionKind.Number,
                    choices = named ? null : c.choices,
                    summary = c.content == CellContent.Table ? "The name of a wavetable; empty for the first." : c.content == CellContent.Sample ? "The name of a sample; empty for the first." : c.label + ".",
                });
                return this;
            }
        }
    }
}
