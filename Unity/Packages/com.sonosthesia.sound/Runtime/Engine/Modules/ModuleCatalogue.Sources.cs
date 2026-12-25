// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M8).

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>The sources: their cells, their memory and their code.</summary>
    public static unsafe partial class ModuleCatalogue
    {
        public const ModuleType FirstSource = ModuleType.Wave;
        public const ModuleType LastSource = ModuleType.Grains;
        public const int SourceCount = LastSource - FirstSource + 1;
        /// <summary>The tables a source can choose from.</summary>
        public const int TableSlots = 16;
        /// <summary>The samples a source can choose from.</summary>
        public const int SampleSlots = 16;
        /// <summary>The first cells of a source, which a route or a script can move.</summary>
        public const int MovableSourceCells = 4;

        public static bool IsSource(ModuleType type) => type >= FirstSource && type <= LastSource;

        /// <summary>A source by its place in a list that starts with <see cref="ModuleType.Off"/>.</summary>
        public static ModuleType SourceAt(int index) => index <= 0 || index > SourceCount ? ModuleType.Off : FirstSource + (index - 1);
        public static int SourceIndex(ModuleType type) => IsSource(type) ? type - FirstSource + 1 : 0;

        static ParamSpec Table(int slot = 0) => new ParamSpec(0f, TableSlots - 1, slot, 0f);
        static ParamSpec Position => new ParamSpec(0f, 1f, 0f, Level);
        static ParamSpec Detune => new ParamSpec(0f, 50f, 12f, Gain);
        static ParamSpec Unison => new ParamSpec(0f, TableVoices.Max - 1, 0f, 0f);
        static ParamSpec Ratio(float value) => new ParamSpec(0.25f, 16f, value, Gain);

        /// <summary>
        /// Whether a module takes a new value of a cell that holds a choice by itself, with no step:
        /// a table is crossfaded by the oscillator that reads it. Any other choice fades the slot.
        /// </summary>
        public static bool TakesChoiceLive(ModuleType type, int cell)
        {
            switch (type)
            {
                case ModuleType.Wave:
                case ModuleType.Cascade:
                case ModuleType.CycleGrains: return cell == 4;
                case ModuleType.Double:
                case ModuleType.Fm:
                case ModuleType.Ring: return cell == 4 || cell == 5;
                default: return false;
            }
        }

        static ParamSpec SourceCell(ModuleType type, int cell)
        {
            switch (type)
            {
                case ModuleType.Wave:
                    switch (cell)
                    {
                        case 0: return Position;
                        case 1: return new ParamSpec(-1f, 1f, 0f, Level);
                        case 2: return Detune;
                        case 3: return Position;
                        case 4: return Table();
                        case 5: return new ParamSpec(0f, (float)Dsp.WarpMode.Spectrum, 0f, 0f);
                        case 6: return Unison;
                    }
                    break;
                case ModuleType.Double:
                    switch (cell)
                    {
                        case 0: return Position;
                        case 1: return Position;
                        case 2: return new ParamSpec(0f, 1f, 0.5f, Level);
                        case 3: return new ParamSpec(-24f, 24f, 0f, Level);
                        case 4: return Table();
                        case 5: return Table();
                        case 6: return Detune;
                        case 7: return Unison;
                    }
                    break;
                case ModuleType.Fm:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0f, 10f, 1f, Level);
                        case 1: return Ratio(1f);
                        case 2: return Position;
                        case 3: return Position;
                        case 4: return Table();
                        case 5: return Table();
                        case 6: return Detune;
                        case 7: return Unison;
                    }
                    break;
                case ModuleType.Ring:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0f, 1f, 1f, Level);
                        case 1: return Ratio(1.5f);
                        case 2: return Position;
                        case 3: return Position;
                        case 4: return Table();
                        case 5: return Table();
                        case 6: return Detune;
                        case 7: return Unison;
                    }
                    break;
                case ModuleType.Cascade:
                    switch (cell)
                    {
                        case 0: return Position;
                        case 1: return new ParamSpec(0f, 24f, 6f, Level);
                        case 2: return new ParamSpec(1f, CascadeModule.Copies, 4f, Level);
                        case 3: return new ParamSpec(0f, 1f, 0f, Level);
                        case 4: return Table();
                        case 5: return new ParamSpec(0f, 2f, 0f, 0f);
                    }
                    break;
                case ModuleType.CycleGrains:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(50f, 8000f, 700f, Gain);
                        case 1: return Position;
                        case 2: return new ParamSpec(2f, 8f, 2f, Gain);
                        case 3: return new ParamSpec(0f, 1f, 0f, Gain);
                        case 4: return Table();
                        case 5: return new ParamSpec(0f, 1f, 0f, 0f);
                    }
                    break;
                case ModuleType.Noise:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(-1f, 1f, 0f, Level);
                        case 1: return new ParamSpec(10f, 12000f, 1500f, Gain);
                        case 2: return new ParamSpec(0f, 1f, 0f, 0f);
                    }
                    break;
                case ModuleType.Sample:
                    switch (cell)
                    {
                        case 0: return Share(0f);
                        case 1: return Share(1f);
                        case 2: return Choice(SampleSlots);
                        case 3: return Choice(2);
                    }
                    break;
                case ModuleType.Grains:
                    switch (cell)
                    {
                        case 0: return Share(0f);
                        case 1: return new ParamSpec(-2f, 2f, 0f, Level);
                        case 2: return new ParamSpec(0.02f, 0.5f, 0.12f, Gain);
                        case 3: return Share(0.05f);
                        case 4: return new ParamSpec(1f, 8f, 4f, Gain);
                        case 5: return new ParamSpec(0f, 12f, 0f, Level);
                        case 6: return Choice(SampleSlots);
                        case 7: return Share(1f);
                    }
                    break;
            }
            return new ParamSpec(0f, 0f, 0f, 0f);
        }

        public static int SourceStateBytes(ModuleType type)
        {
            switch (type)
            {
                case ModuleType.Wave: return sizeof(WaveModule);
                case ModuleType.Double: return sizeof(DoubleModule);
                case ModuleType.Fm: return sizeof(FmModule);
                case ModuleType.Ring: return sizeof(RingModule);
                case ModuleType.Cascade: return sizeof(CascadeModule);
                case ModuleType.CycleGrains: return sizeof(CycleGrainsModule);
                case ModuleType.Noise: return sizeof(NoiseModule);
                case ModuleType.Sample: return sizeof(SampleModule);
                case ModuleType.Grains: return sizeof(GrainsModule);
                default: return 0;
            }
        }

        public static long SourceLineFloats(ModuleType type, float sampleRate)
        {
            switch (type)
            {
                case ModuleType.CycleGrains: return CycleGrainsModule.LineFloats;
                case ModuleType.Grains: return GrainsModule.LineFloats;
                default: return 0;
            }
        }

        public static int LargestSourceState()
        {
            int most = 0;
            for (int t = (int)FirstSource; t <= (int)LastSource; t++) most = math.max(most, SourceStateBytes((ModuleType)t));
            return most;
        }

        public static long LongestSourceLines(float sampleRate)
        {
            long most = 0;
            for (int t = (int)FirstSource; t <= (int)LastSource; t++) most = math.max(most, SourceLineFloats((ModuleType)t, sampleRate));
            return most;
        }

        internal static void InitSource(ModuleType type, void* state, float* lines, float sampleRate)
        {
            switch (type)
            {
                case ModuleType.Wave: ((WaveModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Double: ((DoubleModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Fm: ((FmModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Ring: ((RingModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Cascade: ((CascadeModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.CycleGrains: ((CycleGrainsModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Noise: ((NoiseModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Sample: ((SampleModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Grains: ((GrainsModule*)state)->Init(lines, sampleRate); break;
            }
        }

        internal static void ResetSource(ModuleType type, void* state, uint seed)
        {
            switch (type)
            {
                case ModuleType.Wave: ((WaveModule*)state)->Reset(seed); break;
                case ModuleType.Double: ((DoubleModule*)state)->Reset(seed); break;
                case ModuleType.Fm: ((FmModule*)state)->Reset(seed); break;
                case ModuleType.Ring: ((RingModule*)state)->Reset(seed); break;
                case ModuleType.Cascade: ((CascadeModule*)state)->Reset(seed); break;
                case ModuleType.CycleGrains: ((CycleGrainsModule*)state)->Reset(seed); break;
                case ModuleType.Noise: ((NoiseModule*)state)->Reset(seed); break;
                case ModuleType.Sample: ((SampleModule*)state)->Reset(seed); break;
                case ModuleType.Grains: ((GrainsModule*)state)->Reset(seed); break;
            }
        }

        internal static void BeginSource(ModuleType type, void* state, in ModuleContext c)
        {
            switch (type)
            {
                case ModuleType.Wave: ((WaveModule*)state)->Begin(c); break;
                case ModuleType.Double: ((DoubleModule*)state)->Begin(c); break;
                case ModuleType.Fm: ((FmModule*)state)->Begin(c); break;
                case ModuleType.Ring: ((RingModule*)state)->Begin(c); break;
                case ModuleType.Cascade: ((CascadeModule*)state)->Begin(c); break;
                case ModuleType.CycleGrains: ((CycleGrainsModule*)state)->Begin(c); break;
                case ModuleType.Noise: ((NoiseModule*)state)->Begin(c); break;
                case ModuleType.Sample: ((SampleModule*)state)->Begin(c); break;
                case ModuleType.Grains: ((GrainsModule*)state)->Begin(c); break;
            }
        }

        /// <summary><paramref name="n"/> frames of a source, written over <paramref name="output"/>.</summary>
        internal static void ProcessSource(ModuleType type, void* state, in ModuleContext c, float* mod, float* output, int step, int n)
        {
            switch (type)
            {
                case ModuleType.Wave: ((WaveModule*)state)->Process(c, mod, output, step, n); break;
                case ModuleType.Double: ((DoubleModule*)state)->Process(c, mod, output, step, n); break;
                case ModuleType.Fm: ((FmModule*)state)->Process(c, mod, output, step, n); break;
                case ModuleType.Ring: ((RingModule*)state)->Process(c, mod, output, step, n); break;
                case ModuleType.Cascade: ((CascadeModule*)state)->Process(c, mod, output, step, n); break;
                case ModuleType.CycleGrains: ((CycleGrainsModule*)state)->Process(c, mod, output, step, n); break;
                case ModuleType.Noise: ((NoiseModule*)state)->Process(c, mod, output, step, n); break;
                case ModuleType.Sample: ((SampleModule*)state)->Process(c, mod, output, step, n); break;
                case ModuleType.Grains: ((GrainsModule*)state)->Process(c, mod, output, step, n); break;
                default:
                    for (int s = 0; s < n; s++) output[s] = 0f;
                    break;
            }
        }
    }
}
