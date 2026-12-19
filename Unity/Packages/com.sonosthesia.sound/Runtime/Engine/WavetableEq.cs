// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.6 and D10, M9): the wavetable synthesizer's
// three-band EQ after its effects, built from the M5 `Biquad` sections (the RBJ cookbook). The
// corner frequencies and the peak's Q are this project's choice; the plan left them open.

using System.Runtime.CompilerServices;
using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// A stereo three-band EQ: a low shelf at <see cref="LowHz"/>, a peak at a chosen frequency
    /// (Q <see cref="MidQ"/>) and a high shelf at <see cref="HighHz"/>, each with a gain in dB, in
    /// series. Coefficients are computed only when a value changes; they change at control-block
    /// boundaries while a gain or the frequency moves (each moves over its 20 ms smoothing).
    /// </summary>
    public struct WavetableEq
    {
        public const float LowHz = 200f;
        public const float HighHz = 4000f;
        public const float MidQ = 0.7f;

        Biquad _lowL, _lowR, _midL, _midR, _highL, _highR;
        float _low, _midHz, _mid, _high;
        bool _set;

        public void Reset()
        {
            _lowL.Reset();
            _lowR.Reset();
            _midL.Reset();
            _midR.Reset();
            _highL.Reset();
            _highR.Reset();
        }

        /// <summary>The bands' gains in dB and the peak's frequency; recomputes only what changed.</summary>
        public void Set(float sampleRate, float lowDb, float midHz, float midDb, float highDb)
        {
            if (!_set || lowDb != _low)
            {
                _lowL.Set(BiquadMode.LowShelf, sampleRate, LowHz, lowDb);
                _lowR.Set(BiquadMode.LowShelf, sampleRate, LowHz, lowDb);
                _low = lowDb;
            }
            if (!_set || midHz != _midHz || midDb != _mid)
            {
                _midL.Set(BiquadMode.Peak, sampleRate, midHz, midDb, MidQ);
                _midR.Set(BiquadMode.Peak, sampleRate, midHz, midDb, MidQ);
                _midHz = midHz;
                _mid = midDb;
            }
            if (!_set || highDb != _high)
            {
                _highL.Set(BiquadMode.HighShelf, sampleRate, HighHz, highDb);
                _highR.Set(BiquadMode.HighShelf, sampleRate, HighHz, highDb);
                _high = highDb;
            }
            _set = true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Next(ref float left, ref float right)
        {
            left = _highL.Next(_midL.Next(_lowL.Next(left)));
            right = _highR.Next(_midR.Next(_lowR.Next(right)));
        }
    }
}
