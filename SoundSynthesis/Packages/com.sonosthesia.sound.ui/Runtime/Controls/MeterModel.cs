// SPDX-License-Identifier: MIT

using System;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Behaviour of a <see cref="Meter"/> without a visual element (phase 2 plan §7.3), per
    /// channel: the level jumps up to a new peak and falls at <see cref="FallDbPerSecond"/>; the
    /// hold marks the highest recent peak for <see cref="HoldSeconds"/>, then falls the same way.
    /// The clip lamp lights when the clamp count rises (or a peak reaches full scale) and stays
    /// lit until <see cref="ResetClip"/>. Levels are in dB from <see cref="FloorDb"/> to 0.
    /// </summary>
    public sealed class MeterModel
    {
        public const float FloorDb = -60f;
        public const float FallDbPerSecond = 24f;
        public const float HoldSeconds = 1.5f;
        public const int MaxChannels = 2;

        readonly float[] _level = { FloorDb, FloorDb };
        readonly float[] _hold = { FloorDb, FloorDb };
        readonly float[] _holdAge = new float[MaxChannels];
        long _clamped = -1;

        public bool Clip { get; private set; }

        public float LevelDb(int channel) => _level[channel];
        public float HoldDb(int channel) => _hold[channel];

        /// <summary>0 at the floor, 1 at full scale.</summary>
        public static float Position(float db) => Math.Max(0f, Math.Min(1f, (db - FloorDb) / -FloorDb));

        public static float ToDb(float peak) =>
            peak <= 0f ? FloorDb : Math.Max(FloorDb, Math.Min(0f, 20f * (float)Math.Log10(peak)));

        /// <summary>
        /// Takes the peaks since the last call and the total clamp count, <paramref name="seconds"/>
        /// after the last call. The first call only learns the clamp count.
        /// </summary>
        public void Feed(float peakLeft, float peakRight, long clampedSamples, float seconds)
        {
            Channel(0, peakLeft, seconds);
            Channel(1, peakRight, seconds);
            if ((_clamped >= 0 && clampedSamples > _clamped) || peakLeft >= 1f || peakRight >= 1f) Clip = true;
            _clamped = clampedSamples;
        }

        void Channel(int c, float peak, float seconds)
        {
            float db = ToDb(peak);
            float fall = FallDbPerSecond * Math.Max(0f, seconds);
            _level[c] = Math.Max(db, Math.Max(FloorDb, _level[c] - fall));
            _holdAge[c] += Math.Max(0f, seconds);
            if (db >= _hold[c])
            {
                _hold[c] = db;
                _holdAge[c] = 0f;
            }
            else if (_holdAge[c] > HoldSeconds)
            {
                _hold[c] = Math.Max(_level[c], Math.Max(FloorDb, _hold[c] - fall));
            }
        }

        public void ResetClip() => Clip = false;
    }
}
