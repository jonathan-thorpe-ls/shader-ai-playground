// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M18: the Orbits environment's mapping).

using System;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// How a body of <see cref="Orbits"/> plays its voice (phase 5 plan §5.14): its distance to the
    /// home attractor to pitch (nearer is higher), its speed to table position and cutoff, its
    /// acceleration to level and warp (a quiet body that brightens at a close pass, never louder
    /// than its patch: rule 6), the nearness of another body to phase modulation; an impact's
    /// impulse to a strike's strength. Starting values for the owner to tune (plan §7).
    /// </summary>
    [Serializable]
    public struct OrbitsMapping
    {
        [Tooltip("Distance to the home attractor, in metres, at which the pitch is highest.")]
        public float nearDistance;
        [Tooltip("Distance at which the pitch is lowest.")]
        public float farDistance;
        [Tooltip("Semitones above and below the body's note, at the near and far distances.")]
        public float pitchRange;
        [Tooltip("Speed, in m/s, that gives the full position and cutoff offsets.")]
        public float fullSpeed;
        [Tooltip("Table position offset at full speed (a whole table per 1).")]
        public float positionRange;
        [Tooltip("Octaves of cutoff at full speed.")]
        public float cutoffOctaves;
        [Tooltip("Acceleration, in m/s², that gives the full level and warp.")]
        public float fullAcceleration;
        [Tooltip("Level offset with no acceleration (the voice's level times 1 + this).")]
        public float quietLevel;
        [Tooltip("Oscillator 1's warp offset at full acceleration.")]
        public float warpRange;
        [Tooltip("Distance to another body, in metres, under which phase modulation starts.")]
        public float nearBody;
        [Tooltip("Phase modulation amount when two bodies touch.")]
        public float phaseRange;
        [Tooltip("Impulse, in N·s, of a full-strength strike.")]
        public float fullImpulse;
        [Tooltip("Impulses under this strike nothing.")]
        public float minImpulse;

        public static OrbitsMapping Default => new OrbitsMapping
        {
            nearDistance = 0.4f,
            farDistance = 5f,
            pitchRange = 7f,
            fullSpeed = 2.5f,
            positionRange = 0.5f,
            cutoffOctaves = 2f,
            fullAcceleration = 12f,
            quietLevel = -0.5f,
            warpRange = 0.4f,
            nearBody = 1f,
            phaseRange = 0.5f,
            fullImpulse = 0.6f,
            minImpulse = 0.02f,
        };

        /// <summary>Semitones from the body's note: +range at the near distance, −range at the far one, even on a log scale between.</summary>
        public float Pitch(float distance)
        {
            float near = Mathf.Max(1e-3f, nearDistance), far = Mathf.Max(near * 1.001f, farDistance);
            float t = Mathf.Clamp01(Mathf.Log(Mathf.Max(distance, 1e-4f) / near) / Mathf.Log(far / near));
            return pitchRange * (1f - 2f * t);
        }

        public float Position(float speed) => positionRange * Mathf.Clamp01(fullSpeed > 0f ? speed / fullSpeed : 0f);

        /// <summary>The cutoff offset (8 octaves per 1).</summary>
        public float Cutoff(float speed) => cutoffOctaves / 8f * Mathf.Clamp01(fullSpeed > 0f ? speed / fullSpeed : 0f);

        /// <summary>From <see cref="quietLevel"/> at rest to 0 (the patch's own level) at full acceleration.</summary>
        public float Level(float acceleration) => quietLevel * (1f - Mathf.Clamp01(fullAcceleration > 0f ? acceleration / fullAcceleration : 1f));

        public float Warp(float acceleration) => warpRange * Mathf.Clamp01(fullAcceleration > 0f ? acceleration / fullAcceleration : 0f);

        public float Phase(float nearest) => phaseRange * Mathf.Clamp01(nearBody > 0f ? 1f - nearest / nearBody : 0f);

        /// <summary>A strike's strength for an impulse: 0 under <see cref="minImpulse"/>, 1 at <see cref="fullImpulse"/>.</summary>
        public float StrikeStrength(float impulse)
        {
            if (impulse < minImpulse) return 0f;
            return Mathf.Clamp01(fullImpulse > 0f ? impulse / fullImpulse : 1f);
        }
    }
}
