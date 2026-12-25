// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M8). A grain restarted at each period of the
// note is the formant wave function of X. Rodet, "Time-Domain Formant-Wave-Function Synthesis" (1984);
// here the grain holds a cycle of a table where that one holds a sine.

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Overlapping windowed grains of a table, one started at each period of the note and read at a
    /// frequency of their own: the note gives the pitch, the grains a formant that stays where it is.
    /// Cells: formant, position, overlap, scatter, table, formant's reference.
    /// </summary>
    unsafe struct CycleGrainsModule : ISourceModule
    {
        /// <summary>More than the most that overlap, for a note whose pitch rises while long grains sound.</summary>
        const int Grains = 12;
        /// <summary>The note at which a formant that follows the note is where its cell says: middle C.</summary>
        const float ReferenceHz = 261.6256f;
        /// <summary>The mean square of <see cref="Window"/>.</summary>
        const float WindowPower = 0.4063f;
        const float MinGrain = 16f;

        struct Grain
        {
            public WavetableOscillator osc;
            /// <summary>Samples since its start, one over its length, its gain and its own transposition.</summary>
            public float age, inverse, gain, factor;
            public bool on;
        }

        Grain* _grains;
        double _phase;
        float _sampleRate, _incFrom, _incTo, _formant, _position, _overlap, _scatter, _audible, _extra;
        WavetableDescriptor _table;
        Random _random;
        bool _first;

        public static long LineFloats => (long)Grains * sizeof(Grain) / sizeof(float) + 4;

        public void Init(float* lines, float sampleRate)
        {
            _grains = (Grain*)lines;
            _sampleRate = sampleRate;
            for (int g = 0; g < Grains; g++)
            {
                _grains[g] = default;
                _grains[g].osc.Init(sampleRate);
            }
            Reset(0);
        }

        public void Reset(uint seed)
        {
            for (int g = 0; g < Grains; g++) _grains[g].on = false;
            _random = Random.CreateFromIndex(seed);
            _phase = 0;
            _first = true;
        }

        public void Begin(in ModuleContext c)
        {
            int table = c.Choice(4);
            _table = c.tables != null && (uint)table < (uint)c.tableCount ? c.tables[table] : default;
            _formant = c.Choice(5) == 0 ? c.To(0) : c.To(0) * c.hz / ReferenceHz;
            _position = c.To(1);
            _overlap = c.To(2);
            _scatter = c.To(3);
            _audible = TableVoices.Audible(_formant, _sampleRate);
            _extra = TableVoices.CrossLevels(c, _formant, _grains[0].osc.LimitHz);
            _incFrom = c.fresh ? c.hz / _sampleRate : _incTo;
            _incTo = c.hz / _sampleRate;
            for (int g = 0; g < Grains; g++)
                if (_grains[g].on) Read(ref _grains[g], false);
        }

        void Read(ref Grain grain, bool jump)
        {
            grain.osc.SetTable(_table);
            grain.osc.SetBlock(_formant * grain.factor, _position, 0f, _extra, jump);
        }

        /// <summary>A grain whose start was <paramref name="late"/> samples ago.</summary>
        void Start(float late, float increment)
        {
            for (int g = 0; g < Grains; g++)
            {
                ref Grain grain = ref _grains[g];
                if (grain.on) continue;
                float transposed = _scatter > 0f ? math.exp2(0.5f * _scatter * _random.NextFloat(-1f, 1f)) : 1f;
                grain.factor = transposed;
                grain.inverse = 1f / math.max(MinGrain, _overlap / increment);
                grain.gain = _audible * math.rsqrt(WindowPower * _overlap);
                grain.age = late;
                grain.on = true;
                grain.osc.Reset(late * _formant * transposed / _sampleRate);
                Read(ref grain, true);
                return;
            }
        }

        /// <summary>16 u² (1 - u)²: 0 with no slope at both ends, 1 in the middle.</summary>
        static float Window(float u)
        {
            float w = 4f * u * (1f - u);
            return w * w;
        }

        public void Process(in ModuleContext c, float* mod, float* output, int step, int n)
        {
            for (int s = 0; s < n; s++) output[s] = 0f;
            float cross = c.modFrom, crossSlope = c.modTo - c.modFrom;
            // A piece ends where a grain starts: the others are run up to there, then it is among them.
            int done = 0;
            while (done < n)
            {
                int at = done;
                for (; at < n; at++)
                {
                    float increment = _incFrom + (_incTo - _incFrom) * (step + at + 1) * ModuleContext.InvBlock;
                    if (_first)
                    {
                        if (at > done) break;
                        _first = false;
                        Start(0f, increment);
                        continue;
                    }
                    double next = _phase + increment;
                    if (next >= 1.0)
                    {
                        if (at > done) break;
                        next -= math.floor(next);
                        Start((float)(next / increment), increment);
                    }
                    _phase = next;
                }
                Run(mod, output, step, done, at, cross, crossSlope);
                done = at;
            }
        }

        void Run(float* mod, float* output, int step, int from, int to, float cross, float crossSlope)
        {
            for (int g = 0; g < Grains; g++)
            {
                if (!_grains[g].on) continue;
                Grain grain = _grains[g];
                for (int s = from; s < to; s++)
                {
                    float u = grain.age * grain.inverse;
                    if (u >= 1f)
                    {
                        grain.on = false;
                        break;
                    }
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    output[s] += grain.osc.Next(ramp, mod != null ? mod[s] * (cross + crossSlope * ramp) : 0f) * Window(u) * grain.gain;
                    grain.age += 1f;
                }
                _grains[g] = grain;
            }
        }
    }
}
