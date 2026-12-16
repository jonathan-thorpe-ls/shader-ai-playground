// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.5, M8).

using System;
using Unity.Mathematics;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// How a swarm body's place and speed become its voice's four offsets (phase 4 plan §5.5):
    /// x to pan, height to pitch, depth to level (far is quiet), speed to cutoff. Positions are
    /// relative to the centre of the box the bodies move in, whose half-extents are
    /// <see cref="VoiceSwarmTrajectory.Extent"/>. The ranges are fields: the owner tunes them by ear.
    /// </summary>
    [Serializable]
    public struct SwarmMapping
    {
        [Tooltip("Pan at the sides of the box, 0..1.")]
        public float panRange;
        [Tooltip("Semitones of pitch offset at the top of the box (the bottom gives the opposite).")]
        public float pitchSemitones;
        [Tooltip("Level offset at the back of the box, -1..0; the front is 0.")]
        public float farLevel;
        [Tooltip("Octaves of cutoff offset at full speed; still is 0.")]
        public float cutoffOctaves;
        [Tooltip("Speed, in metres per second, that gives the full cutoff offset.")]
        public float fullSpeed;

        public static SwarmMapping Default => new SwarmMapping
        {
            panRange = 1f,
            pitchSemitones = 5f,
            farLevel = -0.7f,
            cutoffOctaves = 3f,
            fullSpeed = 3f,
        };

        /// <summary>The offsets of a body at <paramref name="position"/> (from the box's centre) moving at <paramref name="speed"/> metres per second.</summary>
        public SwarmOffsets Map(float3 position, float speed)
        {
            float3 e = VoiceSwarmTrajectory.Extent;
            return new SwarmOffsets
            {
                pan = math.clamp(panRange * position.x / e.x, -1f, 1f),
                pitch = pitchSemitones * math.clamp(position.y / e.y, -1f, 1f),
                level = farLevel * math.saturate((position.z / e.z + 1f) * 0.5f),
                cutoff = cutoffOctaves * math.saturate(fullSpeed > 0f ? speed / fullSpeed : 0f),
            };
        }
    }
}
