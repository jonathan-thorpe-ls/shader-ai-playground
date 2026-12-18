// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.12, M15).

using System;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>The per-voice offsets a touch streams to the wavetable instrument, in its destinations' units.</summary>
    public struct WavetableTouchOffsets
    {
        /// <summary>Semitones from the touch's starting note.</summary>
        public float pitch;
        /// <summary>Table position around the patch's, in tables (1 is the whole table).</summary>
        public float position;
        /// <summary>Gain offset, -1..0.</summary>
        public float level;
        /// <summary>-1..1.</summary>
        public float pan;
    }

    /// <summary>
    /// How a touch on the pad plays the wavetable instrument (phase 5 plan §5.12): as
    /// <see cref="SynthTouchMapping"/> for pitch, pan and level (the pad's width spans
    /// <see cref="semitonesAcross"/> from <see cref="lowestNote"/>, a touch starts on the nearest
    /// semitone and then follows the finger; speed is the level, x also the pan), and height is the
    /// table position (±<see cref="positionRange"/> of the table around the patch's, so a finger
    /// moving up sweeps the frames). Pressure, where the device reports one, is note Y
    /// (<see cref="WavetableTouchSurface"/>). Every range is a field.
    /// </summary>
    [Serializable]
    public struct WavetableTouchMapping
    {
        [Tooltip("The note at the pad's left edge.")]
        public float lowestNote;
        [Tooltip("Semitones across the pad's width.")]
        public float semitonesAcross;
        [Tooltip("Start each touch on the nearest semitone (its pitch then follows the finger from there).")]
        public bool snap;
        [Tooltip("Table position offset at the top of the pad, in tables (1 is the whole table); the bottom gives the opposite.")]
        public float positionRange;
        [Tooltip("Level offset of a still touch, -1..0; a touch at full speed is at 0.")]
        public float stillLevel;
        [Tooltip("Speed, in pad widths per second, that gives full level.")]
        public float fullSpeed;
        [Tooltip("Pan at the pad's edges, 0..1.")]
        public float panRange;
        [Tooltip("Velocity of every touch's note, 0..1.")]
        public float velocity;
        [Tooltip("Send a touch's pressure as note Y once the device has reported one (a value under 1).")]
        public bool pressureToNoteY;

        public static WavetableTouchMapping Default => new WavetableTouchMapping
        {
            lowestNote = 48f,
            semitonesAcross = 24f,
            snap = true,
            positionRange = 0.5f,
            stillLevel = -0.5f,
            fullSpeed = 1.5f,
            panRange = 0.7f,
            velocity = 0.8f,
            pressureToNoteY = true,
        };

        /// <summary>The note a touch starting at <paramref name="start"/> (0..1) plays.</summary>
        public float StartNote(Vector2 start)
        {
            float note = lowestNote + semitonesAcross * start.x;
            return snap ? Mathf.Round(note) : note;
        }

        /// <summary>The offsets of a touch that started at <paramref name="start"/>, now at <paramref name="position"/>, moving at <paramref name="speed"/> pad widths per second.</summary>
        public WavetableTouchOffsets Map(Vector2 start, Vector2 position, float speed) => new WavetableTouchOffsets
        {
            pitch = semitonesAcross * (position.x - start.x),
            position = positionRange * (2f * position.y - 1f),
            level = stillLevel * (1f - Mathf.Clamp01(fullSpeed > 0f ? speed / fullSpeed : 1f)),
            pan = Mathf.Clamp(panRange * (2f * position.x - 1f), -1f, 1f),
        };

        public WavetableTouchOffsets Map(PadTouch touch) => Map(touch.startPosition, touch.position, touch.speed);
    }
}
