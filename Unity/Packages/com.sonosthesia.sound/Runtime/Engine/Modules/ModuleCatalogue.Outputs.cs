// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.1 and §5.5, M10).

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// What a place after the notes can hold: an effect, or an insert run once for each side. The
    /// effects come first in its list; both kinds grow at their end, so a patch names a module and
    /// not its place.
    /// </summary>
    public static unsafe partial class ModuleCatalogue
    {
        public const int OutputCount = EffectCount + InsertCount;
        /// <summary>What a whole route is on a cell that moves by octaves.</summary>
        public const float OctavesOfARoute = 8f;

        public static bool IsEffect(ModuleType type) => type > ModuleType.Off && type <= LastEffect;
        public static bool IsOutput(ModuleType type) => IsEffect(type) || IsInsert(type);

        /// <summary>An effect or an insert by its place in the list, which starts with <see cref="ModuleType.Off"/>.</summary>
        public static ModuleType OutputAt(int index) => index <= 0 ? ModuleType.Off : index <= EffectCount ? (ModuleType)index : InsertAt(index - EffectCount);
        public static int OutputIndex(ModuleType type) => IsEffect(type) ? (int)type : IsInsert(type) ? EffectCount + InsertIndex(type) : 0;

        /// <summary>Whether what moves a cell multiplies it: a frequency, a ratio, a time, whose range spans more than twenty times its least.</summary>
        public static bool MovesByOctaves(in ParamSpec spec) => spec.min > 0f && spec.max >= 20f * spec.min;

        /// <summary>The bytes from one side's insert to the other's.</summary>
        static int SideStride => (LargestInsertState() + 15) & ~15;

        /// <summary>State and lines enough for whatever a stereo place can hold.</summary>
        public static int LargestOutputState() => math.max(LargestState(), 2 * SideStride);
        public static long LongestOutputLines(float sampleRate) => math.max(LongestLines(sampleRate), 2 * LongestInsertLines());

        internal static void InitOutput(ModuleType type, void* state, float* lines, float sampleRate)
        {
            if (!IsInsert(type))
            {
                Init(type, state, lines, sampleRate);
                return;
            }
            InitInsert(type, state, lines, sampleRate);
            InitInsert(type, (byte*)state + SideStride, lines + InsertLineFloats(type), sampleRate);
        }

        internal static void ResetOutput(ModuleType type, void* state)
        {
            if (!IsInsert(type))
            {
                Reset(type, state);
                return;
            }
            ResetInsert(type, state);
            ResetInsert(type, (byte*)state + SideStride);
        }

        internal static void BeginOutput(ModuleType type, void* state, in ModuleContext c)
        {
            if (!IsInsert(type))
            {
                Begin(type, state, c);
                return;
            }
            BeginInsert(type, state, c);
            BeginInsert(type, (byte*)state + SideStride, c);
        }

        internal static void ProcessOutput(ModuleType type, void* state, in ModuleContext c, float* left, float* right, int step, int n)
        {
            if (!IsInsert(type))
            {
                Process(type, state, c, left, right, step, n);
                return;
            }
            ProcessInsert(type, state, c, left, step, n);
            ProcessInsert(type, (byte*)state + SideStride, c, right, step, n);
        }
    }
}
