// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M4) after C. Roads, "Microsound", 2001
// [memory]: grains cut from a delay line, windowed by a raised cosine.

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The last seconds of the sound, cut into short grains that can be moved, transposed and fed
    /// back. Cells: rate, length, transpose, feedback, delay, jitter, tone, spread. It hears the mid
    /// of its two inputs.
    /// </summary>
    unsafe struct GrainDelayModule : IStereoModule
    {
        public const int MaxGrains = 16;
        const float LineSeconds = 2.6f, JitterSeconds = 0.3f, MaxSeconds = 2.5f;

        struct Grain
        {
            /// <summary>Samples behind the newest, and how much that changes a sample.</summary>
            public float delay, step;
            public float left, right;
            /// <summary>The window: a rotating pair, and how far it turns a sample.</summary>
            public float cos, sin, turnCos, turnSin;
            public int remaining;
        }

        DelayLine _line;
        fixed byte _grains[MaxGrains * 40];
        float _untilNext, _tone, _toneCoefficient, _back;
        uint _random;

        static int Length(float sampleRate) => DelayLine.LengthFor((int)(LineSeconds * sampleRate) + 8);

        public static long LineFloats(float sampleRate) => Length(sampleRate);

        /// <summary>The room the grains take in the state, for the test that they fit.</summary>
        public static bool GrainsFit => sizeof(Grain) * MaxGrains <= MaxGrains * 40;

        public void Init(float* lines, float sampleRate) => _line.Init(lines, Length(sampleRate));

        public void Reset()
        {
            _line.Clear();
            fixed (byte* bytes = _grains)
            {
                var grains = (Grain*)bytes;
                for (int i = 0; i < MaxGrains; i++) grains[i] = default;
            }
            _untilNext = 0f;
            _tone = _back = 0f;
            _random = 0x2545F491u;
        }

        float Random()
        {
            uint x = _random;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _random = x;
            return (x >> 8) * (1f / 16777216f);
        }

        public void Begin(in ModuleContext c) =>
            _toneCoefficient = 1f - math.exp(-2f * math.PI * math.min(c.To(6), 0.49f * c.sampleRate) / c.sampleRate);

        void Start(ref Grain g, in ModuleContext c)
        {
            float ratio = math.exp2(c.To(2) * (1f / 12f)), jitter = c.To(5);
            float length = math.max(32f, c.To(1) * c.sampleRate * (1f - 0.3f * jitter * Random()));
            float delay = (c.To(4) + JitterSeconds * jitter * Random()) * c.sampleRate;
            // A grain read faster than it was written must start far enough back not to pass the newest sample.
            delay = math.max(delay, (ratio - 1f) * length + 2f);
            // And one read slower must not run off the far end.
            delay = math.min(delay, MaxSeconds * c.sampleRate - math.max(0f, 1f - ratio) * length);
            g.remaining = (int)length;
            g.delay = delay;
            g.step = 1f - ratio;
            EngineMath.PanGains(c.To(7) * (2f * Random() - 1f), out g.left, out g.right);
            g.cos = 1f;
            g.sin = 0f;
            math.sincos(2f * math.PI / g.remaining, out g.turnSin, out g.turnCos);
        }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            DelayLine line = _line;
            // Grains that overlap by chance add in power, not in level.
            float overlap = c.To(0) * c.To(1);
            float gain = 1.2f / math.sqrt(math.max(1f, overlap));
            // Those of a steady tone do add in level: what is fed back is scaled for that, so that no loop grows.
            float back = 0.7071f / math.max(1f, 0.5f * overlap);
            float interval = c.sampleRate / c.To(0);
            fixed (byte* bytes = _grains)
            {
                var grains = (Grain*)bytes;
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    line.Write(LadderFilter.Tanh(0.5f * (left[s] + right[s]) + c.At(3, ramp) * _back) + 1e-18f);
                    _untilNext -= 1f;
                    if (_untilNext <= 0f)
                    {
                        _untilNext += interval * (1f + 0.5f * c.To(5) * (2f * Random() - 1f));
                        if (_untilNext < 1f) _untilNext = 1f;
                        for (int i = 0; i < MaxGrains; i++)
                            if (grains[i].remaining <= 0)
                            {
                                Start(ref grains[i], c);
                                break;
                            }
                    }
                    float l = 0f, r = 0f;
                    for (int i = 0; i < MaxGrains; i++)
                    {
                        if (grains[i].remaining <= 0) continue;
                        ref Grain g = ref grains[i];
                        float cos = g.cos * g.turnCos - g.sin * g.turnSin;
                        g.sin = g.sin * g.turnCos + g.cos * g.turnSin;
                        g.cos = cos;
                        float y = line.Read(g.delay) * (0.5f - 0.5f * cos);
                        l += y * g.left;
                        r += y * g.right;
                        g.delay += g.step;
                        g.remaining--;
                    }
                    _tone += _toneCoefficient * (back * (l + r) - _tone);
                    _back = _tone;
                    left[s] = gain * l;
                    right[s] = gain * r;
                }
            }
            _line = line;
        }
    }
}
