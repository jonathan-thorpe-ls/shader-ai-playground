// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.1 and D5, M2).

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// What the audio thread knows of every module: the ranges of its cells, the memory it needs,
    /// and its code, each behind a switch over <see cref="ModuleType"/> that is taken once per block
    /// (phase 8, D5: Burst inlines a case, and cannot inline a function pointer). What a panel shows
    /// of a module is in <see cref="ModuleInfo"/>.
    /// </summary>
    public static unsafe partial class ModuleCatalogue
    {
        /// <summary>The last effect: a slot's type is a number from <see cref="ModuleType.Off"/> to it.</summary>
        public const ModuleType LastEffect = ModuleType.GrainDelay;
        public const int EffectCount = (int)LastEffect;

        // The smoothing of a cell: a level, a time, a gain or a frequency, as in the instruments; 0 for a choice.
        const float Level = 0.01f, Time = 0.05f, Gain = 0.02f;

        /// <summary>The range, default and smoothing of a cell; a range of 0 to 0 for one the module does not use.</summary>
        public static ParamSpec Cell(ModuleType type, int cell)
        {
            switch (type)
            {
                case ModuleType.Chorus:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0.05f, 5f, 0.8f, Level);
                        case 1: return new ParamSpec(0f, 1f, 0.5f, Level);
                    }
                    break;
                case ModuleType.Delay:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0.01f, 2f, 0.35f, Time);
                        case 1: return new ParamSpec(0f, 0.95f, 0.35f, Level);
                    }
                    break;
                case ModuleType.Reverb:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0.2f, 10f, 2f, Time);
                        case 1: return new ParamSpec(0f, 1f, 0.3f, Level);
                    }
                    break;
                case ModuleType.Equaliser:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(-18f, 18f, 0f, Gain);
                        case 1: return new ParamSpec(100f, 10000f, 1000f, Gain);
                        case 2: return new ParamSpec(-18f, 18f, 0f, Gain);
                        case 3: return new ParamSpec(-18f, 18f, 0f, Gain);
                    }
                    break;
                case ModuleType.Compressor:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(-60f, 0f, -18f, Gain);
                        case 1: return new ParamSpec(1f, 20f, 4f, Gain);
                        case 2: return new ParamSpec(0f, 24f, 0f, Gain);
                        case 3: return new ParamSpec(0.0001f, 0.2f, 0.01f, Gain);
                        case 4: return new ParamSpec(0.01f, 2f, 0.15f, Gain);
                        case 5: return new ParamSpec(0f, 24f, 6f, Gain);
                    }
                    break;
                case ModuleType.Plate:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0.2f, 30f, 3f, Time);
                        case 1: return new ParamSpec(0f, 1f, 0.3f, Level);
                        case 2: return new ParamSpec(0.5f, 1.5f, 1f, 0.2f);
                        case 3: return new ParamSpec(0f, 0.25f, 0.01f, Time);
                        case 4: return new ParamSpec(0f, 1f, 1f, Level);
                        case 5: return new ParamSpec(200f, 20000f, 10000f, Gain);
                        case 6: return new ParamSpec(0f, 1f, 0.3f, Gain);
                    }
                    break;
                case ModuleType.Phaser:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(100f, 8000f, 800f, Gain);
                        case 1: return new ParamSpec(-0.95f, 0.95f, 0.3f, Level);
                        case 2: return new ParamSpec(0f, 1f, 0.5f, Gain);
                        case 3: return new ParamSpec(0.01f, 10f, 0.3f, Gain);
                        case 4: return new ParamSpec(0f, 5f, 1f, 0f);
                        case 5: return new ParamSpec(0f, 1f, 0.5f, Gain);
                    }
                    break;
                case ModuleType.Flanger:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0.0001f, 0.01f, 0.002f, Time);
                        case 1: return new ParamSpec(-0.95f, 0.95f, 0.5f, Level);
                        case 2: return new ParamSpec(0f, 1f, 0.6f, Time);
                        case 3: return new ParamSpec(0.01f, 10f, 0.25f, Gain);
                        case 4: return new ParamSpec(0f, 1f, 0.5f, Time);
                    }
                    break;
                case ModuleType.Echoes:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(0.02f, 2f, 0.375f, Time);
                        case 1: return new ParamSpec(0f, 0.95f, 0.4f, Level);
                        case 2: return new ParamSpec(0f, 1f, 0.5f, Time);
                        case 3: return new ParamSpec(20f, 2000f, 120f, Gain);
                        case 4: return new ParamSpec(500f, 20000f, 6000f, Gain);
                        case 5: return new ParamSpec(0f, 1f, 0.8f, Level);
                        case 6: return new ParamSpec(0f, 1f, 0.1f, Time);
                        case 7: return new ParamSpec(0f, 1f, 0f, 0f);
                    }
                    break;
                case ModuleType.CombBank:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(24f, 84f, 48f, Time);
                        case 1: return new ParamSpec(0f, 1f, 0.85f, Level);
                        case 2: return new ParamSpec(0f, 50f, 6f, Time);
                        case 3: return new ParamSpec(500f, 16000f, 6000f, Gain);
                        case 4: return new ParamSpec(0f, 5f, 2f, 0f);
                        case 5: return new ParamSpec(0f, 1f, 0.8f, Level);
                    }
                    break;
                case ModuleType.Tube:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(20f, 2000f, 110f, Time);
                        case 1: return new ParamSpec(0f, 1f, 0.9f, Level);
                        case 2: return new ParamSpec(200f, 16000f, 5000f, Gain);
                        // Not to the very ends, where nothing moves and nothing would be heard.
                        case 3: return new ParamSpec(0.02f, 0.98f, 0.2f, Time);
                        case 4: return new ParamSpec(0.02f, 0.98f, 0.15f, Time);
                        case 5: return new ParamSpec(0.02f, 0.98f, 0.4f, Time);
                        case 6: return new ParamSpec(0f, 1f, 0f, 0f);
                    }
                    break;
                case ModuleType.Bodies:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(40f, 2000f, 180f, Time);
                        case 1: return new ParamSpec(0.05f, 8f, 1f, Time);
                        case 2: return new ParamSpec(0f, 1f, 0.5f, Gain);
                        case 3: return new ParamSpec(0f, 2f, 1f, 0f);
                        case 4: return new ParamSpec(0f, 1f, 0.3f, Time);
                        case 5: return new ParamSpec(0f, 1f, 0f, Gain);
                    }
                    break;
                case ModuleType.GrainDelay:
                    switch (cell)
                    {
                        case 0: return new ParamSpec(1f, 60f, 14f, Gain);
                        case 1: return new ParamSpec(0.02f, 0.5f, 0.15f, Gain);
                        case 2: return new ParamSpec(-24f, 24f, 0f, Gain);
                        case 3: return new ParamSpec(0f, 0.95f, 0.3f, Level);
                        case 4: return new ParamSpec(0.02f, 1.5f, 0.3f, Gain);
                        case 5: return new ParamSpec(0f, 1f, 0.3f, Gain);
                        case 6: return new ParamSpec(500f, 16000f, 6000f, Gain);
                        case 7: return new ParamSpec(0f, 1f, 0.8f, Gain);
                    }
                    break;
            }
            return IsSource(type) ? SourceCell(type, cell) : IsInsert(type) ? InsertCell(type, cell) : new ParamSpec(0f, 0f, 0f, 0f);
        }

        /// <summary>The mix a module starts with when it is put in a slot: whole for one that shapes the sound, part of one for one that adds to it.</summary>
        public static float DefaultMix(ModuleType type)
        {
            switch (type)
            {
                case ModuleType.Chorus: return 0.5f;
                case ModuleType.Delay: return 0.3f;
                case ModuleType.Reverb: return 0.25f;
                case ModuleType.Plate: return 0.3f;
                case ModuleType.Phaser:
                case ModuleType.Flanger: return 0.5f;
                case ModuleType.Echoes: return 0.35f;
                case ModuleType.CombBank:
                case ModuleType.Tube:
                case ModuleType.Bodies:
                case ModuleType.GrainDelay: return 0.5f;
                default: return IsInsert(type) ? InsertMix(type) : 1f;
            }
        }

        public static int StateBytes(ModuleType type)
        {
            switch (type)
            {
                case ModuleType.Chorus: return sizeof(ChorusModule);
                case ModuleType.Delay: return sizeof(DelayModule);
                case ModuleType.Reverb: return sizeof(ReverbModule);
                case ModuleType.Equaliser: return sizeof(EqualiserModule);
                case ModuleType.Compressor: return sizeof(CompressorModule);
                case ModuleType.Plate: return sizeof(PlateModule);
                case ModuleType.Phaser: return sizeof(PhaserModule);
                case ModuleType.Flanger: return sizeof(FlangerModule);
                case ModuleType.Echoes: return sizeof(EchoesModule);
                case ModuleType.CombBank: return sizeof(CombBankModule);
                case ModuleType.Tube: return sizeof(TubeModule);
                case ModuleType.Bodies: return sizeof(BodiesModule);
                case ModuleType.GrainDelay: return sizeof(GrainDelayModule);
                default: return 0;
            }
        }

        public static long LineFloats(ModuleType type, float sampleRate)
        {
            switch (type)
            {
                case ModuleType.Chorus: return ChorusModule.LineFloats(sampleRate);
                case ModuleType.Delay: return DelayModule.LineFloats(sampleRate);
                case ModuleType.Reverb: return ReverbModule.LineFloats(sampleRate);
                case ModuleType.Plate: return PlateModule.LineFloats(sampleRate);
                case ModuleType.Flanger: return FlangerModule.LineFloats(sampleRate);
                case ModuleType.Echoes: return EchoesModule.LineFloats(sampleRate);
                case ModuleType.CombBank: return CombBankModule.LineFloats(sampleRate);
                case ModuleType.Tube: return TubeModule.LineFloats(sampleRate);
                case ModuleType.Bodies: return BodiesModule.LineFloats(sampleRate);
                case ModuleType.GrainDelay: return GrainDelayModule.LineFloats(sampleRate);
                default: return 0;
            }
        }

        /// <summary>State enough for any effect: what a slot allocates, so that changing its module allocates nothing.</summary>
        public static int LargestState()
        {
            int most = 0;
            for (int t = 1; t <= EffectCount; t++) most = math.max(most, StateBytes((ModuleType)t));
            return most;
        }

        public static long LongestLines(float sampleRate)
        {
            long most = 0;
            for (int t = 1; t <= EffectCount; t++) most = math.max(most, LineFloats((ModuleType)t, sampleRate));
            return most;
        }

        internal static void Init(ModuleType type, void* state, float* lines, float sampleRate)
        {
            switch (type)
            {
                case ModuleType.Chorus: ((ChorusModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Delay: ((DelayModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Reverb: ((ReverbModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Equaliser: ((EqualiserModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Compressor: ((CompressorModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Plate: ((PlateModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Phaser: ((PhaserModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Flanger: ((FlangerModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Echoes: ((EchoesModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.CombBank: ((CombBankModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Tube: ((TubeModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.Bodies: ((BodiesModule*)state)->Init(lines, sampleRate); break;
                case ModuleType.GrainDelay: ((GrainDelayModule*)state)->Init(lines, sampleRate); break;
            }
        }

        internal static void Reset(ModuleType type, void* state)
        {
            switch (type)
            {
                case ModuleType.Chorus: ((ChorusModule*)state)->Reset(); break;
                case ModuleType.Delay: ((DelayModule*)state)->Reset(); break;
                case ModuleType.Reverb: ((ReverbModule*)state)->Reset(); break;
                case ModuleType.Equaliser: ((EqualiserModule*)state)->Reset(); break;
                case ModuleType.Compressor: ((CompressorModule*)state)->Reset(); break;
                case ModuleType.Plate: ((PlateModule*)state)->Reset(); break;
                case ModuleType.Phaser: ((PhaserModule*)state)->Reset(); break;
                case ModuleType.Flanger: ((FlangerModule*)state)->Reset(); break;
                case ModuleType.Echoes: ((EchoesModule*)state)->Reset(); break;
                case ModuleType.CombBank: ((CombBankModule*)state)->Reset(); break;
                case ModuleType.Tube: ((TubeModule*)state)->Reset(); break;
                case ModuleType.Bodies: ((BodiesModule*)state)->Reset(); break;
                case ModuleType.GrainDelay: ((GrainDelayModule*)state)->Reset(); break;
            }
        }

        internal static void Begin(ModuleType type, void* state, in ModuleContext c)
        {
            switch (type)
            {
                case ModuleType.Chorus: ((ChorusModule*)state)->Begin(c); break;
                case ModuleType.Delay: ((DelayModule*)state)->Begin(c); break;
                case ModuleType.Reverb: ((ReverbModule*)state)->Begin(c); break;
                case ModuleType.Equaliser: ((EqualiserModule*)state)->Begin(c); break;
                case ModuleType.Compressor: ((CompressorModule*)state)->Begin(c); break;
                case ModuleType.Plate: ((PlateModule*)state)->Begin(c); break;
                case ModuleType.Phaser: ((PhaserModule*)state)->Begin(c); break;
                case ModuleType.Flanger: ((FlangerModule*)state)->Begin(c); break;
                case ModuleType.Echoes: ((EchoesModule*)state)->Begin(c); break;
                case ModuleType.CombBank: ((CombBankModule*)state)->Begin(c); break;
                case ModuleType.Tube: ((TubeModule*)state)->Begin(c); break;
                case ModuleType.Bodies: ((BodiesModule*)state)->Begin(c); break;
                case ModuleType.GrainDelay: ((GrainDelayModule*)state)->Begin(c); break;
            }
        }

        internal static void Process(ModuleType type, void* state, in ModuleContext c, float* left, float* right, int step, int n)
        {
            switch (type)
            {
                case ModuleType.Chorus: ((ChorusModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Delay: ((DelayModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Reverb: ((ReverbModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Equaliser: ((EqualiserModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Compressor: ((CompressorModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Plate: ((PlateModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Phaser: ((PhaserModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Flanger: ((FlangerModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Echoes: ((EchoesModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.CombBank: ((CombBankModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Tube: ((TubeModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.Bodies: ((BodiesModule*)state)->Process(c, left, right, step, n); break;
                case ModuleType.GrainDelay: ((GrainDelayModule*)state)->Process(c, left, right, step, n); break;
            }
        }
    }
}
