// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.5 and D13, M10).

using System;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>The four per-voice offsets a touch streams, in the units of the generator's offsets.</summary>
    public struct TouchOffsets
    {
        /// <summary>Semitones from the touch's starting note.</summary>
        public float pitch;
        /// <summary>Octaves around the patch's cutoff.</summary>
        public float cutoff;
        /// <summary>Gain offset, -1..0.</summary>
        public float level;
        /// <summary>-1..1.</summary>
        public float pan;
    }

    /// <summary>
    /// How a touch on the pad plays the synth (phase 4 plan §5.5, D13): the pad's width spans
    /// <see cref="semitonesAcross"/> from <see cref="lowestNote"/>; a touch starts the note under
    /// it, snapped to the nearest semitone, and its pitch then follows the finger continuously
    /// from there; height is the cutoff (±<see cref="cutoffOctaves"/> around the patch's), speed
    /// the level (a still touch at <see cref="stillLevel"/>, full gain from
    /// <see cref="fullSpeed"/>), and x is also the pan (±<see cref="panRange"/>). Every range is
    /// a field.
    /// </summary>
    [Serializable]
    public struct SynthTouchMapping
    {
        [Tooltip("The note at the pad's left edge.")]
        public float lowestNote;
        [Tooltip("Semitones across the pad's width.")]
        public float semitonesAcross;
        [Tooltip("Start each touch on the nearest semitone (its pitch then follows the finger from there).")]
        public bool snap;
        [Tooltip("Octaves of cutoff offset at the top of the pad (the bottom gives the opposite).")]
        public float cutoffOctaves;
        [Tooltip("Level offset of a still touch, -1..0; a touch at full speed is at 0.")]
        public float stillLevel;
        [Tooltip("Speed, in pad widths per second, that gives full level.")]
        public float fullSpeed;
        [Tooltip("Pan at the pad's edges, 0..1.")]
        public float panRange;
        [Tooltip("Velocity of every touch's note, 0..1.")]
        public float velocity;

        public static SynthTouchMapping Default => new SynthTouchMapping
        {
            lowestNote = 48f,
            semitonesAcross = 24f,
            snap = true,
            cutoffOctaves = 3f,
            stillLevel = -0.5f,
            fullSpeed = 1.5f,
            panRange = 0.7f,
            velocity = 0.8f,
        };

        /// <summary>The note a touch starting at <paramref name="start"/> (0..1) plays.</summary>
        public float StartNote(Vector2 start)
        {
            float note = lowestNote + semitonesAcross * start.x;
            return snap ? Mathf.Round(note) : note;
        }

        /// <summary>The offsets of a touch that started at <paramref name="start"/>, now at <paramref name="position"/>, moving at <paramref name="speed"/> pad widths per second.</summary>
        public TouchOffsets Map(Vector2 start, Vector2 position, float speed) => new TouchOffsets
        {
            pitch = semitonesAcross * (position.x - start.x),
            cutoff = cutoffOctaves * (2f * position.y - 1f),
            level = stillLevel * (1f - Mathf.Clamp01(fullSpeed > 0f ? speed / fullSpeed : 1f)),
            pan = Mathf.Clamp(panRange * (2f * position.x - 1f), -1f, 1f),
        };

        public TouchOffsets Map(PadTouch touch) => Map(touch.startPosition, touch.position, touch.speed);
    }
}
