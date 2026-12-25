// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.1, M2).

using System.Runtime.CompilerServices;
using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// What a module sees of the outside, for one control block: the sample rate, the beat, a
    /// source's note, and its eight cells, each with the value it leaves and the value it reaches at the block's last
    /// sample. A module does not know which instrument, slot or host it runs in.
    /// </summary>
    public unsafe struct ModuleContext
    {
        public const int CellCount = 8;
        /// <summary>One over the frames of a control block: the step of a ramp.</summary>
        public const float InvBlock = 1f / EngineLimits.ControlBlockFrames;

        public float sampleRate;
        /// <summary>Seconds in a beat, for a module whose times can be counted in beats.</summary>
        public float beatSeconds;

        // What a source needs besides (M8); an effect reads none of it.
        /// <summary>The frequency of the note at the end of the block, its bends and its channel's interval counted.</summary>
        public float hz;
        /// <summary>The instrument's wavetables, null for none.</summary>
        public WavetableDescriptor* tables;
        public int tableCount;
        /// <summary>The instrument's samples, null for none.</summary>
        public SampleDescriptor* samples;
        public int sampleCount;
        /// <summary>How much of the modulation input is used, 0 to 1, at both ends of the block, and the frequency of what arrives there.</summary>
        public float modFrom, modTo, modHz;

        /// <summary>The mix of an insert that mixes its own dry part, at both ends of the block (<see cref="ModuleCatalogue.MixesItself"/>).</summary>
        public float mixFrom, mixTo;

        /// <summary>Set in <c>Begin</c> for the first block after a reset: whatever a module eases on its own starts where it should be.</summary>
        public bool fresh;
        public fixed float from[CellCount];
        public fixed float to[CellCount];

        /// <summary>The value a cell reaches at the end of the block.</summary>
        public float To(int cell) => to[cell];

        /// <summary>A cell at <paramref name="ramp"/> (0 to 1] of the block.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float At(int cell, float ramp) => from[cell] + (to[cell] - from[cell]) * ramp;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float MixAt(float ramp) => mixFrom + (mixTo - mixFrom) * ramp;

        /// <summary>A sample of the instrument; an empty one for a slot that holds none.</summary>
        public SampleDescriptor Sample(int slot) => samples != null && (uint)slot < (uint)sampleCount ? samples[slot] : default;

        /// <summary>A cell that holds a choice or a switch, as a whole number.</summary>
        public int Choice(int cell) => (int)math.round(to[cell]);
    }

    /// <summary>
    /// A module with two channels in and two out, which it writes over its input: every effect.
    /// Unmanaged and called through a switch of <see cref="ModuleCatalogue"/>, never through the
    /// interface, which only keeps their signatures the same.
    /// </summary>
    unsafe interface IStereoModule
    {
        /// <param name="lines">Memory of <see cref="ModuleCatalogue.LineFloats"/> floats; not cleared.</param>
        void Init(float* lines, float sampleRate);

        /// <summary>Silence: the state of a new instance.</summary>
        void Reset();

        /// <summary>The control update, before the first sample of a control block.</summary>
        void Begin(in ModuleContext c);

        /// <summary>
        /// <paramref name="n"/> frames in place, from sample <paramref name="step"/> of the control
        /// block. A host may cut a block into any pieces: the sound is the same.
        /// </summary>
        void Process(in ModuleContext c, float* left, float* right, int step, int n);
    }

    /// <summary>
    /// A module that makes a sound of its own, on one channel, for a note (phase 8, M8). Called as
    /// <see cref="IStereoModule"/> is.
    /// </summary>
    unsafe interface ISourceModule
    {
        /// <param name="lines">Memory of <see cref="ModuleCatalogue.LineFloats"/> floats; not cleared.</param>
        void Init(float* lines, float sampleRate);

        /// <summary>The start of a note. The same seed gives the same sound.</summary>
        void Reset(uint seed);

        /// <summary>The control update, before the first sample of a control block.</summary>
        void Begin(in ModuleContext c);

        /// <summary>
        /// <paramref name="n"/> frames written over <paramref name="output"/>, from sample
        /// <paramref name="step"/> of the control block. <paramref name="mod"/> holds what modulates
        /// the source, sample by sample, or is null: it moves the phase by up to a cycle where there
        /// is one, and otherwise multiplies.
        /// </summary>
        void Process(in ModuleContext c, float* mod, float* output, int step, int n);
    }

    /// <summary>
    /// A module that changes a sound on one channel, in place (phase 8, M9). Called as
    /// <see cref="IStereoModule"/> is. After the notes are summed there is no note, and <c>hz</c> is 0.
    /// </summary>
    unsafe interface IInsertModule
    {
        /// <param name="lines">Memory of <see cref="ModuleCatalogue.InsertLineFloats"/> floats; not cleared.</param>
        void Init(float* lines, float sampleRate);
        void Reset();
        void Begin(in ModuleContext c);
        void Process(in ModuleContext c, float* x, int step, int n);
    }
}
