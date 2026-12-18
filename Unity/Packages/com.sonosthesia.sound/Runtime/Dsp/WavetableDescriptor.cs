// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2).

namespace Sonosthesia.Sound.Dsp
{
    /// <summary>
    /// Where a wavetable's samples are, for the audio thread (phase 5 plan §5.2): native memory laid
    /// out level by level, frame by frame, <see cref="FrameSize"/> samples a cycle (the layout of
    /// <c>WavetableData</c>). Written whole on the main thread before any event names it, and never
    /// rewritten while an instance can read it. A descriptor with no samples is empty: an oscillator
    /// reading it outputs 0.
    /// </summary>
    public unsafe struct WavetableDescriptor
    {
        public const int FrameSize = 2048;
        public const int FrameMask = FrameSize - 1;
        public const int LevelCount = 11;

        public float* samples;
        public int frameCount;

        public bool IsEmpty => samples == null || frameCount <= 0;

        /// <summary>The first sample of a frame's cycle at a level.</summary>
        public float* Cycle(int level, int frame) => samples + (level * frameCount + frame) * FrameSize;
    }
}
