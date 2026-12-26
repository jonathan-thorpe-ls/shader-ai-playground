// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M10 and M11).

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>What a slot of the semi-modular instrument can hold.</summary>
    public enum SlotKind
    {
        /// <summary>The start of a channel: a source, in every note.</summary>
        Source,
        /// <summary>A channel's insert, in every note, on one channel.</summary>
        Insert,
        /// <summary>After a note's three channels: an insert, in every note, on two channels.</summary>
        Note,
        /// <summary>After the notes: an effect or an insert, once.</summary>
        Output,
    }

    /// <summary>What a route of the semi-modular instrument reads. Unipolar sources are 0..1, bipolar -1..1.</summary>
    public enum SemiModularSource
    {
        None,
        Velocity,
        /// <summary>(pitch - 60) / 60, from the note's pitch after glide.</summary>
        Key,
        /// <summary>A value in -1..1 drawn when the note starts.</summary>
        Random,
        Envelope1, Envelope2, Envelope3, Envelope4, Envelope5, Envelope6, Envelope7, Envelope8,
        Modulator1, Modulator2, Modulator3, Modulator4,
        NoteX,
        NoteY,
        ModWheel,
        Macro1, Macro2, Macro3, Macro4, Macro5, Macro6, Macro7, Macro8,
    }

    /// <summary>
    /// What a route moves, and up to <see cref="Release"/>'s group a note's own offset or value too.
    /// A slot's cells are what its module says they are (<see cref="ModuleCatalogue.Cell"/>). The
    /// output slots are shared by the notes: only a source shared by them reaches one.
    /// </summary>
    public enum SemiModularDestination
    {
        None,
        Pitch, Level,
        PitchA, PitchB, PitchC,
        LevelA, LevelB, LevelC,
        PanA, PanB, PanC,
        CrossB, CrossC,
        ACell1, ACell2, ACell3, ACell4,
        BCell1, BCell2, BCell3, BCell4,
        CCell1, CCell2, CCell3, CCell4,
        A1Cell1, A1Cell2, A1Cell3,
        A2Cell1, A2Cell2, A2Cell3,
        B1Cell1, B1Cell2, B1Cell3,
        B2Cell1, B2Cell2, B2Cell3,
        C1Cell1, C1Cell2, C1Cell3,
        C2Cell1, C2Cell2, C2Cell3,
        N1Cell1, N1Cell2, N1Cell3,
        N2Cell1, N2Cell2, N2Cell3,
        Modulator1Rate, Modulator2Rate, Modulator3Rate, Modulator4Rate,
        /// <summary>The stage factors (<see cref="StageFactor"/>), on every envelope of the note at once.</summary>
        Attack, Decay, Release, AttackCurve, ReleaseCurve, Peak,
        O1Cell1, O1Cell2, O1Cell3, O1Mix,
        O2Cell1, O2Cell2, O2Cell3, O2Mix,
        O3Cell1, O3Cell2, O3Cell3, O3Mix,
    }

    /// <summary>
    /// The parameters of the semi-modular instrument (phase 8 plan §5.5): fourteen slots of twelve,
    /// then the channels', the instrument's, the macros', the modulators' and the routes'. What a
    /// slot's cells mean, and their ranges, come from the module it holds, so a range is asked for
    /// with that module. The eight envelopes are not parameters: they are <see cref="EnvelopeShape"/>s.
    /// </summary>
    public static class SemiModularParameters
    {
        public const int Channels = 3, InsertsPerChannel = 2, NoteSlots = 2, OutputSlots = 3;
        /// <summary>The slots, in order: A, B, C; A1, A2, B1, B2, C1, C2; N1, N2; O1, O2, O3.</summary>
        public const int FirstInsert = Channels, FirstNoteSlot = FirstInsert + Channels * InsertsPerChannel, FirstOutputSlot = FirstNoteSlot + NoteSlots;
        public const int Slots = FirstOutputSlot + OutputSlots;
        /// <summary>The slots every note has of its own.</summary>
        public const int VoiceSlots = FirstOutputSlot;
        public const int PerSlot = 4 + ModuleContext.CellCount;

        /// <summary>A slot's parameters. A source has the last three of the first row where the others have those of the second.</summary>
        public const int Type = 0, CrossFrom = 1, CrossAmount = 2, Pitch = 3, Cell1 = 4;
        public const int On = 1, Mix = 2, LevelDb = 3;

        public const int LevelA = Slots * PerSlot, PanA = LevelA + Channels;
        public const int VelocitySensitivity = PanA + Channels, VoiceMode = VelocitySensitivity + 1, GlideSeconds = VoiceMode + 1, BendRange = GlideSeconds + 1,
            Tempo = BendRange + 1, PitchBend = Tempo + 1, ModWheel = PitchBend + 1, MasterGainDb = ModWheel + 1;
        public const int Macros = 8, Macro1 = MasterGainDb + 1;
        public const int Modulators = 4, Modulator1 = Macro1 + Macros;
        /// <summary>A modulator has the twenty-four parameters of the wavetable instrument's, in their order.</summary>
        public const int ModulatorStride = WavetableParameters.ModulatorStride;
        public const int Routes = 24, RouteStride = 4, Route1 = Modulator1 + Modulators * ModulatorStride;
        public const int Count = Route1 + Routes * RouteStride;

        public const int Envelopes = 8;
        public const int SourceCount = (int)SemiModularSource.Macro8 + 1;
        /// <summary>The destinations of a note; those after them belong to the output slots.</summary>
        public const int VoiceDestinations = (int)SemiModularDestination.O1Cell1;
        public const int DestinationCount = (int)SemiModularDestination.O3Mix + 1;
        /// <summary>The destinations of an output slot: three cells and its mix.</summary>
        public const int PerOutput = 4;

        // ------------------------------------------------------------------ slots

        public static int Of(int slot, int parameter) => slot * PerSlot + parameter;
        public static int Cell(int slot, int cell) => slot * PerSlot + Cell1 + cell;
        /// <summary>The slot a parameter belongs to; -1 for the others.</summary>
        public static int SlotOf(int parameter) => parameter >= 0 && parameter < LevelA ? parameter / PerSlot : -1;
        public static int InsertOf(int channel, int insert) => FirstInsert + channel * InsertsPerChannel + insert;

        public static SlotKind KindOf(int slot) =>
            slot < FirstInsert ? SlotKind.Source : slot < FirstNoteSlot ? SlotKind.Insert : slot < FirstOutputSlot ? SlotKind.Note : SlotKind.Output;

        /// <summary>How many modules a slot can choose from, <see cref="ModuleType.Off"/> counted.</summary>
        public static int ModuleCount(SlotKind kind) =>
            1 + (kind == SlotKind.Source ? ModuleCatalogue.SourceCount : kind == SlotKind.Output ? ModuleCatalogue.OutputCount : ModuleCatalogue.InsertCount);

        /// <summary>The module a slot's <see cref="Type"/> names: its place in the list of what the slot can hold.</summary>
        public static ModuleType ModuleAt(SlotKind kind, int index) =>
            kind == SlotKind.Source ? ModuleCatalogue.SourceAt(index) : kind == SlotKind.Output ? ModuleCatalogue.OutputAt(index) : ModuleCatalogue.InsertAt(index);

        /// <summary>The place of a module in a slot's list; 0 (off) for one the slot cannot hold.</summary>
        public static int IndexOf(SlotKind kind, ModuleType module) =>
            kind == SlotKind.Source ? ModuleCatalogue.SourceIndex(module) : kind == SlotKind.Output ? ModuleCatalogue.OutputIndex(module) : ModuleCatalogue.InsertIndex(module);

        /// <summary>The cells of a slot a route or a script can move.</summary>
        public static int MovableCells(SlotKind kind) => kind == SlotKind.Source ? ModuleCatalogue.MovableSourceCells : ModuleCatalogue.MovableInsertCells;

        public static int Route(int route) => Route1 + route * RouteStride;
        public static int Modulator(int modulator) => Modulator1 + modulator * ModulatorStride;

        // ------------------------------------------------------------------ ranges

        /// <summary>The range, default and smoothing of a parameter while its slot holds <paramref name="module"/>.</summary>
        public static ParamSpec Spec(int parameter, ModuleType module)
        {
            const float level = 0.01f;
            int slot = SlotOf(parameter);
            if (slot >= 0)
            {
                int k = parameter % PerSlot;
                SlotKind kind = KindOf(slot);
                if (k >= Cell1) return ModuleCatalogue.Cell(module, k - Cell1);
                if (k == Type) return new ParamSpec(0f, ModuleCount(kind) - 1, slot == 0 ? 1f : 0f, 0f);
                if (kind == SlotKind.Source)
                {
                    switch (k)
                    {
                        // A channel is moved by one before it: B by A, C by A or B, and A by none.
                        case CrossFrom: return new ParamSpec(0f, slot, 0f, 0f);
                        case CrossAmount: return new ParamSpec(0f, 1f, 0f, level);
                        default: return new ParamSpec(-48f, 48f, 0f, level);
                    }
                }
                switch (k)
                {
                    case On: return new ParamSpec(0f, 1f, 1f, 0f);
                    case Mix: return new ParamSpec(0f, 1f, ModuleCatalogue.DefaultMix(module), level);
                    default: return new ParamSpec(-24f, 12f, 0f, level);
                }
            }
            if (parameter >= Route1)
            {
                switch ((parameter - Route1) % RouteStride)
                {
                    case 0:
                    case 1: return new ParamSpec(0f, SourceCount - 1, 0f, 0f);
                    case 2: return new ParamSpec(0f, DestinationCount - 1, 0f, 0f);
                    default: return new ParamSpec(-1f, 1f, 0f, level);
                }
            }
            if (parameter >= Modulator1)
                return WavetableParameters.Spec(WavetableParam.Modulator1Kind + (parameter - Modulator1) % ModulatorStride);
            // Signed: the patch's own sound is at 0 (Virtual Instrument phase 4, M3).
            if (parameter >= Macro1) return new ParamSpec(-1f, 1f, 0f, level);
            if (parameter >= PanA && parameter < PanA + Channels) return new ParamSpec(-1f, 1f, 0f, level);
            if (parameter >= LevelA && parameter < PanA) return new ParamSpec(0f, 1f, 1f, level);
            switch (parameter)
            {
                case VelocitySensitivity: return new ParamSpec(0f, 1f, 1f, level);
                case VoiceMode: return new ParamSpec(0f, (int)WavetableVoiceMode.Legato, 0f, 0f);
                case GlideSeconds: return new ParamSpec(0f, 5f, 0f, 0f);
                case BendRange: return new ParamSpec(0f, 24f, 2f, 0f);
                case Tempo: return new ParamSpec(WavetableParameters.MinTempo, WavetableParameters.MaxTempo, 120f, 0f);
                case PitchBend: return new ParamSpec(-1f, 1f, 0f, 0.005f);
                case ModWheel: return new ParamSpec(0f, 1f, 0f, level);
                case MasterGainDb: return new ParamSpec(-96f, 0f, -12f, 0.02f);
                default: return new ParamSpec(0f, 0f, 0f, 0f);
            }
        }

        // ------------------------------------------------------------------ destinations

        /// <summary>The slot and cell a destination moves (an output's mix is its cell 3); false for one that is no cell.</summary>
        public static bool CellOf(int destination, out int slot, out int cell)
        {
            slot = cell = -1;
            const int sources = (int)SemiModularDestination.ACell1, inserts = (int)SemiModularDestination.A1Cell1;
            if (destination >= VoiceDestinations && destination < DestinationCount)
            {
                slot = FirstOutputSlot + (destination - VoiceDestinations) / PerOutput;
                cell = (destination - VoiceDestinations) % PerOutput;
                return true;
            }
            if (destination >= inserts && destination < (int)SemiModularDestination.Modulator1Rate)
            {
                slot = FirstInsert + (destination - inserts) / ModuleCatalogue.MovableInsertCells;
                cell = (destination - inserts) % ModuleCatalogue.MovableInsertCells;
                return true;
            }
            if (destination >= sources && destination < inserts)
            {
                slot = (destination - sources) / ModuleCatalogue.MovableSourceCells;
                cell = (destination - sources) % ModuleCatalogue.MovableSourceCells;
                return true;
            }
            return false;
        }

        /// <summary>The destination of a cell of a note's slot; the first of a slot for its cell 0.</summary>
        public static int DestinationOf(int slot, int cell) =>
            slot < FirstInsert ? (int)SemiModularDestination.ACell1 + slot * ModuleCatalogue.MovableSourceCells + cell
            : slot < FirstOutputSlot ? (int)SemiModularDestination.A1Cell1 + (slot - FirstInsert) * ModuleCatalogue.MovableInsertCells + cell
            : VoiceDestinations + (slot - FirstOutputSlot) * PerOutput + cell;

        /// <summary>Whether a destination is a stage factor, and which.</summary>
        public static bool IsStageFactor(int destination, out StageFactor factor)
        {
            int k = destination - (int)SemiModularDestination.Attack;
            factor = (StageFactor)k;
            return k >= 0 && k <= (int)StageFactor.Peak;
        }

        /// <summary>
        /// How a destination moves while its slot holds <paramref name="module"/>: what a whole
        /// amount of a route is in its real unit (24 semitones, 4 octaves of a modulator's rate, 6 of
        /// a stage's time; of a cell the whole range, or 8 octaves where it moves by octaves), the
        /// parameter it starts from (-1 for none), and the range of that. A unit of 0 is a
        /// destination that does not move: a cell that holds a choice, or that the module lacks.
        /// </summary>
        public static DestinationSpec Destination(int destination, ModuleType module)
        {
            var s = new DestinationSpec { parameter = -1, min = -1f, max = 1f, unit = 1f, limit = 1f };
            if (CellOf(destination, out int slot, out int cell))
            {
                bool mix = slot >= FirstOutputSlot && cell == PerOutput - 1;
                s.parameter = mix ? Of(slot, Mix) : Cell(slot, cell);
                ParamSpec p = Spec(s.parameter, module);
                s.min = p.min;
                s.max = p.max;
                s.octaves = !mix && ModuleCatalogue.MovesByOctaves(p);
                bool moves = p.smoothingSeconds > 0f && p.max > p.min;
                s.unit = !moves ? 0f : s.octaves ? ModuleCatalogue.OctavesOfARoute : p.max - p.min;
                s.limit = !moves ? 0f : s.octaves ? 10f : p.max - p.min;
                return s;
            }
            if (IsStageFactor(destination, out StageFactor f))
            {
                s.limit = StageFactors.OffsetLimit(f);
                s.unit = StageFactors.IsTime(f) ? Dsp.BreakpointEnvelope.MaxTimeOctaves : 1f;
                s.min = -s.limit;
                s.max = s.limit;
                return s;
            }
            var d = (SemiModularDestination)destination;
            switch (d)
            {
                case SemiModularDestination.None: return new DestinationSpec { parameter = -1 };
                case SemiModularDestination.Pitch:
                    s.unit = 24f;
                    s.limit = 96f;
                    s.min = 0f;
                    s.max = WavetableModulation.MaxAbsolutePitch;
                    return s;
                case SemiModularDestination.Level:
                    s.min = 0f;
                    s.max = 2f;
                    return s;
                case SemiModularDestination.PitchA:
                case SemiModularDestination.PitchB:
                case SemiModularDestination.PitchC:
                    s.parameter = Of(d - SemiModularDestination.PitchA, Pitch);
                    s.unit = 24f;
                    s.limit = 48f;
                    s.min = -96f;
                    s.max = 96f;
                    return s;
                case SemiModularDestination.LevelA:
                case SemiModularDestination.LevelB:
                case SemiModularDestination.LevelC:
                    s.parameter = LevelA + (d - SemiModularDestination.LevelA);
                    s.min = 0f;
                    return s;
                case SemiModularDestination.PanA:
                case SemiModularDestination.PanB:
                case SemiModularDestination.PanC:
                    s.parameter = PanA + (d - SemiModularDestination.PanA);
                    s.limit = 2f;
                    return s;
                case SemiModularDestination.CrossB:
                case SemiModularDestination.CrossC:
                    s.parameter = Of(1 + (d - SemiModularDestination.CrossB), CrossAmount);
                    s.min = 0f;
                    return s;
                default:
                    ParamSpec rate = WavetableParameters.Spec(WavetableParam.Modulator1Rate);
                    s.parameter = Modulator(d - SemiModularDestination.Modulator1Rate) + 2;
                    s.octaves = true;
                    s.unit = 4f;
                    s.limit = 8f;
                    s.min = rate.min;
                    s.max = rate.max;
                    return s;
            }
        }

        /// <summary>A source as a route's scale: a macro below 0 closes the route (Virtual Instrument phase 4, D7).</summary>
        public static float AsScale(int source, float value) =>
            source >= (int)SemiModularSource.Macro1 && source <= (int)SemiModularSource.Macro8 ? VoiceMacros.AsScale(value) : value;

        /// <summary>Whether a source is the same for every note, whatever is set; a free modulator is too, when it is free.</summary>
        public static bool IsShared(int source) => source >= (int)SemiModularSource.ModWheel && source <= (int)SemiModularSource.Macro8;
    }

    /// <summary>How a destination moves: see <see cref="SemiModularParameters.Destination"/>.</summary>
    public struct DestinationSpec
    {
        /// <summary>What it starts from without a value of the note's own; -1 for the note's pitch, its level and the stage factors.</summary>
        public int parameter;
        /// <summary>The value itself stays within these.</summary>
        public float min, max;
        /// <summary>A whole route's amount, and the most a note's offset can be, either way: in octaves, or in the value's own unit.</summary>
        public float unit, limit;
        public bool octaves;

        /// <summary>A value moved by <paramref name="amount"/>, in its range.</summary>
        public float Moved(float value, float amount) =>
            unit == 0f || amount == 0f ? value : math.clamp(octaves ? value * math.exp2(amount) : value + amount, min, max);
    }
}
