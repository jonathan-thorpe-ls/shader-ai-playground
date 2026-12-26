// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.5, M3).

using System.Runtime.CompilerServices;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>An operation as the engine runs it: the program's, and where its memory is from the start of its side's.</summary>
    unsafe struct NativeOp
    {
        public SoundOp op;
        public long state, lines;
        public long lineCount;
    }

    /// <summary>
    /// What an operation sees while it runs: the values and memory of its side, the buffers, and the
    /// moment. The notes and the shared side run the same operations with another of these.
    /// </summary>
    unsafe struct GraphRun
    {
        public const int Block = EngineLimits.ControlBlockFrames;

        public float sampleRate, updateRate, beatSeconds, tempo;
        /// <summary>The cells, then the shared outputs.</summary>
        public float* shared;
        /// <summary>The note's values; null on the shared side.</summary>
        public float* note;
        /// <summary>Where this side's operations write their values.</summary>
        public float* outputs;
        public int* args;
        public float* numbers;
        public PlayedShape* shapes;
        public WavetableDescriptor* tables;
        public int tableCount;
        public SampleDescriptor* samples;
        public int sampleCount;

        public byte* states;
        public float* lines;
        public float* buffers;
        /// <summary>Two a sounding operation: how loud its outputs were since they were last read. Null while no one looks.</summary>
        public float* levels;

        /// <summary>The first control update since the start.</summary>
        public bool fresh;
        /// <summary>What a note's stage factors are, and whether any is not 0.</summary>
        public fixed float factors[GraphLayout.Factors];
        public bool factorsOn, factorsChanged;
        public float peakFactor;

        // Where the notes are added together: the shared buffers, from this frame of them.
        public float* mixes;
        /// <summary>The note's level: its Level destination, and its gate where no envelope shapes it.</summary>
        public float levelFrom, levelTo;
        public bool fading;
        public int fadeRemaining;
        public float inverseFade;
        public float peak;
        public float pan;

        // The sound the whole graph is applied to, and what is heard.
        public float* inLeft, inRight, outLeft, outRight;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Value(in SoundOp op, int k)
        {
            int at = args[op.args + k];
            return at < 0 ? note[~at] : shared[at];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float* Buffer(int index) => buffers + index * Block;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T* State<T>(in NativeOp n) where T : unmanaged => (T*)(states + n.state);
    }

    /// <summary>A gate as a value: above 0 while on, and another number at each start, so that a start is seen even when the gate never went off.</summary>
    struct GateReader
    {
        float _last;

        public void Reset() => _last = 0f;

        public void Read(float gate, out bool started, out bool ended)
        {
            started = math.abs(gate) != math.abs(_last) && gate != 0f;
            ended = gate <= 0f && (_last > 0f || started);
            _last = gate;
        }
    }

    /// <summary>Makes the value a <see cref="GateReader"/> reads.</summary>
    struct GateWriter
    {
        float _count;
        bool _on;

        public void Reset()
        {
            _count = 0f;
            _on = false;
        }

        public float Next(bool on, bool again = false)
        {
            // Back to 1 long before a float stops counting.
            if (on && (!_on || again)) _count = _count >= 1000000f ? 1f : _count + 1f;
            _on = on;
            return on ? _count : -_count;
        }
    }
}
