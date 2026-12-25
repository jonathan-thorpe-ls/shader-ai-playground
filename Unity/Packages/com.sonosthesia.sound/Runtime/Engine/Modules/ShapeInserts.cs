// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M9). The shift in frequency is the single
// sideband modulator of the textbooks, on HilbertPair. A table read as a curve is waveshaping:
// M. Le Brun, "Digital Waveshaping Synthesis", J. Audio Eng. Soc. 27 (4), 1979.

using System.Runtime.CompilerServices;
using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>The sound times a sine. Cells: frequency, key follow.</summary>
    unsafe struct RingModModule : IInsertModule
    {
        /// <summary>A product with a sine has half the power.</summary>
        const float Gain = 1.4142135f;

        Rotor _rotor;

        public void Init(float* lines, float sampleRate) => Reset();
        public void Reset() => _rotor.Reset();

        public void Begin(in ModuleContext c) =>
            _rotor.Begin(math.min(InsertTuning.Follow(c, c.To(0), c.To(1)), 0.25f * c.sampleRate), c.sampleRate, EngineLimits.ControlBlockFrames);

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            for (int s = 0; s < n; s++) x[s] *= Gain * _rotor.Next().y;
        }
    }

    /// <summary>Every frequency moved by as many hertz. Cells: shift, feedback. Mixes its own dry part.</summary>
    unsafe struct FreqShiftModule : IInsertModule
    {
        HilbertPair _pair;
        Rotor _rotor;
        float _last;

        public void Init(float* lines, float sampleRate) => Reset();

        public void Reset()
        {
            _pair.Reset();
            _rotor.Reset();
            _last = 0f;
        }

        public void Begin(in ModuleContext c) => _rotor.Begin(c.To(0), c.sampleRate, EngineLimits.ControlBlockFrames);

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            float last = _last;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock, feedback = c.At(1, ramp);
                _pair.Next(x[s] + feedback * last, out float cosine, out float sine);
                float2 turn = _rotor.Next();
                last = cosine * turn.x - sine * turn.y;
                x[s] = math.lerp(cosine, last, c.MixAt(ramp)) * math.sqrt(1f - feedback * feedback);
            }
            _last = last;
        }
    }

    /// <summary>
    /// Drive and fold at twice the rate, or a crush. Cells: drive, rate kept, bits, mode. Mixes its own
    /// dry part.
    /// </summary>
    unsafe struct ShaperModule : IInsertModule
    {
        Shaper _shaper;

        public void Init(float* lines, float sampleRate) => Reset();
        public void Reset() => _shaper.Reset();

        public void Begin(in ModuleContext c)
        {
            var mode = (ShaperMode)c.Choice(3);
            if (!c.fresh || mode == _shaper.mode) return;
            _shaper.mode = mode;
            _shaper.Reset();
        }

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            Shaper f = _shaper;
            if (f.mode == ShaperMode.Crush)
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    x[s] = math.lerp(x[s], f.Next(x[s], 1f, c.At(1, ramp), c.At(2, ramp)), c.MixAt(ramp));
                }
            else
            {
                float from = InsertTuning.Decibels(c.from[0]), to = InsertTuning.Decibels(c.to[0]);
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    x[s] = f.NextTwice(x[s], from + (to - from) * ramp, c.MixAt(ramp));
                }
            }
            _shaper = f;
        }
    }

    /// <summary>
    /// A table's frame as the curve the sound is bent by, at twice the rate: the louder the sound,
    /// the further it reads along the cycle. Cells: drive, position, detail, table. Mixes its own dry part.
    /// A sound that crosses a curve of h harmonics quickly makes tones h times as fast, so the curve
    /// is read from a smoother level the faster the sound moves, and <c>detail</c> is the most it may have.
    /// </summary>
    unsafe struct TableShaperModule : IInsertModule
    {
        /// <summary>The levels at no detail and at the whole of it: 4 harmonics and 64.</summary>
        const float Coarsest = 8f, Finest = 4f;
        const float LowCutHz = 5f;
        /// <summary>The most of a cycle the curve's highest harmonic may move from one sample of the doubled rate to the next.</summary>
        const float MostMovement = 0.35f;

        HalfBand _up, _down;
        float _dc, _dcStep;
        // The largest step along the cycle since the last control update, in samples of the table, and the level it allows.
        float _last, _fastest, _speed, _smoothest, _levelFrom, _levelTo;
        WavetableDescriptor _table;

        public void Init(float* lines, float sampleRate)
        {
            _dcStep = 2f * math.PI * LowCutHz / sampleRate;
            Reset();
        }

        public void Reset()
        {
            _up = _down = default;
            _dc = _last = _fastest = _speed = 0f;
            _smoothest = WavetableDescriptor.LevelCount - 1;
        }

        public void Begin(in ModuleContext c)
        {
            int table = c.Choice(3);
            _table = c.tables != null && (uint)table < (uint)c.tableCount ? c.tables[table] : default;
            // A sound that slows down gives the detail back over some fifty milliseconds.
            _speed = math.max(_fastest, 0.98f * _speed);
            _fastest = 0f;
            // Level L holds FrameSize / 2^(L + 1) harmonics.
            float needed = math.log2(math.max(1f, _speed) * (1f / (2f * MostMovement)));
            // A steady sound must keep one level: the level that followed each of its cycles would be a tone of its own.
            if (needed > _smoothest) _smoothest = needed;
            else if (needed < _smoothest - 0.5f) _smoothest -= 0.05f;
            float level = math.clamp(math.max(Coarsest + (Finest - Coarsest) * c.To(2), _smoothest), Finest, WavetableDescriptor.LevelCount - 1);
            _levelFrom = c.fresh ? WavetableDescriptor.LevelCount - 1 : _levelTo;
            _levelTo = level;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float2 Read(float* cycle, int2 i, float2 f)
        {
            const int m = WavetableDescriptor.FrameMask;
            float2 y0 = new float2(cycle[(i.x - 1) & m], cycle[(i.y - 1) & m]), y1 = new float2(cycle[i.x & m], cycle[i.y & m]);
            float2 y2 = new float2(cycle[(i.x + 1) & m], cycle[(i.y + 1) & m]), y3 = new float2(cycle[(i.x + 2) & m], cycle[(i.y + 2) & m]);
            float2 c1 = 0.5f * (y2 - y0), c2 = y0 - 2.5f * y1 + 2f * y2 - 0.5f * y3, c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
            return ((c3 * f + c2) * f + c1) * f + y1;
        }

        public void Process(in ModuleContext c, float* x, int step, int n)
        {
            float from = InsertTuning.Decibels(c.from[0]), to = InsertTuning.Decibels(c.to[0]);
            bool empty = _table.IsEmpty;
            for (int s = 0; s < n; s++)
            {
                float ramp = (step + s + 1) * ModuleContext.InvBlock, wet = c.MixAt(ramp);
                float2 u = _up.Next(x[s] + 1e-18f), y = 0f;
                if (!empty)
                {
                    float2 driven = u * (from + (to - from) * ramp);
                    // Half a cycle either side of the start at the loudest, which is not quite reached.
                    float2 at = 0.5f * WavetableDescriptor.FrameSize * driven * math.rsqrt(1f + driven * driven);
                    float2 whole = math.floor(at);
                    var i = (int2)whole;
                    float2 f = at - whole;
                    _fastest = math.max(_fastest, math.max(math.abs(at.x - _last), math.abs(at.y - at.x)));
                    _last = at.y;
                    float level = _levelFrom + (_levelTo - _levelFrom) * ramp;
                    int upper = math.min((int)level, WavetableDescriptor.LevelCount - 2);
                    float place = c.At(1, ramp) * (_table.frameCount - 1);
                    int frame = math.min((int)place, _table.frameCount - 1), next = math.min(frame + 1, _table.frameCount - 1);
                    y = math.lerp(Frames(upper, frame, next, place - frame, i, f), Frames(upper + 1, frame, next, place - frame, i, f), level - upper);
                }
                float2 mixed = u + wet * (y - u);
                float z = 0.5f * math.csum(_down.Next(mixed.yx));
                // A curve that is not odd gives an offset, which goes; a dry sound keeps its own.
                _dc += _dcStep * (z - _dc);
                x[s] = z - wet * _dc;
            }
        }

        /// <summary>A level at the position, less its value at no sound, so that silence stays silent.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        float2 Frames(int level, int frame, int next, float fraction, int2 i, float2 f)
        {
            float* a = _table.Cycle(level, frame), b = _table.Cycle(level, next);
            return math.lerp(Read(a, i, f) - a[0], Read(b, i, f) - b[0], fraction);
        }
    }
}
