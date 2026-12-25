// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M8). Phase modulation of one oscillator by
// another follows J. M. Chowning, "The Synthesis of Complex Audio Spectra by Means of Frequency
// Modulation" (1973).

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>One table. Cells: position, warp, detune, position spread, table, warp mode, unison.</summary>
    unsafe struct WaveModule : ISourceModule
    {
        TableVoices _voices;

        public void Init(float* lines, float sampleRate) => _voices.Init(sampleRate);

        public void Reset(uint seed) { }

        public void Begin(in ModuleContext c) =>
            _voices.Begin(c, 1 + c.Choice(6), c.Choice(4), (WarpMode)c.Choice(5), c.hz, c.To(0), c.To(1), c.To(2), c.To(3), TableVoices.CrossLevels(c, c.hz, _voices.LimitHz));

        public void Process(in ModuleContext c, float* mod, float* output, int step, int n)
        {
            for (int s = 0; s < n; s++) output[s] = 0f;
            _voices.Add(c, mod, output, step, n);
        }
    }

    /// <summary>Two tables an interval apart. Cells: first and second position, balance, interval, first and second table, detune, unison.</summary>
    unsafe struct DoubleModule : ISourceModule
    {
        TableVoices _first, _second;
        float2 _from, _to;

        public void Init(float* lines, float sampleRate)
        {
            _first.Init(sampleRate);
            _second.Init(sampleRate);
        }

        public void Reset(uint seed) { }

        public void Begin(in ModuleContext c)
        {
            float hz = c.hz * math.exp2(c.To(3) * (1f / 12f));
            _first.Begin(c, 1 + c.Choice(7), c.Choice(4), WarpMode.None, c.hz, c.To(0), 0f, c.To(6), 0f, TableVoices.CrossLevels(c, c.hz, _first.LimitHz));
            _second.Begin(c, 1 + c.Choice(7), c.Choice(5), WarpMode.None, hz, c.To(1), 0f, c.To(6), 0f, TableVoices.CrossLevels(c, hz, _second.LimitHz));
            _from = _to;
            _to = math.sqrt(new float2(1f - c.To(2), c.To(2)));
            if (c.fresh) _from = _to;
        }

        public void Process(in ModuleContext c, float* mod, float* output, int step, int n)
        {
            for (int s = 0; s < n; s++) output[s] = 0f;
            _first.Add(c, mod, output, step, n, _from.x, _to.x);
            _second.Add(c, mod, output, step, n, _from.y, _to.y);
        }
    }

    /// <summary>
    /// One table whose phase another moves. Cells: index in radians, ratio of the second's frequency
    /// to the first's, position, the second's position, table, the second's table, detune, unison.
    /// </summary>
    unsafe struct FmModule : ISourceModule
    {
        TableVoices _carrier, _modulator;
        float _from, _to;

        public void Init(float* lines, float sampleRate)
        {
            _carrier.Init(sampleRate);
            _modulator.Init(sampleRate);
        }

        public void Reset(uint seed) { }

        public void Begin(in ModuleContext c)
        {
            float modHz = c.hz * c.To(1), limit = _carrier.LimitHz;
            float wanted = c.To(0), most = TableVoices.LargestIndex(modHz, c.hz, limit), index = math.min(wanted, most);
            float own = _modulator.ModulatorLevels(modHz, ModulatorLevels(index));
            float steepness = math.max(1f, _modulator.Steepness(c, c.Choice(5), modHz, c.To(3), own));
            index = math.min(wanted, most / steepness);
            float extra = TableVoices.SidebandLevels(index * steepness, modHz, c.hz, limit) + TableVoices.CrossLevels(c, c.hz, limit);
            _carrier.Begin(c, 1 + c.Choice(7), c.Choice(4), WarpMode.None, c.hz, c.To(2), 0f, c.To(6), 0f, extra);
            _modulator.Begin(c, 1 + c.Choice(7), c.Choice(5), WarpMode.None, modHz, c.To(3), 0f, c.To(6), 0f, own);
            _from = _to;
            _to = index * (0.5f / math.PI);
            if (c.fresh) _from = _to;
        }

        /// <summary>
        /// The levels that leave a modulator the harmonics whose own sidebands stay under the limit: one at
        /// h times its rate adds sidebands h times as far, so the more it modulates, the fewer it keeps.
        /// </summary>
        public static float ModulatorLevels(float index) => math.log2(1f + Harmonics * math.min(1f, index) + index);

        const float Harmonics = 3f;

        public void Process(in ModuleContext c, float* mod, float* output, int step, int n)
        {
            for (int s = 0; s < n; s++) output[s] = 0f;
            float cross = c.modFrom, crossSlope = c.modTo - c.modFrom, index = _from, slope = _to - _from;
            for (int k = 0; k < _carrier.Count; k++)
            {
                WavetableOscillator o = _carrier.Load(k, out float gain, out float gainSlope);
                WavetableOscillator m = _modulator.Load(k, out float own, out float ownSlope);
                // The modulator is one copy and not a share of a sum: its own gain is undone.
                float whole = math.sqrt(_carrier.Count);
                own *= whole;
                ownSlope *= whole;
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    float offset = m.Next(ramp) * (own + ownSlope * ramp) * (index + slope * ramp);
                    if (mod != null) offset += mod[s] * (cross + crossSlope * ramp);
                    output[s] += o.Next(ramp, offset) * (gain + gainSlope * ramp);
                }
                _carrier.Store(k, o);
                _modulator.Store(k, m);
            }
        }
    }

    /// <summary>
    /// Two tables multiplied. Cells: amount, ratio of the second's frequency to the first's, position,
    /// the second's position, table, the second's table, detune, unison.
    /// </summary>
    unsafe struct RingModule : ISourceModule
    {
        /// <summary>The product of two sines holds half the power of one.</summary>
        const float ProductGain = 1.4142135f;

        TableVoices _carrier, _modulator;
        float _from, _to;

        public void Init(float* lines, float sampleRate)
        {
            _carrier.Init(sampleRate);
            _modulator.Init(sampleRate);
        }

        public void Reset(uint seed) { }

        public void Begin(in ModuleContext c)
        {
            float amount = c.To(0), modHz = c.hz * c.To(1);
            // The product reaches the sum of both tops: half the range for each, once the product is heard.
            float extra = math.min(1f, 10f * amount);
            _carrier.Begin(c, 1 + c.Choice(7), c.Choice(4), WarpMode.None, c.hz, c.To(2), 0f, c.To(6), 0f, extra + TableVoices.CrossLevels(c, c.hz, _carrier.LimitHz));
            _modulator.Begin(c, 1 + c.Choice(7), c.Choice(5), WarpMode.None, modHz, c.To(3), 0f, c.To(6), 0f, 1f);
            _from = _to;
            // Two fundamentals whose sum folds are not multiplied.
            _to = amount * TableVoices.Audible(0.5f * (c.hz + modHz), _carrier.LimitHz);
            if (c.fresh) _from = _to;
        }

        public void Process(in ModuleContext c, float* mod, float* output, int step, int n)
        {
            for (int s = 0; s < n; s++) output[s] = 0f;
            float cross = c.modFrom, crossSlope = c.modTo - c.modFrom, amount = _from, slope = _to - _from;
            float whole = math.sqrt(_carrier.Count) * ProductGain;
            for (int k = 0; k < _carrier.Count; k++)
            {
                WavetableOscillator o = _carrier.Load(k, out float gain, out float gainSlope);
                WavetableOscillator m = _modulator.Load(k, out float own, out float ownSlope);
                own *= whole;
                ownSlope *= whole;
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    float a = amount + slope * ramp;
                    float x = o.Next(ramp, mod != null ? mod[s] * (cross + crossSlope * ramp) : 0f) * (gain + gainSlope * ramp);
                    float y = m.Next(ramp) * (own + ownSlope * ramp);
                    output[s] += x * (1f - a + a * y);
                }
                _carrier.Store(k, o);
                _modulator.Store(k, m);
            }
        }
    }

    /// <summary>
    /// A table and up to five copies of it at multiples of its frequency, each quieter. Cells:
    /// position, falloff per copy in decibels, copies, stretch, table, steps. Each copy reads a
    /// level for its own frequency, so the sum folds no more than one read does.
    /// </summary>
    unsafe struct CascadeModule : ISourceModule
    {
        public const int Copies = 6;

        WavetableOscillator _o0, _o1, _o2, _o3, _o4, _o5;
        fixed float _from[Copies], _to[Copies];

        public void Init(float* lines, float sampleRate)
        {
            fixed (WavetableOscillator* o = &_o0)
                for (int k = 0; k < Copies; k++) o[k].Init(sampleRate);
        }

        public void Reset(uint seed)
        {
            fixed (WavetableOscillator* o = &_o0)
                for (int k = 0; k < Copies; k++)
                {
                    o[k].Reset();
                    _from[k] = _to[k] = 0f;
                }
        }

        /// <summary>The multiple of copy <paramref name="k"/>: every one, the odd ones, or octaves.</summary>
        public static float Multiple(int steps, int k) => steps == 0 ? k + 1 : steps == 1 ? 2 * k + 1 : 1 << k;

        public void Begin(in ModuleContext c)
        {
            int table = c.Choice(4), steps = c.Choice(5);
            WavetableDescriptor t = c.tables != null && (uint)table < (uint)c.tableCount ? c.tables[table] : default;
            float copies = c.To(2), step = math.pow(10f, -c.To(1) * 0.05f), stretch = 1f + 0.05f * c.To(3);
            float* gains = stackalloc float[Copies];
            float g = 1f, power = 0f;
            for (int k = 0; k < Copies; k++)
            {
                // A share of a copy is a copy that is coming: the number can move without a step.
                gains[k] = g * math.saturate(copies - k);
                power += gains[k] * gains[k];
                g *= step;
            }
            float norm = math.rsqrt(power);
            fixed (WavetableOscillator* o = &_o0)
                for (int k = 0; k < Copies; k++)
                {
                    float multiple = Multiple(steps, k);
                    float hz = c.hz * (stretch == 1f ? multiple : math.pow(multiple, stretch));
                    o[k].SetTable(t);
                    // One too high for the table would be stopped by its gain; its phase goes on as if it were not.
                    o[k].SetBlock(hz, c.To(0), 0f, TableVoices.CrossLevels(c, hz, o[k].LimitHz));
                    _from[k] = _to[k];
                    _to[k] = gains[k] * norm * TableVoices.Audible(hz, c.sampleRate);
                    if (c.fresh) _from[k] = _to[k];
                    // Silent for the whole block: it keeps time here, once, whatever pieces the block is cut into.
                    if (_from[k] == 0f && _to[k] == 0f) o[k].Skip(0, EngineLimits.ControlBlockFrames, ModuleContext.InvBlock);
                }
        }

        public void Process(in ModuleContext c, float* mod, float* output, int step, int n)
        {
            for (int s = 0; s < n; s++) output[s] = 0f;
            float cross = c.modFrom, crossSlope = c.modTo - c.modFrom;
            fixed (WavetableOscillator* all = &_o0)
                for (int k = 0; k < Copies; k++)
                {
                    float gain = _from[k], slope = _to[k] - gain;
                    if (gain == 0f && slope == 0f) continue;
                    WavetableOscillator o = all[k];
                    for (int s = 0; s < n; s++)
                    {
                        float ramp = (step + s + 1) * ModuleContext.InvBlock;
                        output[s] += o.Next(ramp, mod != null ? mod[s] * (cross + crossSlope * ramp) : 0f) * (gain + slope * ramp);
                    }
                    all[k] = o;
                }
        }
    }
}
