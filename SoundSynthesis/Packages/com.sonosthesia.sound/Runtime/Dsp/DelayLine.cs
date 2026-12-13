// SPDX-License-Identifier: MIT
//
// Circular delay line with fractional reads by four-point cubic Hermite (Catmull-Rom)
// interpolation, the standard fractional delay described in J. Dattorro, "Effect Design, Part 2:
// Delay-Line Modulation and Chorus", J. Audio Eng. Soc. 45(10), 1997, §2, and in T. I. Laakso et
// al., "Splitting the Unit Delay", IEEE Signal Processing Magazine 13(1), 1996. Catmull-Rom
// reproduces straight lines exactly, so the centroid of an interpolated impulse is the requested
// delay, and a whole delay returns the stored sample unchanged.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// A delay line over memory the caller owns (a power-of-two number of floats). <see cref="Write"/>
    /// stores the newest sample; <see cref="Tap"/>(0) is that newest sample, <see cref="Tap"/>(d)
    /// the one written d writes earlier. Allocates nothing.
    /// </summary>
    public unsafe struct DelayLine
    {
        float* _buffer;
        int _mask;
        int _write;

        public int Length => _mask + 1;

        /// <summary>The power-of-two length that holds delays up to <paramref name="maxDelaySamples"/> with interpolation margin.</summary>
        public static int LengthFor(int maxDelaySamples) => math.ceilpow2(math.max(4, maxDelaySamples + 4));

        /// <param name="buffer">At least <paramref name="length"/> floats.</param>
        /// <param name="length">A power of two, from <see cref="LengthFor"/>.</param>
        public void Init(float* buffer, int length)
        {
            _buffer = buffer;
            _mask = length - 1;
            Clear();
        }

        public void Clear()
        {
            for (int i = 0; i <= _mask; i++) _buffer[i] = 0f;
            _write = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Write(float x)
        {
            _buffer[_write] = x;
            _write = (_write + 1) & _mask;
        }

        /// <summary>The sample written <paramref name="delay"/> writes before the newest (0 is the newest).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Tap(int delay) => _buffer[(_write - 1 - delay) & _mask];

        /// <summary>
        /// The signal <paramref name="delay"/> samples before the newest, interpolated; clamped to
        /// [1, <see cref="Length"/> - 3] so the four points exist.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Read(float delay)
        {
            delay = math.clamp(delay, 1f, _mask - 2);
            int i = (int)delay;
            float f = delay - i;
            float y0 = Tap(i - 1), y1 = Tap(i), y2 = Tap(i + 1), y3 = Tap(i + 2);
            float c1 = 0.5f * (y2 - y0);
            float c2 = y0 - 2.5f * y1 + 2f * y2 - 0.5f * y3;
            float c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
            return ((c3 * f + c2) * f + c1) * f + y1;
        }
    }
}
