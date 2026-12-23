// SPDX-License-Identifier: MIT

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The conversions every engine shares. The golden renders hold their results bit for bit: an
    /// expression written another way, however equal on paper, can change them.
    /// </summary>
    public static class EngineMath
    {
        public static float DbToGain(float db) => math.pow(10f, db * 0.05f);

        public static float MidiToHz(float pitch) => 440f * math.exp2((pitch - 69f) * (1f / 12f));

        /// <summary>
        /// Balance law (phase 2 plan §7.7): both gains are 1 at the centre; towards a side, the
        /// other channel falls linearly to 0 at the far end. <paramref name="pan"/> is clamped to -1..1.
        /// </summary>
        public static void PanGains(float pan, out float left, out float right)
        {
            pan = math.clamp(pan, -1f, 1f);
            left = math.min(1f, 1f - pan);
            right = math.min(1f, 1f + pan);
        }

        /// <summary>
        /// Where unison voice <paramref name="k"/> of <paramref name="n"/> sits, -1..1: its detune is
        /// this times the detune setting and its pan offset this times the spread. 0 for one voice.
        /// </summary>
        public static float UnisonFactor(int k, int n) => n <= 1 ? 0f : 2f * k / (n - 1) - 1f;

        /// <summary>
        /// Control updates a ramp of <paramref name="rampFrames"/> lasts: its length rounded up to whole
        /// control blocks, one at least, so a ramp of 0 is in force at the next control update
        /// (phase 4 plan §5.2).
        /// </summary>
        public static int RampUpdates(float rampFrames)
        {
            if (!(rampFrames > EngineLimits.ControlBlockFrames)) return 1;
            return (int)math.min(1 << 20, math.ceil(rampFrames * (1f / EngineLimits.ControlBlockFrames)));
        }
    }
}
