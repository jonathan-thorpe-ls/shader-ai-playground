// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.3, M3). A wavetable oscillator reading
// band-limited levels (one per octave, P. Burk, "Band Limited Oscillators Using Wave Table
// Synthesis", 2004 [memory]). The low levels are read through a windowed sinc (WavetableKernel),
// the others with the four-point Hermite read of DelayLine (J. Dattorro, 1997; T. I. Laakso et al.,
// 1996), and frames and levels are crossfaded linearly. The warps are remappings of the phase,
// written here; each is smooth (its slope has no jump) once its amount passes a tenth, and the
// level follows the steepest slope of the warped phase through the cycle, so a warp that speeds
// the read up reads a level with fewer harmonics (M3; following the slope at each sample left Bend
// 10 to 18 dB short of its target at note 84).

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>How a <see cref="WavetableOscillator"/> remaps its phase before the read (phase 5 plan §5.3). New ones are appended.</summary>
    public enum WarpMode : byte
    {
        None,
        /// <summary>-1..1: pushes the cycle towards its start (positive) or its end; the read runs from 0.1 to 1.9 times as fast.</summary>
        Bend,
        /// <summary>0..1: the cycle read 1 to 8 times in the period, under a window that closes at the reset.</summary>
        Sync,
        /// <summary>0..1: the cycle read forwards to a point of reflection, then back to its start; the point moves from the end (0) to the middle (1).</summary>
        Mirror,
        /// <summary>0..1: the cycle read in a part of the period that shrinks to a tenth, its start held for the rest.</summary>
        Squeeze,
        /// <summary>0..1: reads up to six levels higher, taking harmonics away from the top.</summary>
        Spectrum,
    }

    /// <summary>
    /// One wavetable oscillator (phase 5 plan §5.3). Per control block the caller gives a
    /// frequency, a position along the frames (0..1), a warp amount and extra levels; per sample it
    /// passes how far through the block it is, and each value ramps linearly there from its last
    /// value (rule 5). Phase and position offsets per sample are added on top (phase and position
    /// modulation). The phase is kept in double precision: in single precision it drifted by up to
    /// 0.026 cent at note 24 (M3). Allocates nothing.
    /// </summary>
    public unsafe struct WavetableOscillator
    {
        public const int MaxLevel = WavetableDescriptor.LevelCount - 1;
        /// <summary>The lowest level read: level 0 fills the frame's band to its top and no short read of it is clean.</summary>
        public const int MinLevel = 1;
        /// <summary>Levels below this are read through the sinc kernel, the others with Hermite (M3 measured the choice).</summary>
        public const int DefaultSincBelow = 4;
        /// <summary>Harmonics of level 0.</summary>
        public const float TopHarmonic = WavetableDescriptor.FrameSize / 2;
        public const float SyncMaxRatio = 8f;
        public const float SqueezeShortest = 0.1f;
        public const float BendMax = 0.9f;
        public const float SpectrumLevels = 6f;
        /// <summary>Longest fade at the ends of the sync window, in cycles.</summary>
        public const float SyncFade = 0.1f;
        /// <summary>The amount by which Mirror and Squeeze are wholly smooth: below it they blend from the identity.</summary>
        public const float SmoothFrom = 0.1f;
        /// <summary>
        /// Levels added under Bend, Mirror and Squeeze (scaled in with the amount up to
        /// <see cref="SmoothFrom"/>): a warp spreads a harmonic past its instantaneous frequency,
        /// as FM does, and the spread folded below 10 kHz at the plain limit (M3).
        /// </summary>
        public const float WarpMarginLevels = 1f;
        /// <summary>The shortest Squeeze read, in samples: shorter, no level can band-limit it (M3: 4.6 samples at note 84 aliased at -13 dB).</summary>
        public const float SqueezeMinSamples = 8f;

        /// <summary>
        /// The fastest Sync read, as a share of the sample rate: high notes sync less, as they squeeze
        /// less. At the whole amount it acts from 1.8 kHz up; without it the read's own fundamental
        /// passed the limit and folded at full level (note 108, phase 7, M6).
        /// </summary>
        public const float SyncTopShare = 0.3f;

        public WarpMode warp;
        /// <summary>Linear instead of Hermite interpolation on the Hermite levels (M3 compares them).</summary>
        public bool linear;
        /// <summary>Levels below this read through the sinc kernel (<see cref="DefaultSincBelow"/>; tests change it).</summary>
        public int sincBelow;
        WavetableDescriptor _table;
        /// <summary>The table read before a change, faded out over the control block of the change (phase 5, M10).</summary>
        WavetableDescriptor _fadeFrom;
        bool _fading;
        float* _kernel;
        double _phase;
        float _sampleRate;
        /// <summary>Highest harmonic frequency allowed, as a fraction of the sample rate.</summary>
        float _limitRatio;
        float _incFrom, _incTo, _posFrom, _posTo, _amountFrom, _amountTo, _levelFrom, _levelTo;
        float _lastCoordinate;
        bool _started;

        public WavetableDescriptor Table => _table;
        /// <summary>The phase, 0..1 (before the warp).</summary>
        public double Phase => _phase;
        /// <summary>The highest harmonic as a share of the sample rate, from 0.5 (nothing folds) up.</summary>
        public float LimitRatio => _limitRatio;
        /// <summary>The level coordinate of the last sample: the level read is its ceiling (at least <see cref="MinLevel"/>), crossfaded to the next in the upper half.</summary>
        public float LevelCoordinate => _lastCoordinate;

        /// <summary>
        /// Harmonics may reach fs - <paramref name="foldFloorHz"/>, so whatever folds lands above
        /// that floor (phase 5 plan §5.3, M3): 28 kHz at 48 kHz for the default floor of 20 kHz.
        /// A floor of fs / 2 or more lets nothing fold (the oversampled reference of the measure).
        /// Call on the main thread: it reads the kernel, built on first use.
        /// </summary>
        public void Init(float sampleRate, float foldFloorHz = 20000f)
        {
            _sampleRate = sampleRate;
            _limitRatio = math.max(0.5f, (sampleRate - foldFloorHz) / sampleRate);
            _kernel = WavetableKernel.Table;
            sincBelow = DefaultSincBelow;
            _phase = 0;
            _started = false;
        }

        /// <summary>
        /// The table read; an empty one gives 0. Call once per control block, before
        /// <see cref="SetBlock"/>: when the table differs from the last block's, the next block
        /// crossfades from the old read to the new along its ramp, so a table chosen while a note
        /// sounds does not click (phase 5, M10). The first block after <see cref="Reset"/> takes it at once.
        /// </summary>
        public void SetTable(in WavetableDescriptor table)
        {
            _fading = _started && table.samples != _table.samples;
            if (_fading) _fadeFrom = _table;
            _table = table;
        }

        /// <summary>Whether this control block crossfades from the previous table (tests).</summary>
        public bool Crossfading => _fading;

        public void Reset(float startPhase = 0f)
        {
            _phase = startPhase - math.floor(startPhase);
            _started = false;
        }

        /// <summary>The highest harmonic frequency read, in hertz: what folds from it lands above the floor of <see cref="Init"/>.</summary>
        public float LimitHz => _limitRatio * _sampleRate;

        /// <summary>
        /// The level coordinate for a frequency with no warp: log2 of the top harmonic's frequency
        /// over the limit, so level ceil(coordinate) holds no harmonic above it.
        /// </summary>
        public float LevelFor(float frequencyHz, float extraLevels = 0f)
        {
            float top = TopHarmonic * math.abs(frequencyHz) / _sampleRate;
            return math.log2(math.max(top, 1e-9f) / _limitRatio) + extraLevels;
        }

        /// <summary>
        /// The values the next control block ramps to. The first block after <see cref="Reset"/>
        /// (or with <paramref name="jump"/>) starts at them.
        /// </summary>
        public void SetBlock(float frequencyHz, float position, float warpAmount, float extraLevels = 0f, bool jump = false)
        {
            float inc = frequencyHz / _sampleRate;
            float amount = warp == WarpMode.Bend ? math.clamp(warpAmount, -1f, 1f) : math.saturate(warpAmount);
            // Once a block is enough: a note moves little within one, and a division a sample costs Sync 2.7 ns.
            if (warp == WarpMode.Sync)
                amount = math.min(amount, math.max(0f, SyncTopShare / math.max(math.abs(inc), 1e-9f) - 1f) / (SyncMaxRatio - 1f));
            float extra = extraLevels + (warp == WarpMode.Spectrum ? SpectrumLevels * amount : 0f);
            float level = LevelFor(frequencyHz, extra);
            float p = math.saturate(position);
            if (jump || !_started)
            {
                _incFrom = inc;
                _posFrom = p;
                _amountFrom = amount;
                _levelFrom = level;
                _started = true;
            }
            else
            {
                _incFrom = _incTo;
                _posFrom = _posTo;
                _amountFrom = _amountTo;
                // When the level rises (a higher note), read the higher level from the block's
                // start, so no harmonic passes the limit within the ramp; when it falls, ramp down
                // from the old one (fewer harmonics, which is safe).
                _levelFrom = math.max(_levelTo, level);
            }
            _incTo = inc;
            _posTo = p;
            _amountTo = amount;
            _levelTo = level;
        }

        /// <summary>
        /// Advances the phase over <paramref name="count"/> samples from sample <paramref name="step"/>
        /// of the control block without reading the table, as <see cref="Next"/> would with ramps
        /// (step + 1) / block onwards: a silent oscillator keeps time, so a level that returns from 0
        /// finds it where it would have been (phase 5, M8). The sum is taken at once, not sample by
        /// sample, so the phase may differ from <see cref="Next"/>'s in its last bits.
        /// </summary>
        public void Skip(int step, int count, float invBlock)
        {
            double ramps = 0.5 * count * (2.0 * step + count + 1) * invBlock;
            double advanced = _phase + count * (double)_incFrom + ((double)_incTo - _incFrom) * ramps;
            _phase = advanced - math.floor(advanced);
        }

        /// <summary>The current increment target, cycles per sample (tests).</summary>
        public float IncrementTarget => _incTo;

        /// <summary>
        /// The warped phase (0..1), its slope against the phase (the read's speed; negative when it
        /// runs backwards) and the window's gain (1 except for sync).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Warp(WarpMode warp, float phase, float amount, out float slope, out float gain)
        {
            gain = 1f;
            slope = 1f;
            switch (warp)
            {
                case WarpMode.Bend:
                {
                    if (amount == 0f) return phase;
                    // p + b (1 - cos 2πp) / 2π: slope 1 + b sin 2πp, 1 at both ends, so the cycle joins smoothly.
                    float b = BendMax * amount;
                    math.sincos(2f * math.PI * phase, out float s, out float c);
                    slope = 1f + b * s;
                    return math.saturate(phase + b * (1f - c) * (0.5f / math.PI));
                }
                case WarpMode.Sync:
                {
                    if (amount == 0f) return phase;
                    float q = 1f + (SyncMaxRatio - 1f) * amount;
                    float fade = SyncFade * math.min(1f, 10f * amount);
                    if (phase < fade) gain = 0.5f - 0.5f * math.cos(math.PI * phase / fade);
                    else if (phase > 1f - fade) gain = 0.5f - 0.5f * math.cos(math.PI * (1f - phase) / fade);
                    slope = q;
                    float w = q * phase;
                    return w - (int)w;
                }
                case WarpMode.Mirror:
                {
                    if (amount == 0f) return phase;
                    float m = 1f - 0.5f * amount;
                    float s = math.saturate(amount / SmoothFrom);
                    float linearW, linearSlope, smoothW, smoothSlope;
                    if (phase < m)
                    {
                        linearW = phase;
                        linearSlope = 1f;
                        // Forwards at the speed of a half sine: still at both ends.
                        math.sincos(math.PI * phase / m, out float sn, out float cs);
                        smoothW = 0.5f * m * (1f - cs);
                        smoothSlope = 0.5f * math.PI * sn;
                    }
                    else
                    {
                        float back = 1f - m;
                        linearW = m * (1f - phase) / back;
                        linearSlope = -m / back;
                        math.sincos(math.PI * (1f - phase) / back, out float sn, out float cs);
                        smoothW = 0.5f * m * (1f - cs);
                        smoothSlope = -0.5f * math.PI * m / back * sn;
                    }
                    slope = linearSlope + s * (smoothSlope - linearSlope);
                    return math.saturate(linearW + s * (smoothW - linearW));
                }
                case WarpMode.Squeeze:
                {
                    if (amount == 0f) return phase;
                    float d = 1f - (1f - SqueezeShortest) * amount;
                    if (phase >= d)
                    {
                        slope = 0f;
                        return 0f;
                    }
                    float s = math.saturate(amount / SmoothFrom);
                    float u = phase / d;
                    // u - s sin(2πu) / 2π: still at both ends of the read once s is 1.
                    math.sincos(2f * math.PI * u, out float sn, out float cs);
                    slope = (1f - s * cs) / d;
                    return math.saturate(u - s * sn * (0.5f / math.PI));
                }
                default:
                    return phase;
            }
        }

        /// <summary>
        /// The steepest slope of a warp's map at an amount (1 for none). Every warp takes its level
        /// from it, constant through the cycle: from the local slope, Mirror and Squeeze (whose slope
        /// swings from 0 to its peak within a few samples) spread their high harmonics as the level
        /// switched, and Bend aliased 10 to 18 dB above its target at note 84, since a phase that speeds
        /// up and slows down in the cycle spreads its harmonics past its local rate (M3).
        /// </summary>
        public static float MaxSlope(WarpMode warp, float amount)
        {
            switch (warp)
            {
                case WarpMode.Bend: return 1f + BendMax * math.abs(amount);
                case WarpMode.Sync: return 1f + (SyncMaxRatio - 1f) * math.saturate(amount);
                case WarpMode.Mirror:
                {
                    float a = math.saturate(amount);
                    if (a == 0f) return 1f;
                    float m = 1f - 0.5f * a, s = math.saturate(a / SmoothFrom);
                    return math.max(1f, m / (1f - m) * (1f + s * (0.5f * math.PI - 1f)));
                }
                case WarpMode.Squeeze:
                {
                    float a = math.saturate(amount);
                    if (a == 0f) return 1f;
                    float d = 1f - (1f - SqueezeShortest) * a, s = math.saturate(a / SmoothFrom);
                    return (1f + s) / d;
                }
                default: return 1f;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Dot4(float* cycle, int i, float4 w) =>
            w.x * cycle[(i - 1) & WavetableDescriptor.FrameMask] + w.y * cycle[i & WavetableDescriptor.FrameMask] +
            w.z * cycle[(i + 1) & WavetableDescriptor.FrameMask] + w.w * cycle[(i + 2) & WavetableDescriptor.FrameMask];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float4 Gather4(float* cycle, int b) => new float4(
            cycle[b & WavetableDescriptor.FrameMask], cycle[(b + 1) & WavetableDescriptor.FrameMask],
            cycle[(b + 2) & WavetableDescriptor.FrameMask], cycle[(b + 3) & WavetableDescriptor.FrameMask]);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Dot12(float* cycle, int i, float4 k0, float4 k1, float4 k2)
        {
            int b = i - WavetableKernel.Centre;
            float4 sum = k0 * Gather4(cycle, b) + k1 * Gather4(cycle, b + 4) + k2 * Gather4(cycle, b + 8);
            return math.csum(sum);
        }

        /// <summary>One level at the position: the two frames either side, crossfaded.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        float ReadLevel(in WavetableDescriptor table, int level, int frame, float frameFraction, int i, float4 hermite, float4 k0, float4 k1, float4 k2)
        {
            float* a = table.Cycle(level, frame);
            bool useSinc = level < sincBelow;
            float ya = useSinc ? Dot12(a, i, k0, k1, k2) : Dot4(a, i, hermite);
            if (frameFraction <= 0f) return ya;
            float* b = a + WavetableDescriptor.FrameSize;
            float yb = useSinc ? Dot12(b, i, k0, k1, k2) : Dot4(b, i, hermite);
            return ya + (yb - ya) * frameFraction;
        }

        /// <summary>
        /// One sample. <paramref name="ramp"/> (0..1] is how far through the control block this
        /// sample is; <paramref name="phaseOffset"/> is added to the phase in cycles (phase
        /// modulation) and <paramref name="positionOffset"/> to the position (position modulation).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Next(float ramp, float phaseOffset = 0f, float positionOffset = 0f)
        {
            double inc = _incFrom + (_incTo - _incFrom) * ramp;
            double current = _phase;
            double advanced = current + inc;
            advanced -= math.floor(advanced);
            _phase = advanced;
            if (_table.IsEmpty && !_fading) return 0f;
            float phase = (float)current;
            if (phaseOffset != 0f)
            {
                phase += phaseOffset;
                phase -= math.floor(phase);
            }
            float amount = _amountFrom + (_amountTo - _amountFrom) * ramp;
            // Squeeze reads the cycle in at least SqueezeMinSamples: high notes squeeze less.
            if (warp == WarpMode.Squeeze)
                amount = math.min(amount, math.max(0f, (1f - SqueezeMinSamples * (float)inc) / (1f - SqueezeShortest)));
            float warped = Warp(warp, phase, amount, out float slope, out float gain);

            float position = math.saturate(_posFrom + (_posTo - _posFrom) * ramp + positionOffset);

            float coordinate = _levelFrom + (_levelTo - _levelFrom) * ramp;
            if (warp != WarpMode.None && warp != WarpMode.Spectrum && amount != 0f)
            {
                // The steepest slope of the cycle, not the local one: a phase that speeds up and slows down
                // within a cycle spreads its harmonics beyond its local rate, as frequency modulation does (M3).
                coordinate += math.log2(MaxSlope(warp, amount));
                if (warp != WarpMode.Sync) coordinate += WarpMarginLevels * math.saturate(math.abs(amount) / SmoothFrom);
            }
            _lastCoordinate = coordinate;
            int level;
            float upper;
            if (coordinate <= MinLevel - 1)
            {
                level = MinLevel;
                upper = 0f;
            }
            else
            {
                level = (int)math.ceil(coordinate);
                // In the upper half of each octave the read fades to the next level, so it is whole
                // there at the octave's end and the level changes with no jump.
                upper = math.saturate(2f * (coordinate - (level - 1)) - 1f);
                if (level >= MaxLevel)
                {
                    level = MaxLevel;
                    upper = 0f;
                }
            }

            float x = warped * WavetableDescriptor.FrameSize;
            int i = (int)x;
            float f = x - i;
            float4 hermite = linear
                ? new float4(0f, 1f - f, f, 0f)
                : new float4(f * (-0.5f + f * (1f - 0.5f * f)), 1f + f * f * (-2.5f + 1.5f * f),
                    f * (0.5f + f * (2f - 1.5f * f)), f * f * (-0.5f + 0.5f * f));
            float4 k0 = default, k1 = default, k2 = default;
            if (level < sincBelow)
            {
                // The kernel's row for this fraction, between its two nearest tabulated rows.
                float jf = f * WavetableKernel.Phases;
                int j = math.min((int)jf, WavetableKernel.Phases - 1);
                float g = jf - j;
                float4* r0 = (float4*)(_kernel + j * WavetableKernel.Taps);
                float4* r1 = (float4*)(_kernel + (j + 1) * WavetableKernel.Taps);
                k0 = math.lerp(r0[0], r1[0], g);
                k1 = math.lerp(r0[1], r1[1], g);
                k2 = math.lerp(r0[2], r1[2], g);
            }

            float y = ReadTable(_table, position, level, upper, i, hermite, k0, k1, k2);
            if (_fading) y = ReadTable(_fadeFrom, position, level, upper, i, hermite, k0, k1, k2) * (1f - ramp) + y * ramp;
            return y * gain;
        }

        /// <summary>One table at the position: the frames either side, the level and the next one in its upper half.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        float ReadTable(in WavetableDescriptor table, float position, int level, float upper, int i, float4 hermite, float4 k0, float4 k1, float4 k2)
        {
            if (table.IsEmpty) return 0f;
            float framePosition = position * (table.frameCount - 1);
            int frame = math.min((int)framePosition, table.frameCount - 1);
            float frameFraction = frame >= table.frameCount - 1 ? 0f : framePosition - frame;
            float y = ReadLevel(table, level, frame, frameFraction, i, hermite, k0, k1, k2);
            if (upper > 0f) y += (ReadLevel(table, level + 1, frame, frameFraction, i, hermite, k0, k1, k2) - y) * upper;
            return y;
        }
    }
}
