// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.2, M4), on phase 4's bank of modes, with the
// mode ratios of the scraped resonator (a string's, a free bar's, a plate's).

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Three resonating bodies of eight modes each, one on the left, one in the middle, one on the
    /// right. Cells: size, decay, brightness, shape, spread (how far the outer two differ in size
    /// from the middle one), drive.
    /// </summary>
    unsafe struct BodiesModule : IStereoModule
    {
        const int Bodies = 3, ModesEach = 8, Modes = Bodies * ModesEach;

        ModalBank _bank;
        fixed float _held[4];
        float _driveFrom, _driveTo;

        public static long LineFloats(float sampleRate) => 4L * ModalBank.Float4sFor(Modes, 1) + 4;

        public void Init(float* lines, float sampleRate)
        {
            // The bank wants its float4s on a 16-byte boundary, which the slot's memory is.
            _bank.Init((float4*)lines, Modes, 1, sampleRate);
            for (int body = 0; body < Bodies; body++)
            {
                EngineMath.PanGains(0.8f * (body - 1), out float left, out float right);
                for (int k = 0; k < ModesEach; k++)
                {
                    int mode = body * ModesEach + k;
                    _bank.SetPan(mode, left, right);
                    // Struck off its middle, so that no mode is silent and they do not all add.
                    _bank.SetWeight(0, mode, (k & 1) == 0 ? 1f : -1f);
                }
            }
        }

        public void Reset()
        {
            _bank.Reset();
            for (int i = 0; i < 4; i++) _held[i] = float.NaN;
        }

        /// <summary>Ratios to the first mode: of a string, of a bar free at both ends, and of a supported plate of sides 1 and 1.3.</summary>
        static float Ratio(int shape, int k)
        {
            if (shape == 0) return k + 1f;
            if (shape == 1)
            {
                switch (k)
                {
                    case 0: return 1f;
                    case 1: return 2.7565f;
                    case 2: return 5.4039f;
                    case 3: return 8.9330f;
                    case 4: return 13.3443f;
                    case 5: return 18.6379f;
                    case 6: return 24.8138f;
                    default: return 31.8718f;
                }
            }
            switch (k)
            {
                case 0: return 1f;
                case 1: return 2.1152f;
                case 2: return 2.8848f;
                case 3: return 3.9740f;
                case 4: return 4.0000f;
                case 5: return 5.8587f;
                case 6: return 6.0260f;
                default: return 6.5762f;
            }
        }

        public void Begin(in ModuleContext c)
        {
            // Worked out here and not at each sample: an exp2 in a loop is not the same number in a vector as alone.
            _driveFrom = 0.5f * math.exp2(4f * c.from[5]);
            _driveTo = 0.5f * math.exp2(4f * c.to[5]);
            int shape = c.Choice(3);
            float hz = c.To(0), decay = c.To(1), brightness = c.To(2), spread = c.To(4);
            if (hz == _held[0] && decay == _held[1] && brightness == _held[2] && spread == _held[3]) return;
            _held[0] = hz;
            _held[1] = decay;
            _held[2] = brightness;
            _held[3] = spread;
            for (int body = 0; body < Bodies; body++)
            {
                float first = hz * math.exp2(spread * (body - 1));
                for (int k = 0; k < ModesEach; k++)
                {
                    float ratio = Ratio(shape, k);
                    // Higher modes ring shorter and, away from full brightness, softer.
                    float ring = math.max(0.005f, decay / math.sqrt(ratio));
                    float level = math.pow(ratio, -1.5f * (1f - brightness));
                    // A mode driven at its own frequency rises to its ring over 13.8: held to a like level at any decay.
                    float gain = level * math.min(1f, 9f / math.sqrt(ring * c.sampleRate)) * 0.17f;
                    _bank.SetMode(body * ModesEach + k, first * ratio, ring, gain);
                }
            }
        }

        public void Process(in ModuleContext c, float* left, float* right, int step, int n)
        {
            float* x = stackalloc float[EngineLimits.ControlBlockFrames];
            for (int s = 0; s < n; s++)
            {
                float drive = _driveFrom + (_driveTo - _driveFrom) * ((step + s + 1) * ModuleContext.InvBlock);
                x[s] = LadderFilter.Tanh(drive * (left[s] + right[s]));
            }
            _bank.Process(x, n, left, right, n);
        }
    }
}
