// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M9). The filters are the primitives of Dsp.
// The loop filter's four one-poles with a sample of delay in their loop are tuned by solving the
// loop's phase for half a cycle, derived here.

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>What the inserts that have a frequency share.</summary>
    static class InsertTuning
    {
        /// <summary>The note at which a frequency that follows the note is what its cell says: middle C.</summary>
        public const float ReferenceHz = 261.6256f;
        /// <summary>The resonance of the state variable filters, from flat to a Q of 25, as in the instruments.</summary>
        public const float MinQ = 0.70710678f, QOctaves = 5.1438562f;

        /// <summary>A frequency moved with the note by <paramref name="follow"/>, 0 to 1. With no note, as after the notes are summed, it stays.</summary>
        public static float Follow(in ModuleContext c, float hz, float follow) =>
            follow <= 0f || c.hz <= 0f ? hz : hz * math.exp2(follow * math.log2(c.hz / ReferenceHz));

        public static float Q(float resonance) => MinQ * math.exp2(resonance * QOctaves);
        public static float Decibels(float db) => math.exp2(db * (1f / 6.0206f));
    }

    /// <summary>The responses of <see cref="FilterModule"/>. New ones are appended.</summary>
    enum FilterResponse { LowPass12, LowPass24, BandPass, HighPass12, HighPass24, Notch }

    /// <summary>The state variable filter. Cells: cutoff, resonance, key follow, response.</summary>
    unsafe struct FilterModule : IInsertModule
    {
        /// <summary>The first of the two stages of a 24 dB response, with the second's 1.3066 flat to the corner (Butterworth).</summary>
        const float FirstQ = 0.5411961f, SecondQ = 1.306563f / InsertTuning.MinQ;

        StateVariableFilter _a, _b;
        float4 _aFrom, _aTo, _bFrom, _bTo;

        public void Init(float* lines, float sampleRate)
        {
            _a.Init(sampleRate);
            _b.Init(sampleRate);
        }

        public void Reset()
        {
            _a.Reset();
            _b.Reset();
        }

        static bool IsSteep(FilterResponse r) => r == FilterResponse.LowPass24 || r == FilterResponse.HighPass24;

        public void Begin(in ModuleContext c)
        {
            float cutoff = InsertTuning.Follow(c, c.To(0), c.To(2)), q = InsertTuning.Q(c.To(1));
            _aFrom = _aTo;
            _bFrom = _bTo;
            if (IsSteep((FilterResponse)c.Choice(3)))
            {
                _b.SetCoefficients(cutoff, FirstQ);
                _bTo = _b.Coefficients;
                q *= SecondQ;
            }
            _a.SetCoefficients(cutoff, q);
            _aTo = _a.Coefficients;
            if (c.fresh)
            {
                _aFrom = _aTo;
                _bFrom = _bTo;
            }
        }

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            var response = (FilterResponse)c.Choice(3);
            float3 take = response == FilterResponse.BandPass ? new float3(0f, 1f, 0f)
                : response == FilterResponse.Notch ? new float3(1f, 0f, 1f)
                : response == FilterResponse.HighPass12 || response == FilterResponse.HighPass24 ? new float3(0f, 0f, 1f)
                : new float3(1f, 0f, 0f);
            if (IsSteep(response)) Run(ref _b, _bFrom, _bTo, take, x, step, n);
            Run(ref _a, _aFrom, _aTo, take, x, step, n);
        }

        static void Run(ref StateVariableFilter filter, float4 from, float4 to, float3 take, float* x, int step, int n)
        {
            StateVariableFilter f = filter;
            for (int s = 0; s < n; s++)
            {
                f.Coefficients = from + (to - from) * ((step + s + 1) * ModuleContext.InvBlock);
                f.Next(x[s] + 1e-18f, out float low, out float band, out float high);
                x[s] = take.x * low + take.y * band + take.z * high;
            }
            filter = f;
        }
    }

    /// <summary>The ladder, 24 dB an octave, which saturates. Cells: cutoff, resonance, drive, key follow.</summary>
    unsafe struct LadderModule : IInsertModule
    {
        /// <summary>What four saturating stages take from a full sound.</summary>
        const float MakeUp = 1.2f;

        LadderFilter _ladder;
        float4 _from, _to;
        float _driveFrom, _driveTo, _fillFrom, _fillTo;

        public void Init(float* lines, float sampleRate) => _ladder.Init(sampleRate);
        public void Reset() => _ladder.Reset();

        public void Begin(in ModuleContext c)
        {
            _ladder.SetCoefficients(InsertTuning.Follow(c, c.To(0), c.To(3)), c.To(1) * LadderFilter.MaxFeedback);
            _from = c.fresh ? _ladder.Coefficients : _to;
            _to = _ladder.Coefficients;
            float drive = InsertTuning.Decibels(c.To(2));
            _driveFrom = c.fresh ? drive : _driveTo;
            _driveTo = drive;
            // Its resonance takes the lows down by 1 + the feedback: half of that is given back, before the filter, so that its own whistle stays as it is.
            float fill = 1f + 0.5f * c.To(1) * LadderFilter.MaxFeedback;
            _fillFrom = c.fresh ? fill : _fillTo;
            _fillTo = fill;
        }

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            LadderFilter f = _ladder;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock, drive = _driveFrom + (_driveTo - _driveFrom) * ramp;
                f.Coefficients = _from + (_to - _from) * ramp;
                x[s] = f.Next(x[s] * (drive * (_fillFrom + (_fillTo - _fillFrom) * ramp)) + 1e-18f) * (MakeUp * math.rsqrt(drive));
            }
            _ladder = f;
        }
    }

    /// <summary>The state variable filter with a saturator in its loop. Cells: cutoff, resonance, drive, key follow, response.</summary>
    unsafe struct DriveModule : IInsertModule
    {
        DriveFilter _filter;
        float4 _from, _to;

        public void Init(float* lines, float sampleRate) => _filter.Init(sampleRate);
        public void Reset() => _filter.Reset();

        public void Begin(in ModuleContext c)
        {
            _filter.mode = (SvfMode)c.Choice(4);
            _filter.SetCoefficients(InsertTuning.Follow(c, c.To(0), c.To(3)), InsertTuning.Q(c.To(1)));
            _from = c.fresh ? _filter.Coefficients : _to;
            _to = _filter.Coefficients;
        }

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            DriveFilter f = _filter;
            // The drive in decibels is a straight line, so its gain is worked out at both ends and not at each sample.
            float from = InsertTuning.Decibels(c.from[2]), to = InsertTuning.Decibels(c.to[2]);
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                f.Coefficients = _from + (_to - _from) * ramp;
                f.SetDrive(from + (to - from) * ramp);
                x[s] = f.Next(x[s]);
            }
            _filter = f;
        }
    }

    /// <summary>A tuned delay that feeds itself. Cells: frequency, feedback, damping, key follow.</summary>
    unsafe struct CombModule : IInsertModule
    {
        CombFilter _comb;
        float _gainFrom, _gainTo;

        public static long LineFloats => CombFilter.BufferLength;

        public void Init(float* lines, float sampleRate) => _comb.Init(lines, sampleRate);
        public void Reset() => _comb.Reset();

        public void Begin(in ModuleContext c)
        {
            float feedback = c.To(1);
            _comb.SetBlock(InsertTuning.Follow(c, c.To(0), c.To(3)), feedback, c.To(2), c.fresh);
            // A tone on the comb's own peaks rises by 1 / (1 - k), noise by the root of 1 / (1 - k²): between the two.
            float gain = math.pow(1f - math.abs(feedback) * CombFilter.MaxFeedback, 0.75f);
            _gainFrom = c.fresh ? gain : _gainTo;
            _gainTo = gain;
        }

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            CombFilter f = _comb;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                x[s] = f.Next(x[s], ramp) * (_gainFrom + (_gainTo - _gainFrom) * ramp);
            }
            _comb = f;
        }
    }

    /// <summary>What the loop of <see cref="LoopFilterModule"/> holds. New ones are appended.</summary>
    enum LoopContent { Nothing, Shaper, Shift, RingModulation }

    /// <summary>
    /// Four one-pole stages, low-pass or all-pass, with something in the loop that feeds them. Cells:
    /// cutoff, feedback, amount, key follow, kind, content. The loop always ends in a saturator.
    /// </summary>
    unsafe struct LoopFilterModule : IInsertModule
    {
        const float MaxLoop = 0.98f;
        const float MostHz = 2000f;

        fixed float _state[4];
        float _last;
        HilbertPair _pair;
        Rotor _rotor;
        float3 _from, _to; // G of the stages, the loop's gain with its sign, the output's gain
        float _driveFrom, _driveTo;

        public void Init(float* lines, float sampleRate) => Reset();

        public void Reset()
        {
            for (int k = 0; k < 4; k++) _state[k] = 0f;
            _last = 0f;
            _pair.Reset();
            _rotor.Reset();
        }

        public void Begin(in ModuleContext c)
        {
            var content = (LoopContent)c.Choice(5);
            float hz = math.clamp(InsertTuning.Follow(c, c.To(0), c.To(3)), 20f, 0.4f * c.sampleRate);
            float w = 2f * math.PI * hz / c.sampleRate, feedback = MaxLoop * c.To(1), g, loop, gain;
            if (c.Choice(4) == 1)
            {
                g = math.tan(0.5f * w);
                loop = feedback;
                gain = math.sqrt(1f - feedback * feedback);
            }
            else if (content == LoopContent.Nothing || content == LoopContent.Shaper)
            {
                // The loop comes round after its stages and one sample: half a cycle at the cutoff when each
                // stage turns by a quarter of what the sample leaves. There each passes cos(turn).
                math.sincos(0.25f * (math.PI - w), out float sin, out float cos);
                g = math.tan(0.5f * w) * cos / sin;
                float k = feedback / (cos * cos * cos * cos);
                loop = -k;
                gain = 1f + 0.5f * k;
            }
            else
            {
                // What moves the frequency moves the phase through every angle: only a loop under 1 never grows.
                g = math.tan(0.5f * w);
                loop = feedback;
                gain = math.sqrt(1f - feedback * feedback);
            }
            _from = _to;
            _to = new float3(g / (1f + g), loop, gain);
            float amount = c.To(2), drive = content == LoopContent.Shaper ? InsertTuning.Decibels(24f * amount) : 1f;
            _driveFrom = c.fresh ? drive : _driveTo;
            _driveTo = drive;
            if (c.fresh) _from = _to;
            _rotor.Begin(MostHz * amount * amount * amount, c.sampleRate, EngineLimits.ControlBlockFrames);
        }

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            var content = (LoopContent)c.Choice(5);
            bool allPass = c.Choice(4) == 1;
            float last = _last;
            fixed (float* state = _state)
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    float3 v = _from + (_to - _from) * ramp;
                    float back = last, drive = 1f;
                    if (content == LoopContent.Shift)
                    {
                        _pair.Next(back, out float cosine, out float sine);
                        float2 turn = _rotor.Next();
                        back = cosine * turn.x - sine * turn.y;
                    }
                    else if (content == LoopContent.RingModulation) back *= _rotor.Next().x;
                    else drive = _driveFrom + (_driveTo - _driveFrom) * ramp;
                    // Its slope at 0 is 1 whatever the drive: a driven loop is denser and quieter, and never grows.
                    float u = x[s] + 1e-18f + v.y * LadderFilter.Tanh(drive * back) / drive;
                    for (int k = 0; k < 4; k++)
                    {
                        float t = (u - state[k]) * v.x, low = t + state[k];
                        state[k] = low + t;
                        u = allPass ? 2f * low - u : low;
                    }
                    last = u;
                    x[s] = u * v.z;
                }
            _last = last;
        }
    }

    /// <summary>The stages of <see cref="PhaserModule"/>, for one channel. Cells: as its first five.</summary>
    unsafe struct InsertPhaserModule : IInsertModule
    {
        fixed float _state[PhaserModule.MaxStages];
        double _phase;
        float _from, _to;
        int _stages;

        public void Init(float* lines, float sampleRate) => Reset();

        public void Reset()
        {
            for (int i = 0; i < PhaserModule.MaxStages; i++) _state[i] = 0f;
            _phase = 0;
        }

        public void Begin(in ModuleContext c)
        {
            _stages = 2 * (c.Choice(4) + 1);
            _phase += c.To(3) * EngineLimits.ControlBlockFrames / c.sampleRate;
            _phase -= math.floor(_phase);
            float g = PhaserModule.Coefficient(c, (float)_phase);
            _from = c.fresh ? g : _to;
            _to = g;
        }

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            fixed (float* state = _state)
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock, feedback = c.At(1, ramp);
                    x[s] = math.sqrt(1f - feedback * feedback) * PhaserModule.Next(state, _stages, x[s] + 1e-18f, _from + (_to - _from) * ramp, feedback);
                }
        }
    }
}
