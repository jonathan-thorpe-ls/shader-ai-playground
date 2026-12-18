// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13, M16).

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>The patch a mood gives the emitters of one role.</summary>
    [Serializable]
    public struct RolePatch
    {
        public string role;
        public TextAsset patch;

        public RolePatch(string role, TextAsset patch)
        {
            this.role = role;
            this.patch = patch;
        }
    }

    /// <summary>A value of the scene (a force, a rate, a range end) from energy 0 to energy 1.</summary>
    [Serializable]
    public struct MoodValue
    {
        public string name;
        public float atZero;
        public float atOne;

        public MoodValue(string name, float atZero, float atOne)
        {
            this.name = name;
            this.atZero = atZero;
            this.atOne = atOne;
        }

        public float At(float energy) => Mathf.LerpUnclamped(atZero, atOne, energy);
    }

    /// <summary>
    /// A macro of the emitters of one role, from energy 0 to energy 1. Only macros (parameters
    /// <c>Macro1</c> to <c>Macro8</c>), within 0 to 1: the energy cannot raise a scene's level past
    /// what its patches give at full macros (plan §3, rule 6).
    /// </summary>
    [Serializable]
    public struct MoodMacro
    {
        public string role;
        [Tooltip("Macro1 to Macro8.")]
        public string parameter;
        public float atZero;
        public float atOne;

        public MoodMacro(string role, string parameter, float atZero, float atOne)
        {
            this.role = role;
            this.parameter = parameter;
            this.atZero = atZero;
            this.atOne = atOne;
        }

        public float At(float energy) => Mathf.Clamp01(Mathf.LerpUnclamped(atZero, atOne, energy));
    }

    /// <summary>
    /// A mood of an environment (phase 5 plan §5.13): a name, a patch per emitter role, the scene's
    /// values and the emitters' macros from energy 0 to 1, a scale (a root and its steps in
    /// semitones) and a palette. The builders write the moods from a table in code.
    /// </summary>
    [Serializable]
    public sealed class EnvironmentMood
    {
        public string name = "Mood";
        public List<RolePatch> patches = new List<RolePatch>();
        public List<MoodValue> values = new List<MoodValue>();
        public List<MoodMacro> macros = new List<MoodMacro>();
        [Tooltip("The scale's root, a MIDI note.")]
        public int root = 57;
        [Tooltip("The scale's steps above the root, in semitones, within an octave.")]
        public int[] scale = { 0, 2, 4, 7, 9 };
        public Color[] palette = { new Color(0.31f, 0.7f, 1f), new Color(1f, 0.7f, 0.28f) };

        /// <summary>A value at an energy; false when the mood has no value of that name.</summary>
        public bool TryValue(string valueName, float energy, out float value)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i].name != valueName) continue;
                value = values[i].At(energy);
                return true;
            }
            value = 0f;
            return false;
        }

        /// <summary>The patch for a role, or null.</summary>
        public TextAsset PatchFor(string role)
        {
            for (int i = 0; i < patches.Count; i++)
                if (patches[i].role == role) return patches[i].patch;
            return null;
        }

        /// <summary>The MIDI note of a degree of the scale: degree 0 is the root, each full turn of the scale an octave.</summary>
        public int Note(int degree)
        {
            if (scale == null || scale.Length == 0) return root + degree;
            int n = scale.Length;
            int octave = degree >= 0 ? degree / n : -((-degree + n - 1) / n);
            int step = degree - octave * n;
            return root + 12 * octave + scale[step];
        }

        /// <summary>The colour <paramref name="index"/> of the palette, repeating; white when it has none.</summary>
        public Color Colour(int index) =>
            palette == null || palette.Length == 0 ? Color.white : palette[((index % palette.Length) + palette.Length) % palette.Length];
    }
}
