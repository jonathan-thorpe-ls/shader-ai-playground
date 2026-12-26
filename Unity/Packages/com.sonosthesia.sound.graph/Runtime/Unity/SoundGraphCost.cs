// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M10).

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph.Unity
{
    /// <summary>What a program takes, about, on the machine it was measured on: for the Inspector and the graph window.</summary>
    public readonly struct SoundGraphCost
    {
        const float Rate = 48000f;

        /// <summary>Nanoseconds a sample: one note, and what the notes share.</summary>
        public readonly float note, shared;
        /// <summary>How many notes sound at most: none for a drone or an effect.</summary>
        public readonly int notes;
        /// <summary>The memory of one instance.</summary>
        public readonly long bytes;
        /// <summary>The nodes that take the most, dearest first.</summary>
        public readonly IReadOnlyList<string> dearest;

        SoundGraphCost(SoundProgram p)
        {
            note = p.voiceCost;
            shared = p.sharedCost;
            notes = p.kind == SoundGraphKind.Instrument ? EngineLimits.MaxVoices : 0;
            bytes = GraphMemory.BytesFor(p, Rate);
            dearest = GraphCosts.Dearest(p, 3).ToArray();
        }

        public static SoundGraphCost Of(SoundProgram program) => new SoundGraphCost(program);

        /// <summary>The part of one core's time that all notes sounding take, at 48 kHz.</summary>
        public float CoreShare => (notes * note + shared) * Rate * 1e-9f;

        /// <summary>In a few words: what all notes take.</summary>
        public string Short => (notes > 0 ? notes.ToString(CultureInfo.InvariantCulture) + " notes: " : "") + Percent(CoreShare) + " of a core";

        public string Long
        {
            get
            {
                string text = notes > 0 ? "A note takes about " + Nanoseconds(note) + " a sample, and what the notes share " + Nanoseconds(shared) + "." : "It takes about " + Nanoseconds(shared) + " a sample.";
                text += " " + Short + ".\nMemory: " + (bytes / 1048576f).ToString("0.0", CultureInfo.InvariantCulture) + " MB.";
                return dearest.Count > 0 ? text + "\nThe most is taken by " + string.Join(", ", dearest) + "." : text;
            }
        }

        static string Nanoseconds(float ns) => ns.ToString("0.#", CultureInfo.InvariantCulture) + " ns";
        static string Percent(float share) => (100f * share).ToString("0.0", CultureInfo.InvariantCulture) + "%";
    }
}
