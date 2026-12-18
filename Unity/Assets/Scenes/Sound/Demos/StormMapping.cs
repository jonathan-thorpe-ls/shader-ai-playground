// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M19: the Storm environment's mapping).

using System;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// How <see cref="Storm"/> plays its sounds (phase 5 plan §5.14): an arc's length to pitch
    /// (shorter is higher), its frame-to-frame jitter to table position and warp, its decaying
    /// current to level (quiet as it fades, never louder than the patch: rule 6), insert and
    /// feedback; the total charge to the hum's cutoff; a ball's impulse to a strike's strength and
    /// its rolling on the floor to a contact. Starting values for the owner to tune (plan §7).
    /// </summary>
    [Serializable]
    public struct StormMapping
    {
        [Tooltip("Arc length, in metres, at which the pitch is highest.")]
        public float shortArc;
        [Tooltip("Arc length at which the pitch is lowest.")]
        public float longArc;
        [Tooltip("Semitones above and below the arc's note, at the short and long lengths.")]
        public float pitchRange;
        [Tooltip("Mean movement of the arc's points from one frame to the next, in metres, that gives the full position and warp offsets.")]
        public float fullJitter;
        [Tooltip("Table position offset at full jitter.")]
        public float positionRange;
        [Tooltip("Oscillator 1's warp offset at full jitter.")]
        public float warpRange;
        [Tooltip("Level offset as the current dies (the voice's level times 1 + this); 0 at full current.")]
        public float quietLevel;
        [Tooltip("Insert 1 amount offset at full current.")]
        public float insertRange;
        [Tooltip("Feedback amount offset at full current.")]
        public float feedbackRange;
        [Tooltip("Octaves of the hum's cutoff when every electrode is charged to the threshold.")]
        public float humOctaves;
        [Tooltip("Seconds an arc lasts at no current and at full current.")]
        public Vector2 duration;
        [Tooltip("Impulse, in N·s, of a full-strength strike.")]
        public float fullImpulse;
        [Tooltip("Impulses under this strike nothing.")]
        public float minImpulse;
        [Tooltip("Speed of a ball rolling on the floor, in m/s, that scrapes at full speed.")]
        public float slideFullSpeed;
        [Tooltip("Pressure of a rolling ball with no load (x) and at its weight or more (y).")]
        public Vector2 pressureRange;

        public static StormMapping Default => new StormMapping
        {
            shortArc = 2f,
            longArc = 6f,
            pitchRange = 7f,
            fullJitter = 0.08f,
            positionRange = 0.4f,
            warpRange = 0.5f,
            quietLevel = -0.6f,
            insertRange = 0.4f,
            feedbackRange = 0.3f,
            humOctaves = 3f,
            duration = new Vector2(0.2f, 2f),
            fullImpulse = 1.5f,
            minImpulse = 0.15f,
            slideFullSpeed = 1f,
            pressureRange = new Vector2(0.3f, 1f),
        };

        /// <summary>Semitones from the arc's note: +range at the short length, −range at the long one, linear between.</summary>
        public float Pitch(float length)
        {
            float t = longArc > shortArc ? Mathf.Clamp01((length - shortArc) / (longArc - shortArc)) : 0.5f;
            return pitchRange * (1f - 2f * t);
        }

        public float Position(float jitter) => positionRange * Share(jitter, fullJitter);
        public float Warp(float jitter) => warpRange * Share(jitter, fullJitter);

        /// <summary>From <see cref="quietLevel"/> with no current to 0 (the patch's own level) at full current.</summary>
        public float Level(float current) => quietLevel * (1f - Mathf.Clamp01(current));
        public float Insert(float current) => insertRange * Mathf.Clamp01(current);
        public float Feedback(float current) => feedbackRange * Mathf.Clamp01(current);

        /// <summary>The hum's cutoff offset (8 octaves per 1) for the share of the charge, 0..1.</summary>
        public float HumCutoff(float chargeShare) => humOctaves / 8f * Mathf.Clamp01(chargeShare);

        /// <summary>An arc's length in seconds for its starting current, 0..1.</summary>
        public float Duration(float current) => Mathf.Lerp(duration.x, duration.y, Mathf.Clamp01(current));

        public float StrikeStrength(float impulse) =>
            impulse < minImpulse || fullImpulse <= 0f ? 0f : Mathf.Clamp01(impulse / fullImpulse);

        /// <param name="radial">Distance of the contact from the floor's centre as a share of its radius, 0..1.</param>
        public ScrapeContact Slide(float radial, float tangentialSpeed, float normalForce, float weight) => new ScrapeContact(
            Mathf.Clamp01(radial),
            Share(tangentialSpeed, slideFullSpeed),
            Mathf.Lerp(pressureRange.x, pressureRange.y, weight > 0f ? Mathf.Clamp01(normalForce / weight) : 0f));

        static float Share(float value, float full) => full > 0f ? Mathf.Clamp01(value / full) : 0f;
    }
}
