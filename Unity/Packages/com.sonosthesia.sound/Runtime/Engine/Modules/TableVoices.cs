// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M8). The width of a modulated phase's
// spectrum is Carson's rule (J. R. Carson, "Notes on the Theory of Modulation", 1922).

using System.Runtime.CompilerServices;
using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Up to four detuned copies of one <see cref="WavetableOscillator"/>, summed at the level of
    /// one: what every source that reads a table is made of.
    /// </summary>
    unsafe struct TableVoices
    {
        public const int Max = EngineLimits.MaxUnison;

        WavetableOscillator _o0, _o1, _o2, _o3;
        float4 _gainFrom, _gainTo;

        public int Count { get; private set; }

        public void Init(float sampleRate)
        {
            fixed (WavetableOscillator* o = &_o0)
                for (int k = 0; k < Max; k++) o[k].Init(sampleRate);
            Count = 1;
        }

        /// <summary>
        /// How much of an oscillator is heard: it goes as its fundamental comes near half the sample
        /// rate, which no level of a table can prevent from folding.
        /// </summary>
        public static float Audible(float hz, float sampleRate) => math.saturate((0.45f - hz / sampleRate) * 20f);

        /// <summary>
        /// The levels to add to a read whose phase is modulated by <paramref name="index"/> radians at
        /// <paramref name="modHz"/>: harmonic N then reaches N (hz + index modHz) and a few modHz more.
        /// </summary>
        public static float SidebandLevels(float index, float modHz, float hz, float limitHz)
        {
            if (index <= 0f || modHz <= 0f) return 0f;
            float room = math.max(0.05f * limitHz, limitHz - Sidebands * math.min(1f, 4f * index) * modHz);
            return math.log2((1f + index * modHz / math.max(hz, 1f)) * limitHz / room);
        }

        /// <summary>The sidebands past the index that still count.</summary>
        public const float Sidebands = 3f;

        /// <summary>The index at which the fundamental's own sidebands reach the limit: more would fold whatever level is read.</summary>
        public static float LargestIndex(float modHz, float hz, float limitHz) => math.max(0f, (limitHz - hz) / math.max(modHz, 1f) - Sidebands);

        /// <summary>
        /// The control update of every copy.
        /// </summary>
        /// <param name="count">Read on the first block after a start, when the copies' phases are spread over the cycle.</param>
        /// <param name="spread">How far apart the copies read along the table, 0..1.</param>
        /// <param name="extra">Levels to add, for what is done to the read.</param>
        public void Begin(in ModuleContext c, int count, int table, WarpMode warp, float hz, float position, float warpAmount, float cents, float spread, float extra)
        {
            fixed (WavetableOscillator* o = &_o0)
            {
                if (c.fresh)
                {
                    Count = math.clamp(count, 1, Max);
                    for (int k = 0; k < Count; k++) o[k].Reset(k / (float)Count);
                }
                WavetableDescriptor t = c.tables != null && (uint)table < (uint)c.tableCount ? c.tables[table] : default;
                float gain = math.rsqrt(Count);
                _gainFrom = _gainTo;
                for (int k = 0; k < Count; k++)
                {
                    float at = EngineMath.UnisonFactor(k, Count);
                    float f = at == 0f || cents == 0f ? hz : hz * math.exp2(at * cents * (1f / 1200f));
                    o[k].SetTable(t);
                    o[k].warp = warp;
                    o[k].SetBlock(f, position + 0.5f * spread * at, warpAmount, extra);
                    _gainTo[k] = gain * Audible(f, c.sampleRate);
                }
                if (c.fresh) _gainFrom = _gainTo;
            }
        }

        /// <summary>One copy to work on, and its gain at both ends of the block. Give it back with <see cref="Store"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public WavetableOscillator Load(int k, out float gain, out float slope)
        {
            gain = _gainFrom[k];
            slope = _gainTo[k] - gain;
            fixed (WavetableOscillator* o = &_o0) return o[k];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Store(int k, in WavetableOscillator osc)
        {
            fixed (WavetableOscillator* o = &_o0) o[k] = osc;
        }

        public float LimitHz => _o0.LimitHz;

        /// <summary>
        /// Adds the copies to <paramref name="y"/>, at a gain that goes from <paramref name="from"/> to
        /// <paramref name="to"/> over the block, their phases moved by <paramref name="mod"/> (null for none).
        /// </summary>
        public void Add(in ModuleContext c, float* mod, float* y, int step, int n, float from = 1f, float to = 1f)
        {
            float depth = c.modFrom, depthSlope = c.modTo - c.modFrom, slope = to - from;
            for (int k = 0; k < Count; k++)
            {
                WavetableOscillator o = Load(k, out float gain, out float gainSlope);
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    float offset = mod != null ? mod[s] * (depth + depthSlope * ramp) : 0f;
                    y[s] += o.Next(ramp, offset) * (gain + gainSlope * ramp) * (from + slope * ramp);
                }
                Store(k, o);
            }
        }

        /// <summary>The most harmonics of a table that modulates another's phase: level 7 holds as many.</summary>
        public const int ModulatorHarmonics = 8;
        const float ModulatorLevel = 6.5f;
        const int Points = 4 * ModulatorHarmonics;

        /// <summary>The levels to add for a table read at <paramref name="hz"/> to keep at most <see cref="ModulatorHarmonics"/>.</summary>
        public float ModulatorLevels(float hz, float extra) => math.max(extra, ModulatorLevel - _o0.LevelFor(hz));

        /// <summary>
        /// The steepest slope of what a modulating table gives, a sine's being 1: a saw's edge moves the
        /// phase of what it modulates as many times faster as it has harmonics, and the spectrum is that
        /// much wider. Read from the table, as no cell says how bright one is. For the levels of
        /// <see cref="ModulatorLevels"/>, whose highest harmonic has four points a cycle.
        /// </summary>
        public float Steepness(in ModuleContext c, int table, float hz, float position, float extra)
        {
            if (c.tables == null || (uint)table >= (uint)c.tableCount || c.tables[table].IsEmpty) return 0f;
            WavetableDescriptor t = c.tables[table];
            float coordinate = _o0.LevelFor(hz, extra);
            int level = math.clamp((int)math.ceil(coordinate), 1, WavetableOscillator.MaxLevel);
            float upper = level == WavetableOscillator.MaxLevel ? 0f : math.saturate(2f * (coordinate - (level - 1)) - 1f);
            float at = math.saturate(position) * (t.frameCount - 1);
            int frame = math.min((int)at, t.frameCount - 1), next = math.min(frame + 1, t.frameCount - 1);
            float f = at - frame;
            float* a = t.Cycle(level, frame), b = t.Cycle(level, next);
            float* p = t.Cycle(math.min(level + 1, WavetableOscillator.MaxLevel), frame), q = t.Cycle(math.min(level + 1, WavetableOscillator.MaxLevel), next);
            const int stride = WavetableDescriptor.FrameSize / Points;
            float last = 0f, steepest = 0f;
            for (int k = 0; k <= Points; k++)
            {
                int i = k * stride & WavetableDescriptor.FrameMask;
                float y = math.lerp(math.lerp(a[i], b[i], f), math.lerp(p[i], q[i], f), upper);
                if (k > 0) steepest = math.max(steepest, math.abs(y - last));
                last = y;
            }
            return steepest * (Points / (2f * math.PI));
        }

        /// <summary>The levels a modulation from outside asks for: a cycle at the whole amount.</summary>
        public static float CrossLevels(in ModuleContext c, float hz, float limitHz) => SidebandLevels(2f * math.PI * c.modTo, c.modHz, hz, limitHz);
    }
}
