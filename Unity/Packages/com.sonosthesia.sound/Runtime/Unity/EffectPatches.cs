// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.3, M5).

using System;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// How a chain of effects is stored in a <see cref="SynthPatch"/> (phase 8 plan §5.3), whose
    /// instrument is <see cref="SynthPatch.EffectsInstrument"/>. A slot's module is a text under
    /// <c>Slot1</c> to <c>Slot4</c> (its <see cref="ModuleType"/> name), and its values are entries
    /// named after what the module calls them (<c>Slot1.Feedback</c>), so a patch reads as what it
    /// does. A missing entry takes the module's default; an unknown module leaves the slot empty
    /// and is counted, as an entry the module does not have is. The tempo belongs to the music and
    /// is not stored.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class EffectPatches
    {
        const int Slots = EffectChainParameters.Slots, PerSlot = EffectChainParameters.PerSlot;

        // The id and description of every parameter, by module, slot and place in the slot: made once, so that
        // a stream that writes the patch every frame allocates nothing.
        static readonly ParamInfo[] Infos = MakeInfos();
        static readonly ParamInfo[] Own =
        {
            new ParamInfo { id = "InputGain", label = "Input", group = ParamGroup.Output, unit = ParamUnit.Decibels, persist = true, spec = EffectChainParameters.Spec(EffectChainParameters.InputGainDb, ModuleType.Off) },
            new ParamInfo { id = "OutputGain", label = "Output", group = ParamGroup.Output, unit = ParamUnit.Decibels, persist = true, spec = EffectChainParameters.Spec(EffectChainParameters.OutputGainDb, ModuleType.Off) },
            new ParamInfo { id = "Tempo", label = "Tempo", group = ParamGroup.Output, persist = false, spec = EffectChainParameters.Spec(EffectChainParameters.TempoBpm, ModuleType.Off) },
        };
        static readonly string[] SlotIds = { "Slot1", "Slot2", "Slot3", "Slot4" };

        static ParamInfo[] MakeInfos()
        {
            int modules = ModuleCatalogue.EffectCount + 1;
            var infos = new ParamInfo[modules * Slots * PerSlot];
            string[] names = ModuleInfo.EffectLabels();
            for (int m = 0; m < modules; m++)
                for (int s = 0; s < Slots; s++)
                    for (int k = 0; k < PerSlot; k++)
                    {
                        string prefix = "Slot" + (s + 1) + ".";
                        int parameter = EffectChainParameters.Of(s, k);
                        var type = (ModuleType)m;
                        ParamSpec spec = EffectChainParameters.Spec(parameter, type);
                        ParamInfo info;
                        switch (k)
                        {
                            case EffectChainParameters.Type: info = new ParamInfo { id = prefix + "Type", label = "Module", kind = ParamKind.Choice, choices = names }; break;
                            case EffectChainParameters.On: info = new ParamInfo { id = prefix + "On", label = "On", kind = ParamKind.Toggle, persist = true }; break;
                            case EffectChainParameters.Mix: info = new ParamInfo { id = prefix + "Mix", label = "Mix", unit = ParamUnit.Percent, persist = true }; break;
                            case EffectChainParameters.LevelDb: info = new ParamInfo { id = prefix + "Level", label = "Level", unit = ParamUnit.Decibels, persist = true }; break;
                            default: info = ModuleInfo.Of(type).Describe(k - EffectChainParameters.Cell1, prefix, ParamGroup.Effects); break;
                        }
                        info.group = ParamGroup.Effects;
                        info.spec = spec;
                        infos[(m * Slots + s) * PerSlot + k] = info;
                    }
            return infos;
        }

        /// <summary>A parameter as a panel shows it and a patch stores it, while its slot holds <paramref name="module"/>.</summary>
        public static ref readonly ParamInfo Info(int parameter, ModuleType module)
        {
            if ((uint)parameter >= EffectChainParameters.Count) throw new ArgumentOutOfRangeException(nameof(parameter));
            if (parameter >= EffectChainParameters.InputGainDb) return ref Own[parameter - EffectChainParameters.InputGainDb];
            return ref Infos[(int)module * Slots * PerSlot + parameter];
        }

        /// <summary>The module a chain's values put in a slot.</summary>
        public static ModuleType ModuleIn(float[] values, int slot) => (ModuleType)(int)values[EffectChainParameters.Of(slot, EffectChainParameters.Type)];

        /// <summary>A slot's values at a module's defaults, switched on.</summary>
        public static void SetModule(float[] values, int slot, ModuleType module)
        {
            for (int k = 0; k < PerSlot; k++)
            {
                int p = EffectChainParameters.Of(slot, k);
                values[p] = k == EffectChainParameters.Type ? (float)module : EffectChainParameters.Spec(p, module).defaultValue;
            }
        }

        /// <summary>Every parameter of a chain, by number: what the patch stores, clamped, and defaults for the rest.</summary>
        /// <param name="unknown">Entries and modules this version does not know.</param>
        public static float[] Resolve(SynthPatch patch, out int unknown)
        {
            var values = new float[EffectChainParameters.Count];
            for (int p = EffectChainParameters.InputGainDb; p < values.Length; p++) values[p] = Info(p, ModuleType.Off).spec.defaultValue;
            unknown = 0;
            for (int s = 0; s < Slots; s++)
            {
                var module = ModuleType.Off;
                if (patch.TryGetText(SlotIds[s], out string text) &&
                    (!Enum.TryParse(text, out module) || module < ModuleType.Off || module > ModuleCatalogue.LastEffect || module.ToString() != text))
                {
                    module = ModuleType.Off;
                    unknown++;
                }
                SetModule(values, s, module);
            }
            foreach (PatchEntry e in patch.entries)
            {
                int at = -1;
                for (int p = 0; p < values.Length && at < 0; p++)
                {
                    ref readonly ParamInfo info = ref Info(p, ModuleOf(values, p));
                    if (info.persist && info.id == e.id) at = p;
                }
                if (at < 0) unknown++;
                else values[at] = Info(at, ModuleOf(values, at)).spec.Clamp(e.value);
            }
            return values;
        }

        /// <summary>The module of the slot a parameter belongs to; Off for the chain's own.</summary>
        public static ModuleType ModuleOf(float[] values, int parameter)
        {
            int slot = EffectChainParameters.SlotOf(parameter);
            return slot < 0 ? ModuleType.Off : ModuleIn(values, slot);
        }

        /// <summary>A patch of a chain's values.</summary>
        public static SynthPatch Capture(float[] values, string name)
        {
            var patch = new SynthPatch { name = name, instrument = SynthPatch.EffectsInstrument };
            for (int s = 0; s < Slots; s++) CaptureSlot(values, s, patch);
            for (int p = EffectChainParameters.InputGainDb; p < values.Length; p++)
                if (Info(p, ModuleType.Off).persist) patch.SetEntry(Info(p, ModuleType.Off).id, values[p]);
            return patch;
        }

        /// <summary>Writes a slot into a patch, in place of what the patch held for it.</summary>
        public static void CaptureSlot(float[] values, int slot, SynthPatch patch)
        {
            string prefix = SlotIds[slot] + ".";
            patch.entries.RemoveAll(e => e.id != null && e.id.StartsWith(prefix, StringComparison.Ordinal));
            ModuleType module = ModuleIn(values, slot);
            patch.SetText(SlotIds[slot], module == ModuleType.Off ? null : module.ToString());
            if (module == ModuleType.Off) return;
            for (int k = 0; k < PerSlot; k++)
            {
                int p = EffectChainParameters.Of(slot, k);
                ref readonly ParamInfo info = ref Info(p, module);
                if (info.persist) patch.SetEntry(info.id, values[p]);
            }
        }
    }
}
