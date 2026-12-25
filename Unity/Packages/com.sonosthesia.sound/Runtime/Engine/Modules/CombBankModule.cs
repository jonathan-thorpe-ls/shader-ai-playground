// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M3), on phase 5's tuned comb.

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Six tuned combs side by side: whatever passes rings as a chord. Cells: tune (a note), feedback,
    /// spread (detune between the lines), damping, chord, width.
    /// </summary>
    unsafe struct CombBankModule : IStereoModule
    {
        public const int Lines = 6;

        CombFilter _c0, _c1, _c2, _c3, _c4, _c5;
        float _widthFrom, _widthTo;

        public static long LineFloats(float sampleRate) => (long)Lines * CombFilter.BufferLength;

        /// <summary>Semitones over the tuning of a line, in each chord: unison, octaves, fifths, minor, major, suspended.</summary>
        static float Interval(int chord, int line)
        {
            switch (chord)
            {
                case 1: return 12f * (line / 2);
                case 2: return line == 0 ? 0f : line == 1 ? 7f : line == 2 ? 12f : line == 3 ? 19f : line == 4 ? 24f : 31f;
                case 3: return line == 0 ? 0f : line == 1 ? 3f : line == 2 ? 7f : line == 3 ? 12f : line == 4 ? 15f : 19f;
                case 4: return line == 0 ? 0f : line == 1 ? 4f : line == 2 ? 7f : line == 3 ? 12f : line == 4 ? 16f : 19f;
                case 5: return line == 0 ? 0f : line == 1 ? 5f : line == 2 ? 7f : line == 3 ? 12f : line == 4 ? 17f : 19f;
                default: return 0f;
            }
        }

        /// <summary>Where a line sits between -1 and 1, alternating sides so that a chord is even.</summary>
        static float Place(int line) => (line & 1) == 0 ? -(1f - 0.2f * line) : 1f - 0.2f * (line - 1);

        public void Init(float* lines, float sampleRate)
        {
            fixed (CombFilter* f = &_c0)
                for (int i = 0; i < Lines; i++) f[i].Init(lines + i * CombFilter.BufferLength, sampleRate);
        }

        public void Reset()
        {
            fixed (CombFilter* f = &_c0)
                for (int i = 0; i < Lines; i++) f[i].Reset();
        }

        public void Begin(in ModuleContext c)
        {
            int chord = c.Choice(4);
            fixed (CombFilter* f = &_c0)
                for (int i = 0; i < Lines; i++)
                {
                    float cents = c.To(2) * (i - 2.5f) * 0.4f;
                    f[i].SetBlock(EngineMath.MidiToHz(c.To(0) + Interval(chord, i) + 0.01f * cents), c.To(1), c.To(3), c.fresh);
                }
            _widthFrom = c.fresh ? c.To(5) : _widthTo;
            _widthTo = c.To(5);
        }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            float* x = stackalloc float[EngineLimits.ControlBlockFrames];
            float* gain = stackalloc float[EngineLimits.ControlBlockFrames];
            for (int s = 0; s < n; s++)
            {
                float feedback = CombFilter.MaxFeedback * c.At(1, (step + s + 1) * ModuleContext.InvBlock);
                // Six lines, and resonances of 1 / (1 - k): scaled so that a chord is about as loud as what made it.
                gain[s] = 0.5f * math.sqrt(1f - feedback * feedback);
                x[s] = 0.5f * (left[s] + right[s]);
                left[s] = right[s] = 0f;
            }
            fixed (CombFilter* f = &_c0)
                for (int i = 0; i < Lines; i++)
                {
                    CombFilter comb = f[i];
                    float place = Place(i);
                    for (int s = 0; s < n; s++)
                    {
                        float ramp = (step + s + 1) * ModuleContext.InvBlock;
                        float y = gain[s] * (comb.Next(x[s], ramp) - x[s]);
                        float side = place * (_widthFrom + (_widthTo - _widthFrom) * ramp);
                        left[s] += y * (0.5f - 0.5f * side);
                        right[s] += y * (0.5f + 0.5f * side);
                    }
                    f[i] = comb;
                }
        }
    }
}
