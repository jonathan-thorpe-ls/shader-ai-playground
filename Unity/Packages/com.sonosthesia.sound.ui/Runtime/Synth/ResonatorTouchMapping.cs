// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.7 and D13, M14).

using System;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>A contact's three values from a touch, each 0..1, as <see cref="Sonosthesia.Sound.Engine.ContactParam"/> takes them.</summary>
    public struct TouchContact
    {
        public float position;
        public float speed;
        public float pressure;
    }

    /// <summary>
    /// How a touch on the pad plays the scraped resonator (phase 4 plan §5.7, D13): a touch is a
    /// contact whose position along the body is x, whose scraping speed is the touch's speed
    /// (<see cref="fullSpeed"/> pad widths per second is 1) and whose pressure is y (from
    /// <see cref="pressureRange"/>.x at the bottom to .y at the top). A tap (down and up within
    /// <see cref="tapSeconds"/>, having moved less than <see cref="tapDistance"/> of the width) is a
    /// strike at x, its strength from y (<see cref="strikeRange"/>), and no contact. Every range is a
    /// field.
    /// </summary>
    [Serializable]
    public struct ResonatorTouchMapping
    {
        [Tooltip("Speed, in pad widths per second, that is full scraping speed.")]
        public float fullSpeed;
        [Tooltip("Pressure at the bottom (x) and the top (y) of the pad, 0..1.")]
        public Vector2 pressureRange;
        [Tooltip("A touch shorter than this, which has not moved further than tapDistance, is a strike.")]
        public float tapSeconds;
        [Tooltip("The furthest a tap may move, as a fraction of the pad's width.")]
        public float tapDistance;
        [Tooltip("A strike's strength at the bottom (x) and the top (y) of the pad, 0..1.")]
        public Vector2 strikeRange;

        public static ResonatorTouchMapping Default => new ResonatorTouchMapping
        {
            fullSpeed = 2f,
            pressureRange = new Vector2(0.2f, 1f),
            tapSeconds = 0.12f,
            tapDistance = 0.02f,
            strikeRange = new Vector2(0.25f, 1f),
        };

        /// <summary>The contact of a touch at <paramref name="position"/> (0..1), moving at <paramref name="speed"/> pad widths per second.</summary>
        public TouchContact Map(Vector2 position, float speed) => new TouchContact
        {
            position = Mathf.Clamp01(position.x),
            speed = Mathf.Clamp01(fullSpeed > 0f ? speed / fullSpeed : 1f),
            pressure = Mathf.Clamp01(Mathf.Lerp(pressureRange.x, pressureRange.y, Mathf.Clamp01(position.y))),
        };

        public TouchContact Map(PadTouch touch) => Map(touch.position, touch.speed);

        /// <summary>A tap's strength at a height of the pad, 0..1.</summary>
        public float StrikeStrength(float y) => Mathf.Clamp01(Mathf.Lerp(strikeRange.x, strikeRange.y, Mathf.Clamp01(y)));
    }
}
