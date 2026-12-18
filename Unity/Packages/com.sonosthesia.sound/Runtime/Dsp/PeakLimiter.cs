// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.5, M10): a textbook stereo-linked peak
// limiter with instant attack, no look-ahead, and an exponential release.

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Stereo-linked peak limiter with instant attack and no look-ahead, so it adds no latency.
    /// Per frame the gain needed is <c>min(1, ceiling / max(|L|, |R|))</c>; when it is below the
    /// current gain the gain drops to it at once, otherwise the gain rises back towards 1 with
    /// the release time constant. While the signal stays at or under the ceiling the gain is
    /// exactly 1 and the samples are untouched, so the output is bit-identical to no limiter.
    /// A hard transient is flattened at the ceiling (some distortion, no overshoot).
    /// </summary>
    public struct PeakLimiter
    {
        public const float DefaultCeilingDb = -1f;
        public const float DefaultReleaseSeconds = 0.1f;
        /// <summary>Below this reduction the release snaps the gain to exactly 1.</summary>
        const float Snap = 1e-6f;

        float _ceiling;
        float _release;
        float _gain;
        // 1 - gain, kept as its own state: decaying the gain itself towards 1 stalls about 1.4e-4
        // short of it, where one step of the release is smaller than half a float step near 1.
        float _reduction;
        float _lowest;
        long _limitedFrames;

        public float Ceiling => _ceiling;
        /// <summary>The gain applied to the last frame (1 when not limiting).</summary>
        public float Gain => _gain;
        /// <summary>The lowest gain since <see cref="ResetStatistics"/>.</summary>
        public float LowestGain => _lowest;
        /// <summary>Frames whose gain was below 1 since <see cref="ResetStatistics"/>.</summary>
        public long LimitedFrames => _limitedFrames;

        public void Init(float sampleRate, float ceilingDb = DefaultCeilingDb, float releaseSeconds = DefaultReleaseSeconds)
        {
            _ceiling = math.pow(10f, ceilingDb * 0.05f);
            // One-pole release: the distance to 1 falls by 1/e every releaseSeconds.
            _release = math.exp(-1f / math.max(1f, releaseSeconds * sampleRate));
            _gain = 1f;
            _reduction = 0f;
            ResetStatistics();
        }

        /// <summary>
        /// For tests of a host's safety stage (phase 5, M10): the gain becomes minus infinity, so
        /// every frame is multiplied by it and the output is not finite until <see cref="Reset"/>
        /// (a NaN gain would not do: every comparison with it is false, so it is never applied).
        /// </summary>
        public void PoisonForTest() => _gain = float.NegativeInfinity;

        public void Reset()
        {
            _gain = 1f;
            _reduction = 0f;
        }

        public void ResetStatistics()
        {
            _lowest = 1f;
            _limitedFrames = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Next(ref float left, ref float right)
        {
            float peak = math.max(math.abs(left), math.abs(right));
            float needed = peak > _ceiling ? _ceiling / peak : 1f;
            if (needed < _gain)
            {
                _gain = needed;
                _reduction = 1f - needed;
            }
            else if (_reduction > 0f)
            {
                _reduction *= _release;
                if (_reduction < Snap) _reduction = 0f;
                _gain = 1f - _reduction;
                // The release must not let a frame through above the ceiling.
                if (needed < _gain)
                {
                    _gain = needed;
                    _reduction = 1f - needed;
                }
            }
            if (_gain < 1f)
            {
                left *= _gain;
                right *= _gain;
                _limitedFrames++;
                if (_gain < _lowest) _lowest = _gain;
            }
        }

        /// <summary>Limits <paramref name="count"/> frames in place.</summary>
        public unsafe void Process(float* left, float* right, int count)
        {
            for (int i = 0; i < count; i++) Next(ref left[i], ref right[i]);
        }
    }
}
