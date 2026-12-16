// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.3 and §5.5, M4; used by the VoiceSwarm scene, M8).

using Sonosthesia.Sound.Engine;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>The four offsets a swarm voice streams, in the units of the per-voice offsets (Design §2.11).</summary>
    public struct SwarmOffsets
    {
        /// <summary>Semitones.</summary>
        public float pitch;
        /// <summary>Octaves.</summary>
        public float cutoff;
        /// <summary>Gain offset, -1..0.</summary>
        public float level;
        /// <summary>-1..1.</summary>
        public float pan;
    }

    /// <summary>
    /// Six voices moving on slow Lissajous paths (phase 4, M4): each voice's position and
    /// velocity at a time, and the offsets they give through <see cref="SwarmMapping"/> (x is
    /// pan, height is pitch, depth is level, speed is cutoff; M8). A pure function of the voice
    /// and the time, so the tests and the <c>VoiceSwarm</c> scene (M8) move the same way.
    /// </summary>
    public static class VoiceSwarmTrajectory
    {
        public const int Voices = 6;
        /// <summary>The half-extents of the space the voices move in, in metres.</summary>
        public static readonly float3 Extent = new float3(3f, 1.5f, 1.5f);

        /// <summary>The note each voice holds: a minor-seventh chord over two octaves from C3.</summary>
        public static float BaseNote(int voice)
        {
            switch (voice)
            {
                case 0: return 48f;
                case 1: return 51f;
                case 2: return 55f;
                case 3: return 58f;
                case 4: return 60f;
                default: return 63f;
            }
        }

        static float3 Frequencies(int voice) => new float3(0.11f + 0.037f * voice, 0.17f + 0.029f * voice, 0.23f + 0.041f * voice);
        static float3 Phases(int voice) => new float3(1.3f * voice, 0.7f + 2.1f * voice, 2.9f + 0.9f * voice);

        /// <summary>A voice's position at <paramref name="seconds"/>, within <see cref="Extent"/>.</summary>
        public static float3 Position(int voice, double seconds)
        {
            float3 f = Frequencies(voice), phase = Phases(voice);
            double t = seconds;
            return Extent * new float3(
                (float)math.sin(2.0 * math.PI_DBL * f.x * t + phase.x),
                (float)math.sin(2.0 * math.PI_DBL * f.y * t + phase.y),
                (float)math.sin(2.0 * math.PI_DBL * f.z * t + phase.z));
        }

        /// <summary>A voice's velocity at <paramref name="seconds"/>, in metres per second: the derivative of <see cref="Position"/>.</summary>
        public static float3 Velocity(int voice, double seconds)
        {
            float3 f = Frequencies(voice), phase = Phases(voice);
            double wx = 2.0 * math.PI_DBL * f.x, wy = 2.0 * math.PI_DBL * f.y, wz = 2.0 * math.PI_DBL * f.z;
            return Extent * new float3(
                (float)(wx * math.cos(wx * seconds + phase.x)),
                (float)(wy * math.cos(wy * seconds + phase.y)),
                (float)(wz * math.cos(wz * seconds + phase.z)));
        }

        /// <summary>The offsets of a voice at <paramref name="seconds"/>, through the default mapping (M8).</summary>
        public static SwarmOffsets Offsets(int voice, double seconds) =>
            SwarmMapping.Default.Map(Position(voice, seconds), math.length(Velocity(voice, seconds)));

        /// <summary>The four destinations a swarm voice streams, in the order of <see cref="Value"/>.</summary>
        public static readonly ModDestination[] Destinations = { ModDestination.Pitch, ModDestination.Cutoff, ModDestination.Level, ModDestination.Pan };

        public static float Value(in SwarmOffsets o, int k) => k == 0 ? o.pitch : k == 1 ? o.cutoff : k == 2 ? o.level : o.pan;
    }
}
