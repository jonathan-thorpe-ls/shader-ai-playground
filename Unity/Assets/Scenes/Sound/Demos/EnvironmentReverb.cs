// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.8, M17).

using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// An emitter's patch with its reverb taken out, for an environment whose emitters share one
    /// (phase 8 plan §5.8). A patch's reverb gives <c>dry * (1 - mix) + reverb(dry) * mix</c>. Here
    /// the patch keeps the first part, its reverb off and its master gain lowered to
    /// <c>1 - mix</c>, and the emitter's <see cref="SoundSend"/> gives the bus what makes the second:
    /// <c>mix / (1 - mix)</c> of what is heard. So the scene keeps its balance, and a patch without
    /// a reverb sends nothing. The patch it is made from is not changed.
    /// </summary>
    public readonly struct EnvironmentReverb
    {
        /// <summary>The values by which a mood sets the shared reverb: its decay in seconds, and its damping from 0 to 1.</summary>
        public const string DecayValue = "Reverb Decay", DampingValue = "Reverb Damping";
        /// <summary>The bus's slot that holds the reverb.</summary>
        public const int Slot = 0;
        /// <summary>The cells of the module <see cref="ModuleType.Reverb"/>.</summary>
        public const int DecayCell = 0, DampingCell = 1;
        const float MaxMix = 0.98f;

        /// <summary>The patch without its reverb.</summary>
        public readonly SynthPatch patch;
        /// <summary>The level to send to the bus, in decibels; <see cref="SoundSend.MinLevelDb"/>, nothing, for a patch without a reverb.</summary>
        public readonly float sendDb;
        /// <summary>What was added to the patch's master gain, in decibels: 0 or less.</summary>
        public readonly float trimDb;

        EnvironmentReverb(SynthPatch patch, float sendDb, float trimDb)
        {
            this.patch = patch;
            this.sendDb = sendDb;
            this.trimDb = trimDb;
        }

        /// <summary>Takes the reverb out of a copy of a patch of the subtractive synth, the wavetable instrument or the resonator.</summary>
        public static EnvironmentReverb TakeFrom(SynthPatch source)
        {
            ParamTable table;
            int on, mix, master;
            if (source.IsResonator)
            {
                // The resonator's reverb has no switch: it is off at a mix of 0.
                (table, on, mix, master) = (ResonatorParameters.Table, -1, (int)ResonatorParam.ReverbMix, (int)ResonatorParam.MasterGainDb);
            }
            else if (source.IsWavetable)
                (table, on, mix, master) = (WavetableParameters.Table, (int)WavetableParam.ReverbOn, (int)WavetableParam.ReverbMix, (int)WavetableParam.MasterGainDb);
            else
                (table, on, mix, master) = (SubtractiveParameters.Table, (int)SubtractiveParam.ReverbOn, (int)SubtractiveParam.ReverbMix, (int)SubtractiveParam.MasterGainDb);

            float[] values = source.Resolve(table, out _);
            float share = on >= 0 && values[on] < 0.5f ? 0f : Mathf.Min(values[mix], MaxMix);
            SynthPatch patch = source.Clone();
            if (on >= 0) patch.Set(table, on, 0f);
            else patch.Set(table, mix, 0f);
            if (share <= 0f) return new EnvironmentReverb(patch, SoundSend.MinLevelDb, 0f);
            float trim = 20f * Mathf.Log10(1f - share);
            patch.Set(table, master, values[master] + trim);
            return new EnvironmentReverb(patch, 20f * Mathf.Log10(share / (1f - share)), trim);
        }

        /// <summary>Puts the shared reverb in a bus.</summary>
        public static void SetUp(SoundBus bus, float decaySeconds, float damping)
        {
            bus.SetModule(Slot, ModuleType.Reverb);
            bus.SetCell(Slot, DecayCell, decaySeconds);
            bus.SetCell(Slot, DampingCell, damping);
        }
    }
}
