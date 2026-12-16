// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.7, M15).

using System;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>What a contact on the scraped resonator holds: position on the body, scraping speed and pressure, each 0..1.</summary>
    [Serializable]
    public struct ScrapeContact
    {
        public float position;
        public float speed;
        public float pressure;

        public ScrapeContact(float position, float speed, float pressure)
        {
            this.position = position;
            this.speed = speed;
            this.pressure = pressure;
        }
    }

    /// <summary>
    /// How the <c>ScrapeTable</c> scene turns what happens on its bar into the resonator's contacts
    /// and strikes (phase 4 plan §5.7): plain functions, so the tests compute what each contact
    /// should hold. A pointer on the bar: its place along the bar is the position, the speed of its
    /// hit point the scraping speed, its nearness to the bar's centre line the pressure. A marble
    /// landing: its impulse is the strike's strength. A marble resting on the bar and rolling or
    /// sliding: its tangential speed is the scraping speed, its normal force against its weight the
    /// pressure.
    /// </summary>
    [Serializable]
    public struct ScrapeTableMapping
    {
        [Tooltip("Speed of a pointer's hit point on the bar, in metres per second, that scrapes at full speed.")]
        public float fullSpeed;
        [Tooltip("Pressure at the bar's long edge (x) and on its centre line (y), for a pointer; at no load (x) and at the marble's weight or more (y), for a marble.")]
        public Vector2 pressureRange;
        [Tooltip("Impulse, in newton seconds, of a strike at full strength.")]
        public float fullImpulse;
        [Tooltip("Impulses below this, in newton seconds, make no strike (a marble settling).")]
        public float minImpulse;
        [Tooltip("Tangential speed of a marble, in metres per second, that scrapes at full speed.")]
        public float slideFullSpeed;

        public static ScrapeTableMapping Default => new ScrapeTableMapping
        {
            fullSpeed = 0.8f,
            pressureRange = new Vector2(0.3f, 1f),
            fullImpulse = 0.04f,
            minImpulse = 0.002f,
            slideFullSpeed = 0.15f,
        };

        /// <param name="along">Place along the bar, 0 at one end and 1 at the other.</param>
        /// <param name="across">Place across the bar, -1 and 1 at its long edges, 0 on its centre line.</param>
        /// <param name="speed">Speed of the hit point, in metres per second.</param>
        public ScrapeContact Pointer(float along, float across, float speed) => new ScrapeContact(
            Mathf.Clamp01(along),
            fullSpeed > 0f ? Mathf.Clamp01(speed / fullSpeed) : 0f,
            Mathf.Lerp(pressureRange.y, pressureRange.x, Mathf.Clamp01(Mathf.Abs(across))));

        /// <summary>A strike's strength from the impulse of a landing, in newton seconds; 0 below <see cref="minImpulse"/>.</summary>
        public float StrikeStrength(float impulse) =>
            impulse < minImpulse || fullImpulse <= 0f ? 0f : Mathf.Clamp01(impulse / fullImpulse);

        /// <param name="along">Place of the contact along the bar, 0..1.</param>
        /// <param name="tangentialSpeed">The marble's speed along the bar's surface, in metres per second.</param>
        /// <param name="normalForce">The force pressing the marble on the bar, in newtons.</param>
        /// <param name="weight">The marble's weight, in newtons.</param>
        public ScrapeContact Slide(float along, float tangentialSpeed, float normalForce, float weight) => new ScrapeContact(
            Mathf.Clamp01(along),
            slideFullSpeed > 0f ? Mathf.Clamp01(tangentialSpeed / slideFullSpeed) : 0f,
            Mathf.Lerp(pressureRange.x, pressureRange.y, weight > 0f ? Mathf.Clamp01(normalForce / weight) : 0f));
    }
}
