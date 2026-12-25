// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M9).

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>The inserts: their cells, their memory and their code.</summary>
    public static unsafe partial class ModuleCatalogue
    {
        public const ModuleType FirstInsert = ModuleType.Filter;
        public const ModuleType LastInsert = ModuleType.InsertPhaser;
        public const int InsertCount = LastInsert - FirstInsert + 1;
        /// <summary>The first cells of an insert, which a route or a script can move.</summary>
        public const int MovableInsertCells = 3;

        public static bool IsInsert(ModuleType type) => type >= FirstInsert && type <= LastInsert;

        /// <summary>An insert by its place in a list that starts with <see cref="ModuleType.Off"/>.</summary>
        public static ModuleType InsertAt(int index) => index <= 0 || index > InsertCount ? ModuleType.Off : FirstInsert + (index - 1);
        public static int InsertIndex(ModuleType type) => IsInsert(type) ? type - FirstInsert + 1 : 0;

        /// <summary>Whether an insert delays its sound, and so mixes in its own dry part, as late: its slot leaves the mix to it.</summary>
        public static bool MixesItself(ModuleType type) => type == ModuleType.FreqShift || type == ModuleType.Shaper || type == ModuleType.TableShaper;

        static ParamSpec Cutoff(float value) => new ParamSpec(20f, 20000f, value, Gain);
        static ParamSpec Share(float value) => new ParamSpec(0f, 1f, value, Level);
        static ParamSpec Choice(int count) => new ParamSpec(0f, count - 1, 0f, 0f);

        static ParamSpec InsertCell(ModuleType type, int cell)
        {
            switch (type)
            {
                case ModuleType.Filter:
                    switch (cell)
                    {
                        case 0: return Cutoff(2000f);
                        case 1: return Share(0.1f);
                        case 2: return Share(0f);
                        case 3: return Choice(6);
                    }
                    break;
                case ModuleType.Ladder:
                    switch (cell)
                    {
                        case 0: return Cutoff(2000f);
                        case 1: return Share(0.1f);
                        case 2: return new ParamSpec(0f, 24f, 0f, Level);
                        case 3: return Share(0f);
                    }
                    break;
                case ModuleType.Drive:
                    switch (cell)
                    {
                        case 0: return Cutoff(8000f);
                        case 1: return Share(0.1f);
                        case 2: return new ParamSpec(0f, 24f, 12f, Level);
                        case 3: return Share(0f);
                        case 4: return Choice(3);
                    }
                    break;
                case ModuleType.Comb:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(25f, 5000f, InsertTuning.ReferenceHz, Gain);
                        case 1: return new ParamSpec(-1f, 1f, 0.7f, Level);
                        case 2: return new ParamSpec(200f, 20000f, 8000f, Gain);
                        case 3: return Share(1f);
                    }
                    break;
                case ModuleType.LoopFilter:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(30f, 12000f, 800f, Gain);
                        case 1: return Share(0.6f);
                        case 2: return Share(0.3f);
                        case 3: return Share(0f);
                        case 4: return Choice(2);
                        case 5: return Choice(4);
                    }
                    break;
                case ModuleType.RingMod:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0.5f, 8000f, 392f, Gain);
                        case 1: return Share(1f);
                    }
                    break;
                case ModuleType.FreqShift:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(-2000f, 2000f, 20f, Gain);
                        case 1: return new ParamSpec(0f, 0.95f, 0f, Level);
                    }
                    break;
                case ModuleType.Shaper:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0f, 30f, 6f, Level);
                        case 1: return new ParamSpec(0.01f, 1f, 1f, Level);
                        case 2: return new ParamSpec(1f, 16f, 16f, Level);
                        case 3: return Choice(3);
                    }
                    break;
                case ModuleType.TableShaper:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0f, 24f, 0f, Level);
                        case 1: return Position;
                        case 2: return Share(0.5f);
                        case 3: return Table();
                    }
                    break;
                case ModuleType.InsertPhaser:
                    return cell < 5 ? Cell(ModuleType.Phaser, cell) : new ParamSpec(0f, 0f, 0f, 0f);
            }
            return new ParamSpec(0f, 0f, 0f, 0f);
        }

        static float InsertMix(ModuleType type) =>
            type == ModuleType.InsertPhaser || type == ModuleType.FreqShift || type == ModuleType.RingMod || type == ModuleType.Comb ? 0.5f : 1f;

        public static int InsertStateBytes(ModuleType type)
        {
            switch (type)
            {
                case ModuleType.Filter: return sizeof(FilterModule);
                case ModuleType.Ladder: return sizeof(LadderModule);
                case ModuleType.Drive: return sizeof(DriveModule);
                case ModuleType.Comb: return sizeof(CombModule);
                case ModuleType.LoopFilter: return sizeof(LoopFilterModule);
                case ModuleType.RingMod: return sizeof(RingModModule);
                case ModuleType.FreqShift: return sizeof(FreqShiftModule);
                case ModuleType.Shaper: return sizeof(ShaperModule);
                case ModuleType.TableShaper: return sizeof(TableShaperModule);
                case ModuleType.InsertPhaser: return sizeof(InsertPhaserModule);
                default: return 0;
            }
        }

        public static long InsertLineFloats(ModuleType type) => type == ModuleType.Comb ? CombModule.LineFloats : 0;

        public static int LargestInsertState()
        {
            int most = 0;
            for (int t = (int)FirstInsert; t <= (int)LastInsert; t++) most = math.max(most, InsertStateBytes((ModuleType)t));
            return most;
        }

        public static long LongestInsertLines()
        {
            long most = 0;
            for (int t = (int)FirstInsert; t <= (int)LastInsert; t++) most = math.max(most, InsertLineFloats((ModuleType)t));
            return most;
        }

        internal static void InitInsert(ModuleType type, void* state, float* lines, float sampleRate)
        {
            switch (type)
            {
                case ModuleType.Filter: ((FilterModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Ladder: ((LadderModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Drive: ((DriveModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Comb: ((CombModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.LoopFilter: ((LoopFilterModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.RingMod: ((RingModModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.FreqShift: ((FreqShiftModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Shaper: ((ShaperModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.TableShaper: ((TableShaperModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.InsertPhaser: ((InsertPhaserModule*)state)->Init(lines, sampleRate); break;
            }
        }

        internal static void ResetInsert(ModuleType type, void* state)
        {
            switch (type)
            {
                case ModuleType.Filter: ((FilterModule*)state)->Reset(); break;
                case ModuleType.Ladder: ((LadderModule*)state)->Reset(); break;
                case ModuleType.Drive: ((DriveModule*)state)->Reset(); break;
                case ModuleType.Comb: ((CombModule*)state)->Reset(); break;
                case ModuleType.LoopFilter: ((LoopFilterModule*)state)->Reset(); break;
                case ModuleType.RingMod: ((RingModModule*)state)->Reset(); break;
                case ModuleType.FreqShift: ((FreqShiftModule*)state)->Reset(); break;
                case ModuleType.Shaper: ((ShaperModule*)state)->Reset(); break;
                case ModuleType.TableShaper: ((TableShaperModule*)state)->Reset(); break;
                case ModuleType.InsertPhaser: ((InsertPhaserModule*)state)->Reset(); break;
            }
        }

        internal static void BeginInsert(ModuleType type, void* state, in ModuleContext c)
        {
            switch (type)
            {
                case ModuleType.Filter: ((FilterModule*)state)->Begin(c); break;
                case ModuleType.Ladder: ((LadderModule*)state)->Begin(c); break;
                case ModuleType.Drive: ((DriveModule*)state)->Begin(c); break;
                case ModuleType.Comb: ((CombModule*)state)->Begin(c); break;
                case ModuleType.LoopFilter: ((LoopFilterModule*)state)->Begin(c); break;
                case ModuleType.RingMod: ((RingModModule*)state)->Begin(c); break;
                case ModuleType.FreqShift: ((FreqShiftModule*)state)->Begin(c); break;
                case ModuleType.Shaper: ((ShaperModule*)state)->Begin(c); break;
                case ModuleType.TableShaper: ((TableShaperModule*)state)->Begin(c); break;
                case ModuleType.InsertPhaser: ((InsertPhaserModule*)state)->Begin(c); break;
            }
        }

        /// <summary><paramref name="n"/> frames of an insert, in place.</summary>
        internal static void ProcessInsert(ModuleType type, void* state, in ModuleContext c, float* x, int step, int n)
        {
            switch (type)
            {
                case ModuleType.Filter: ((FilterModule*)state)->Process(c, x, step, n); break;
                case ModuleType.Ladder: ((LadderModule*)state)->Process(c, x, step, n); break;
                case ModuleType.Drive: ((DriveModule*)state)->Process(c, x, step, n); break;
                case ModuleType.Comb: ((CombModule*)state)->Process(c, x, step, n); break;
                case ModuleType.LoopFilter: ((LoopFilterModule*)state)->Process(c, x, step, n); break;
                case ModuleType.RingMod: ((RingModModule*)state)->Process(c, x, step, n); break;
                case ModuleType.FreqShift: ((FreqShiftModule*)state)->Process(c, x, step, n); break;
                case ModuleType.Shaper: ((ShaperModule*)state)->Process(c, x, step, n); break;
                case ModuleType.TableShaper: ((TableShaperModule*)state)->Process(c, x, step, n); break;
                case ModuleType.InsertPhaser: ((InsertPhaserModule*)state)->Process(c, x, step, n); break;
            }
        }
    }
}
