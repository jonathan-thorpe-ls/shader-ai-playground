// SPDX-License-Identifier: MIT

namespace Sonosthesia.Sound.Engine
{
    /// <summary>Display text of the modulation matrix (phase 2 plan §7.8). Managed; main thread only.</summary>
    public static class ModulationText
    {
        /// <summary>The amount's text for a slot that goes nowhere.</summary>
        public const string NoDestination = "-";

        /// <summary>Labels of <see cref="ModSource"/>, in its order.</summary>
        public static string[] SourceLabels() => new[]
        {
            "None", "Velocity", "Key", "Amp Env", "Filter Env", "LFO 1", "LFO 2", "Note X", "Note Y", "Mod Wheel",
            "Macro 1", "Macro 2", "Macro 3", "Macro 4",
        };

        /// <summary>Labels of <see cref="ModDestination"/>, in its order.</summary>
        public static string[] DestinationLabels() => new[]
        {
            "None", "Pitch", "Osc 2 Pitch", "Pulse Width", "Level 1", "Level 2", "Noise", "Cutoff", "Resonance", "Level", "Pan",
            "Amp Attack", "Amp Decay", "Amp Release", "Amp Peak", "Filter Attack", "Filter Decay", "Filter Release", "Filter Peak",
        };

        /// <summary>
        /// A slot's amount as text in its destination's unit: "+12.0 st" for half of the pitch
        /// range, "-2.0 oct", "50 %", "+0.50" for pan; a dash when there is no destination, where the amount does nothing.
        /// </summary>
        public static string FormatAmount(ModDestination destination, float amount)
        {
            float scale = SubtractiveParameters.DestinationScale(destination, out ParamUnit unit);
            if (scale == 0f) return NoDestination;
            var info = new ParamInfo { unit = unit, kind = ParamKind.Continuous, spec = new ParamSpec(-scale, scale, 0f, 0f) };
            return info.Format(amount * scale);
        }
    }
}
