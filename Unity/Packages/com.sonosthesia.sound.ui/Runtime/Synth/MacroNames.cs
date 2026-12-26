// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4, Checkpoint 4a).

using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>How a panel shows an instrument's macros: by the names the patch gives them, dimmed when they move nothing.</summary>
    static class MacroNames
    {
        /// <summary>Macro <paramref name="macro"/>'s (0-based) name in the patch, else "Macro N".</summary>
        public static string Of(SynthHostBase synth, int macro)
        {
            string name = synth.GetMacroName(macro);
            return string.IsNullOrEmpty(name) ? "Macro " + (macro + 1).ToString(CultureInfo.InvariantCulture) : name;
        }

        /// <summary>
        /// The sources a route lists, with the macros (from <paramref name="first"/>) by their names. A
        /// drop-down finds its choice by its text, so a name that another source has gets its number.
        /// </summary>
        public static string[] Listed(IReadOnlyList<string> sources, int first, SynthHostBase synth)
        {
            var listed = new string[sources.Count];
            for (int s = 0; s < listed.Length; s++) listed[s] = sources[s];
            for (int m = 0; m < synth.MacroCount && first + m < listed.Length; m++)
            {
                string name = Of(synth, m);
                int same = Array.IndexOf(listed, name);
                listed[first + m] = same >= 0 && same != first + m ? name + " (" + (m + 1).ToString(CultureInfo.InvariantCulture) + ")" : name;
            }
            return listed;
        }

        public static bool Same(string[] a, string[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>
        /// Labels the macros' knobs, and dims those that move nothing in the patch, named or not.
        /// They still turn: a macro may be set before it is given something to move.
        /// </summary>
        /// <param name="moving">The macros that move something, a bit each from bit 0.</param>
        public static void Show(Knob[] knobs, SynthHostBase synth, int moving)
        {
            for (int m = 0; m < knobs.Length; m++)
            {
                if (knobs[m] == null) continue;
                string name = Of(synth, m);
                if (knobs[m].label != name) knobs[m].label = name;
                knobs[m].idle = (moving >> m & 1) == 0;
            }
        }
    }
}
