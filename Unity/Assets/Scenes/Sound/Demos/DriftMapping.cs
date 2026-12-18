// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M17: the Drift scene's mapping).

using System;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// What the <c>Drift</c> scene sends for what its bodies do (phase 5 plan §5.14), as pure
    /// functions so a test can check what was sent. A lantern streams four offsets on its own
    /// voice of the wavetable instrument, in the destinations' units (Design §2.14: a position's
    /// whole table is 1, a cutoff's 8 octaves, a level multiplies the note's gain by 1 + m). A rod
    /// struck by the clapper or a neighbour is a strike whose strength comes from the impulse.
    /// The ranges are the owner's to tune (plan §7).
    /// </summary>
    [Serializable]
    public struct DriftMapping
    {
        [Tooltip("Position offset at full height above (or below) the water's rest level.")]
        public float positionRange;
        [Tooltip("The height, in metres, that gives the full position offset.")]
        public float heightFull;
        [Tooltip("Octaves the cutoff opens at full horizontal speed.")]
        public float cutoffOctaves;
        [Tooltip("Horizontal speed, in m/s, that opens the cutoff fully.")]
        public float fullSpeed;
        [Tooltip("Phase modulation amount when another lantern touches.")]
        public float phaseRange;
        [Tooltip("Distance, in metres, from which another lantern begins to modulate.")]
        public float nearDistance;
        [Tooltip("How far the level falls (as 1 + m) at the bottom of the deepest trough.")]
        public float troughDepth;
        [Tooltip("A strike's impulse, in N·s, that gives full strength.")]
        public float fullImpulse;
        [Tooltip("Impulses below this, in N·s, strike nothing.")]
        public float minImpulse;

        public static DriftMapping Default => new DriftMapping
        {
            positionRange = 0.35f, heightFull = 0.35f,
            cutoffOctaves = 1.5f, fullSpeed = 0.5f,
            phaseRange = 0.5f, nearDistance = 1.5f,
            troughDepth = 0.5f,
            fullImpulse = 0.08f, minImpulse = 0.004f,
        };

        /// <summary>The <c>Position</c> offset for a lantern <paramref name="height"/> metres above the water's rest level.</summary>
        public float Position(float height) => positionRange * Mathf.Clamp(heightFull > 0f ? height / heightFull : 0f, -1f, 1f);

        /// <summary>The <c>Cutoff</c> offset (8 octaves a unit) for a horizontal speed in m/s.</summary>
        public float Cutoff(float speed) => cutoffOctaves / 8f * Mathf.Clamp01(fullSpeed > 0f ? speed / fullSpeed : 0f);

        /// <summary>The <c>PhaseAmount</c> offset for the distance to the nearest other lantern.</summary>
        public float Phase(float nearest) => phaseRange * Mathf.Clamp01(nearDistance > 0f ? 1f - nearest / nearDistance : 0f);

        /// <summary>The <c>Level</c> offset for the water's height under a lantern: 0 on a crest, down to -troughDepth in a trough as deep as <see cref="heightFull"/>.</summary>
        public float Level(float waterHeight) => -troughDepth * Mathf.Clamp01(heightFull > 0f ? -waterHeight / heightFull : 0f);

        /// <summary>A strike's strength for an impulse: 0 under <see cref="minImpulse"/>, 1 at <see cref="fullImpulse"/>.</summary>
        public float StrikeStrength(float impulse)
        {
            if (impulse < minImpulse) return 0f;
            return Mathf.Clamp01(fullImpulse > 0f ? impulse / fullImpulse : 1f);
        }
    }
}
