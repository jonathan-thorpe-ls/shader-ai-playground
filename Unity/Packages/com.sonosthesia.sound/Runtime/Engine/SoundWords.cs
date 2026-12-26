// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4 plan §5.3, M5).

using System;
using System.Collections.Generic;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The seven common words for macros, in the order a patch puts them (*Synth control rules* in
    /// <c>Unity/AGENTS.md</c>). A patch has a word when one of its macros has that name, in any slot
    /// and whatever its case. What each means, and how it is measured, is in Sound's Design §13.13.
    /// </summary>
    public static class SoundWords
    {
        /// <summary>More high frequencies.</summary>
        public const string Brightness = "brightness";
        /// <summary>Rougher, more distorted.</summary>
        public const string Grit = "grit";
        /// <summary>More movement within the held sound.</summary>
        public const string Motion = "motion";
        /// <summary>More noise and breath.</summary>
        public const string Air = "air";
        /// <summary>More weight in the low end.</summary>
        public const string Body = "body";
        /// <summary>Longer and more resonant.</summary>
        public const string Ring = "ring";
        /// <summary>A larger or wetter room, more echo.</summary>
        public const string Space = "space";

        static readonly string[] Names = { Brightness, Grit, Motion, Air, Body, Ring, Space };

        /// <summary>The words, in their order.</summary>
        public static IReadOnlyList<string> All => Names;
        public static int Count => Names.Length;

        /// <summary>The word's place in <see cref="All"/>, or -1 for a name that is none of them.</summary>
        public static int IndexOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            for (int i = 0; i < Names.Length; i++)
                if (string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        public static bool IsWord(string name) => IndexOf(name) >= 0;

        /// <summary>The first macro with this name, whatever its case, or -1. <paramref name="macroName"/> gives a macro's name, or null.</summary>
        public static int Find(string name, int macros, Func<int, string> macroName)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            for (int m = 0; m < macros; m++)
                if (string.Equals(macroName(m), name, StringComparison.OrdinalIgnoreCase)) return m;
            return -1;
        }

        /// <summary>The first name that two macros share, whatever its case, or null: an error of the patch.</summary>
        public static string FindDuplicate(int macros, Func<int, string> macroName)
        {
            for (int m = 1; m < macros; m++)
            {
                string name = macroName(m);
                if (!string.IsNullOrEmpty(name) && Find(name, m, macroName) >= 0) return name;
            }
            return null;
        }
    }
}
