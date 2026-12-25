// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M3) from J. Dattorro, "Effect Design, Part 1:
// Reverberator and Other Filters", JAES 45(9), 1997 [memory]: the plate topology, its line lengths,
// its diffusion coefficients and its output taps. Decay in seconds, size, and the whole-sample
// lengths that keep a resting tank free of interpolation are this project's.

using System.Runtime.CompilerServices;
using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>Cells: decay, damping, size, pre-delay, diffusion, bandwidth, modulation. It hears the mid of its two inputs.</summary>
    unsafe struct PlateModule : IStereoModule
    {
        /// <summary>The paper's sample rate, at which its lengths are given.</summary>
        const float Rate = 29761f;
        public const float MaxPreDelaySeconds = 0.25f, MaxSize = 1.5f;
        const float Excursion = 16f, ModulationHz = 0.8f;
        const float AntiDenormal = 1e-18f;
        const int Diffusers = 4, Tank = 8, Taps = 14;

        // The tank, left half then right: a modulated all-pass, a delay, an all-pass, a delay.
        const int ModulatedL = 0, FirstL = 1, SecondAllPassL = 2, SecondL = 3, ModulatedR = 4, FirstR = 5, SecondAllPassR = 6, SecondR = 7;

        DelayLine _pre;
        DelayLine _in0, _in1, _in2, _in3;
        DelayLine _tank0, _tank1, _tank2, _tank3, _tank4, _tank5, _tank6, _tank7;
        fixed float _from[Tank], _to[Tank];
        fixed float _tapFrom[Taps], _tapTo[Taps];
        float _preFrom, _preTo, _gainFrom, _gainTo;
        float _band, _bandCoefficient, _dampL, _dampR, _dampCoefficient;
        double _phase;
        float _scale, _sampleRate;
        bool _moving;

        static float TankSamples(int i)
        {
            switch (i)
            {
                case ModulatedL: return 672f;
                case FirstL: return 4453f;
                case SecondAllPassL: return 1800f;
                case SecondL: return 3720f;
                case ModulatedR: return 908f;
                case FirstR: return 4217f;
                case SecondAllPassR: return 2656f;
                default: return 3163f;
            }
        }

        static float DiffuserSamples(int i) => i == 0 ? 142f : i == 1 ? 107f : i == 2 ? 379f : 277f;

        /// <summary>The line an output tap reads: seven for the left side, then seven for the right.</summary>
        static int TapLine(int tap)
        {
            switch (tap)
            {
                case 0: case 1: return FirstR;
                case 2: return SecondAllPassR;
                case 3: return SecondR;
                case 4: return FirstL;
                case 5: return SecondAllPassL;
                case 6: return SecondL;
                case 7: case 8: return FirstL;
                case 9: return SecondAllPassL;
                case 10: return SecondL;
                case 11: return FirstR;
                case 12: return SecondAllPassR;
                default: return SecondR;
            }
        }

        static float TapSamples(int tap)
        {
            switch (tap)
            {
                case 0: return 266f;
                case 1: return 2974f;
                case 2: return 1913f;
                case 3: return 1996f;
                case 4: return 1990f;
                case 5: return 187f;
                case 6: return 1066f;
                case 7: return 353f;
                case 8: return 3627f;
                case 9: return 1228f;
                case 10: return 2673f;
                case 11: return 2111f;
                case 12: return 335f;
                default: return 121f;
            }
        }

        static float TapSign(int tap) => tap == 0 || tap == 1 || tap == 3 || tap == 7 || tap == 8 || tap == 10 ? 0.6f : -0.6f;

        static int PreLength(float sampleRate) => DelayLine.LengthFor((int)(MaxPreDelaySeconds * sampleRate) + 4);
        static int DiffuserLength(int i, float sampleRate) => DelayLine.LengthFor((int)(DiffuserSamples(i) * sampleRate / Rate) + 4);
        static int TankLength(int i, float sampleRate) => DelayLine.LengthFor((int)((TankSamples(i) * MaxSize + Excursion) * sampleRate / Rate) + 8);

        public static long LineFloats(float sampleRate)
        {
            long floats = PreLength(sampleRate);
            for (int i = 0; i < Diffusers; i++) floats += DiffuserLength(i, sampleRate);
            for (int i = 0; i < Tank; i++) floats += TankLength(i, sampleRate);
            return floats;
        }

        public void Init(float* lines, float sampleRate)
        {
            _sampleRate = sampleRate;
            _scale = sampleRate / Rate;
            float* p = lines;
            _pre.Init(p, PreLength(sampleRate));
            p += PreLength(sampleRate);
            fixed (DelayLine* d = &_in0)
                for (int i = 0; i < Diffusers; i++)
                {
                    d[i].Init(p, DiffuserLength(i, sampleRate));
                    p += DiffuserLength(i, sampleRate);
                }
            fixed (DelayLine* t = &_tank0)
                for (int i = 0; i < Tank; i++)
                {
                    t[i].Init(p, TankLength(i, sampleRate));
                    p += TankLength(i, sampleRate);
                }
        }

        public void Reset()
        {
            _pre.Clear();
            fixed (DelayLine* d = &_in0)
                for (int i = 0; i < Diffusers; i++) d[i].Clear();
            fixed (DelayLine* t = &_tank0)
                for (int i = 0; i < Tank; i++) t[i].Clear();
            _band = _dampL = _dampR = 0f;
            _phase = 0;
        }

        public void Begin(in ModuleContext c)
        {
            float size = c.To(2);
            float loop = 0f;
            _moving = false;
            for (int i = 0; i < Tank; i++)
            {
                // Whole samples at rest: a read between two samples would dull the tank a little at every turn.
                float to = math.round(TankSamples(i) * _scale * size);
                _from[i] = c.fresh ? to : _to[i];
                _to[i] = to;
                _moving |= _from[i] != to;
                loop += to;
            }
            for (int i = 0; i < Taps; i++)
            {
                float to = math.round(TapSamples(i) * _scale * size);
                _tapFrom[i] = c.fresh ? to : _tapTo[i];
                _tapTo[i] = to;
            }
            // Four multiplications in a turn of the whole tank.
            float gain = math.pow(10f, -3f * 0.25f * loop / (_sampleRate * c.To(0)));
            _gainFrom = c.fresh ? gain : _gainTo;
            _gainTo = gain;
            float pre = c.To(3) * _sampleRate + 1f;
            _preFrom = c.fresh ? pre : _preTo;
            _preTo = pre;
            _bandCoefficient = 1f - math.exp(-2f * math.PI * math.min(c.To(5), 0.49f * _sampleRate) / _sampleRate);
            float damping = c.To(1);
            _dampCoefficient = damping <= 0f ? 1f : 1f - math.exp(-2f * math.PI * math.min(20000f * math.exp2(-5f * damping), 0.49f * _sampleRate) / _sampleRate);
        }

        /// <summary>A Schroeder all-pass of <paramref name="length"/> samples.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float AllPass(ref DelayLine line, float x, float delayed, float g)
        {
            float v = x - g * delayed;
            line.Write(v);
            return delayed + g * v;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        float Out(ref DelayLine line, int i, float ramp) =>
            _moving ? line.Read(_from[i] + (_to[i] - _from[i]) * ramp - 1f) : line.Tap((int)_to[i] - 1);

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            fixed (DelayLine* t = &_tank0)
            {
                int d0 = (int)(DiffuserSamples(0) * _scale) - 1, d1 = (int)(DiffuserSamples(1) * _scale) - 1;
                int d2 = (int)(DiffuserSamples(2) * _scale) - 1, d3 = (int)(DiffuserSamples(3) * _scale) - 1;
                double phaseStep = ModulationHz / _sampleRate;
                for (int s = 0; s < n; s++)
                {
                    float ramp = (step + s + 1) * ModuleContext.InvBlock;
                    _pre.Write(0.5f * (left[s] + right[s]) + AntiDenormal);
                    float x = _pre.Read(_preFrom + (_preTo - _preFrom) * ramp);
                    _band += _bandCoefficient * (x - _band);
                    x = _band;
                    float diffusion = c.At(4, ramp);
                    float g1 = 0.75f * diffusion, g2 = 0.625f * diffusion;
                    x = AllPass(ref _in0, x, _in0.Tap(d0), g1);
                    x = AllPass(ref _in1, x, _in1.Tap(d1), g1);
                    x = AllPass(ref _in2, x, _in2.Tap(d2), g2);
                    x = AllPass(ref _in3, x, _in3.Tap(d3), g2);

                    float gain = _gainFrom + (_gainTo - _gainFrom) * ramp;
                    float second = math.clamp(gain + 0.15f, 0.25f, 0.5f);
                    math.sincos(2f * math.PI * (float)_phase, out float sine, out float cosine);
                    _phase += phaseStep;
                    if (_phase >= 1.0) _phase -= 1.0;
                    float sweep = Excursion * _scale * c.At(6, ramp);

                    // Each half takes the input and the end of the other half.
                    float endL = Out(ref t[SecondL], SecondL, ramp), endR = Out(ref t[SecondR], SecondR, ramp);
                    float inL = x + gain * endR, inR = x + gain * endL;
                    float lengthL = _from[ModulatedL] + (_to[ModulatedL] - _from[ModulatedL]) * ramp, lengthR = _from[ModulatedR] + (_to[ModulatedR] - _from[ModulatedR]) * ramp;

                    float y = AllPass(ref t[ModulatedL], inL, t[ModulatedL].Read(lengthL - 1f + sweep * sine), -0.7f * diffusion);
                    float after = Out(ref t[FirstL], FirstL, ramp);
                    t[FirstL].Write(y);
                    _dampL += _dampCoefficient * (after - _dampL);
                    y = AllPass(ref t[SecondAllPassL], gain * _dampL, Out(ref t[SecondAllPassL], SecondAllPassL, ramp), second * diffusion);
                    t[SecondL].Write(y);

                    y = AllPass(ref t[ModulatedR], inR, t[ModulatedR].Read(lengthR - 1f + sweep * cosine), -0.7f * diffusion);
                    after = Out(ref t[FirstR], FirstR, ramp);
                    t[FirstR].Write(y);
                    _dampR += _dampCoefficient * (after - _dampR);
                    y = AllPass(ref t[SecondAllPassR], gain * _dampR, Out(ref t[SecondAllPassR], SecondAllPassR, ramp), second * diffusion);
                    t[SecondR].Write(y);

                    float outL = 0f, outR = 0f;
                    for (int k = 0; k < Taps; k++)
                    {
                        ref DelayLine line = ref t[TapLine(k)];
                        float tap = _moving ? line.Read(_tapFrom[k] + (_tapTo[k] - _tapFrom[k]) * ramp) : line.Tap((int)_tapTo[k]);
                        if (k < 7) outL += TapSign(k) * tap;
                        else outR += TapSign(k) * tap;
                    }
                    left[s] = outL;
                    right[s] = outR;
                }
            }
        }
    }
}
