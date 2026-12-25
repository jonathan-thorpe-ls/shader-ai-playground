// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M13).

using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// How the semi-modular instrument is stored in a <see cref="SynthPatch"/> (phase 8 plan §5.5).
    /// A slot's module is a text under the slot's name (<c>A</c>, <c>A1</c>, <c>N1</c>, <c>O1</c>:
    /// its <see cref="ModuleType"/>), and its values are entries named after what the module calls
    /// them (<c>A1.Cutoff</c>), so a module can gain cells and a patch reads as what it does. A
    /// table or a sample is a text too, by its name. The envelopes are <see cref="SynthPatch.envelopes"/>.
    /// A missing entry takes its default; one that nothing in the patch has is counted.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class SemiModularPatches
    {
        const int Slots = SemiModularParameters.Slots, PerSlot = SemiModularParameters.PerSlot;

        static readonly string[] SlotNames = { "A", "B", "C", "A1", "A2", "B1", "B2", "C1", "C2", "N1", "N2", "O1", "O2", "O3" };
        // A slot's twelve parameters with a module, made when first asked for: by slot, then by the module's place in the slot's list.
        static readonly ParamInfo[][][] SlotInfos = new ParamInfo[Slots][][];
        static readonly string[] SourceNames = MakeSourceNames();
        static readonly string[][] ModuleNames = { ModuleInfo.SourceLabels(), ModuleInfo.InsertLabels(), ModuleInfo.InsertLabels(), ModuleInfo.OutputLabels() };
        static readonly string[][] CrossNames = { new[] { "None" }, new[] { "None", "A" }, new[] { "None", "A", "B" } };

        /// <summary>A slot's name: A, B, C; A1 to C2; N1, N2; O1 to O3.</summary>
        public static string SlotName(int slot) => SlotNames[slot];

        /// <summary>The slot of a name, or -1.</summary>
        public static int SlotNamed(string name) => Array.IndexOf(SlotNames, name);

        /// <summary>The names of the modules a slot can hold, by their place in its list.</summary>
        public static string[] ModulesOf(int slot) => ModuleNames[(int)SemiModularParameters.KindOf(slot)];

        static string N(int k) => k.ToString(CultureInfo.InvariantCulture);

        static string[] MakeSourceNames()
        {
            var all = new string[SemiModularParameters.SourceCount];
            for (int s = 0; s < all.Length; s++)
            {
                var source = (SemiModularSource)s;
                all[s] = source switch
                {
                    SemiModularSource.NoteX => "Note X",
                    SemiModularSource.NoteY => "Note Y",
                    SemiModularSource.ModWheel => "Mod Wheel",
                    _ => Spaced(source.ToString()),
                };
            }
            return all;
        }

        /// <summary>A name with a space before each number: Envelope1 becomes Envelope 1.</summary>
        static string Spaced(string name)
        {
            for (int i = 1; i < name.Length; i++)
                if (char.IsDigit(name[i]) && !char.IsDigit(name[i - 1])) return name.Substring(0, i) + " " + name.Substring(i);
            return name;
        }

        // ------------------------------------------------------------------ descriptions

        static ParamInfo[] InfosOf(int slot, int index)
        {
            SlotKind kind = SemiModularParameters.KindOf(slot);
            ParamInfo[][] ofSlot = SlotInfos[slot] ??= new ParamInfo[SemiModularParameters.ModuleCount(kind)][];
            if (ofSlot[index] != null) return ofSlot[index];
            ModuleType module = SemiModularParameters.ModuleAt(kind, index);
            string prefix = SlotNames[slot] + ".";
            const ParamGroup group = ParamGroup.Oscillators;
            var infos = new ParamInfo[PerSlot];
            for (int k = 0; k < PerSlot; k++)
            {
                ParamInfo i;
                if (k == SemiModularParameters.Type) i = new ParamInfo { id = prefix + "Module", label = "Module", kind = ParamKind.Choice, choices = ModuleNames[(int)kind] };
                else if (k >= SemiModularParameters.Cell1) i = ModuleInfo.Of(module).Describe(k - SemiModularParameters.Cell1, prefix, group);
                else if (kind == SlotKind.Source)
                    i = k == SemiModularParameters.CrossFrom ? new ParamInfo { id = prefix + "MovedBy", label = "Moved By", kind = ParamKind.Choice, choices = CrossNames[slot], persist = true }
                        : k == SemiModularParameters.CrossAmount ? new ParamInfo { id = prefix + "MovedByAmount", label = "By How Much", unit = ParamUnit.Percent, persist = true }
                        : new ParamInfo { id = prefix + "Transpose", label = "Transpose", unit = ParamUnit.Semitones, persist = true };
                else
                    i = k == SemiModularParameters.On ? new ParamInfo { id = prefix + "On", label = "On", kind = ParamKind.Toggle, persist = true }
                        : k == SemiModularParameters.Mix ? new ParamInfo { id = prefix + "Mix", label = "Mix", unit = ParamUnit.Percent, persist = true }
                        : new ParamInfo { id = prefix + "Level", label = "Level", unit = ParamUnit.Decibels, persist = true };
                i.group = kind == SlotKind.Source ? ParamGroup.Oscillators : kind == SlotKind.Output ? ParamGroup.Effects : ParamGroup.Inserts;
                i.spec = SemiModularParameters.Spec(k + slot * PerSlot, module);
                infos[k] = i;
            }
            return ofSlot[index] = infos;
        }

        /// <summary>A destination's name with these modules: "A1 Cutoff"; "A1 -" for a cell that does not move.</summary>
        public static string DestinationName(int destination, IReadOnlyList<ModuleType> modules)
        {
            if (destination == 0) return "None";
            if (!SemiModularParameters.CellOf(destination, out int slot, out int cell))
            {
                var d = (SemiModularDestination)destination;
                string name = d.ToString();
                if (d >= SemiModularDestination.Modulator1Rate && d < SemiModularDestination.Modulator1Rate + SemiModularParameters.Modulators) return Spaced(name).Replace("Rate", " Rate");
                // PitchA, LevelB, PanC, CrossB: the channel first, as the slots'.
                char last = name[name.Length - 1];
                if (last < 'A' || last > 'C') return name;
                string what = name.Substring(0, name.Length - 1);
                return last + " " + (what == "Cross" ? "Moved By" : what);
            }
            ModuleType module = modules[slot];
            if (SemiModularParameters.Destination(destination, module).unit == 0f) return SlotNames[slot] + " -";
            bool mix = SemiModularParameters.KindOf(slot) == SlotKind.Output && cell == SemiModularParameters.PerOutput - 1;
            return SlotNames[slot] + " " + (mix ? "Mix" : ModuleInfo.Of(module).cells[cell].label);
        }

        /// <summary>
        /// The parameters with these modules in the slots, as a panel shows and a patch stores them.
        /// The numbers are always the same; what a slot's cells are called, and their ranges, are the module's.
        /// </summary>
        public static ParamTable Table(ModuleType[] modules)
        {
            var destinations = new string[SemiModularParameters.DestinationCount];
            for (int d = 0; d < destinations.Length; d++) destinations[d] = DestinationName(d, modules);
            return new ParamTable(SemiModularParameters.Count, p =>
            {
                int slot = SemiModularParameters.SlotOf(p);
                if (slot >= 0) return InfosOf(slot, SemiModularParameters.IndexOf(SemiModularParameters.KindOf(slot), modules[slot]))[p % PerSlot];
                return Describe(p, destinations);
            });
        }

        static ParamInfo Describe(int p, string[] destinations)
        {
            ParamInfo i;
            if (p >= SemiModularParameters.Route1)
            {
                int k = p - SemiModularParameters.Route1, part = k % SemiModularParameters.RouteStride;
                string id = "Route" + N(k / SemiModularParameters.RouteStride + 1);
                i = part switch
                {
                    0 => new ParamInfo { id = id + "Source", label = "From", kind = ParamKind.Choice, choices = SourceNames },
                    1 => new ParamInfo { id = id + "Scale", label = "Scaled By", kind = ParamKind.Choice, choices = SourceNames },
                    2 => new ParamInfo { id = id + "Destination", label = "To", kind = ParamKind.Choice, choices = destinations },
                    _ => new ParamInfo { id = id + "Amount", label = "Amount", unit = ParamUnit.Percent },
                };
                i.group = ParamGroup.Routes;
                i.persist = true;
            }
            else if (p >= SemiModularParameters.Modulator1)
            {
                // The wavetable instrument's modulators, which these are.
                return WavetableParameters.Table[(int)WavetableParam.Modulator1Kind + p - SemiModularParameters.Modulator1];
            }
            else if (p >= SemiModularParameters.Macro1) i = Own("Macro" + N(p - SemiModularParameters.Macro1 + 1), "Macro " + N(p - SemiModularParameters.Macro1 + 1), ParamGroup.Macros, ParamUnit.Percent);
            else if (p < SemiModularParameters.PanA) i = Own("Level" + SlotNames[p - SemiModularParameters.LevelA], "Level", ParamGroup.Amplitude, ParamUnit.Percent);
            else if (p < SemiModularParameters.PanA + SemiModularParameters.Channels) i = Own("Pan" + SlotNames[p - SemiModularParameters.PanA], "Pan", ParamGroup.Amplitude, ParamUnit.None);
            else
            {
                WavetableParam same = p switch
                {
                    SemiModularParameters.VelocitySensitivity => WavetableParam.VelocitySensitivity,
                    SemiModularParameters.VoiceMode => WavetableParam.VoiceMode,
                    SemiModularParameters.GlideSeconds => WavetableParam.GlideSeconds,
                    SemiModularParameters.BendRange => WavetableParam.BendRange,
                    SemiModularParameters.Tempo => WavetableParam.Tempo,
                    SemiModularParameters.PitchBend => WavetableParam.PitchBend,
                    SemiModularParameters.ModWheel => WavetableParam.ModWheel,
                    _ => WavetableParam.MasterGainDb,
                };
                i = WavetableParameters.Table[(int)same];
            }
            i.spec = SemiModularParameters.Spec(p, ModuleType.Off);
            return i;
        }

        static ParamInfo Own(string id, string label, ParamGroup group, ParamUnit unit) => new ParamInfo { id = id, label = label, group = group, unit = unit, persist = true };

        /// <summary>What a slot's cell holds: a place in the table set or in the sample set, or neither.</summary>
        public static CellContent ContentOf(int parameter, ModuleType module)
        {
            int slot = SemiModularParameters.SlotOf(parameter), cell = parameter % PerSlot - SemiModularParameters.Cell1;
            if (slot < 0 || cell < 0) return CellContent.Value;
            IReadOnlyList<ModuleCellInfo> cells = ModuleInfo.Of(module).cells;
            return cell < cells.Count ? cells[cell].content : CellContent.Value;
        }

        // ------------------------------------------------------------------ values

        /// <summary>The module a set of values puts in a slot.</summary>
        public static ModuleType ModuleIn(float[] values, int slot) =>
            SemiModularParameters.ModuleAt(SemiModularParameters.KindOf(slot), (int)values[SemiModularParameters.Of(slot, SemiModularParameters.Type)]);

        public static ModuleType[] ModulesIn(float[] values)
        {
            var modules = new ModuleType[Slots];
            for (int s = 0; s < Slots; s++) modules[s] = ModuleIn(values, s);
            return modules;
        }

        /// <summary>
        /// Puts a module in a slot, at the module's defaults. What does not belong to the module
        /// stays: how a channel is transposed and moved by another, and an insert's switch and level.
        /// </summary>
        public static void SetModule(float[] values, int slot, ModuleType module)
        {
            SlotKind kind = SemiModularParameters.KindOf(slot);
            values[SemiModularParameters.Of(slot, SemiModularParameters.Type)] = SemiModularParameters.IndexOf(kind, module);
            for (int k = SemiModularParameters.Cell1; k < PerSlot; k++)
                values[SemiModularParameters.Of(slot, k)] = SemiModularParameters.Spec(SemiModularParameters.Of(slot, k), module).defaultValue;
            if (kind != SlotKind.Source) values[SemiModularParameters.Of(slot, SemiModularParameters.Mix)] = ModuleCatalogue.DefaultMix(module);
        }

        /// <summary>A new patch's values: one wave, and nothing else.</summary>
        public static float[] Defaults()
        {
            var values = new float[SemiModularParameters.Count];
            for (int s = 0; s < Slots; s++)
            {
                ModuleType module = s == 0 ? ModuleType.Wave : ModuleType.Off;
                for (int k = 0; k < PerSlot; k++) values[SemiModularParameters.Of(s, k)] = SemiModularParameters.Spec(SemiModularParameters.Of(s, k), module).defaultValue;
                SetModule(values, s, module);
            }
            for (int p = SemiModularParameters.LevelA; p < values.Length; p++) values[p] = SemiModularParameters.Spec(p, ModuleType.Off).defaultValue;
            return values;
        }

        /// <summary>
        /// Every parameter's value, by number, clamped: a patch's modules first, then its entries,
        /// its tables and its samples by their names in the sets.
        /// </summary>
        /// <param name="unknown">Entries and modules that nothing here has.</param>
        /// <param name="missing">The first table or sample that the sets do not hold (its place is then the first), or null.</param>
        public static float[] Resolve(SynthPatch patch, WavetableSet tables, SampleSet samples, out ParamTable table, out int unknown, out string missing)
        {
            float[] values = Defaults();
            unknown = 0;
            missing = null;
            for (int s = 0; s < Slots; s++)
            {
                if (!patch.TryGetText(SlotNames[s], out string text)) continue;
                if (!Enum.TryParse(text, out ModuleType module) || module.ToString() != text ||
                    (module != ModuleType.Off && SemiModularParameters.IndexOf(SemiModularParameters.KindOf(s), module) == 0))
                {
                    unknown++;
                    module = ModuleType.Off;
                }
                SetModule(values, s, module);
            }
            ModuleType[] modules = ModulesIn(values);
            table = Table(modules);
            if (patch.entries != null)
                foreach (PatchEntry e in patch.entries)
                {
                    if (!table.TryFind(e.id, out int p) || !table[p].persist) unknown++;
                    else values[p] = table[p].spec.Clamp(e.value);
                }
            for (int p = 0; p < SemiModularParameters.LevelA; p++)
            {
                CellContent content = ContentOf(p, modules[p / PerSlot]);
                if (content == CellContent.Value || !patch.TryGetText(table[p].id, out string name)) continue;
                int index = content == CellContent.Table ? (tables != null ? tables.IndexOf(name) : -1) : samples != null ? samples.IndexOf(name) : -1;
                if (index < 0) missing ??= name;
                values[p] = Math.Max(0, index);
            }
            return values;
        }

        /// <summary>The eight envelopes a patch stores, and the default for those it does not.</summary>
        public static EnvelopeShape[] ResolveEnvelopes(SynthPatch patch)
        {
            var shapes = new EnvelopeShape[SemiModularParameters.Envelopes];
            for (int k = 0; k < shapes.Length; k++)
                shapes[k] = patch.envelopes != null && k < patch.envelopes.Count && patch.envelopes[k] != null ? patch.envelopes[k].ToShape() : EnvelopeShape.Default();
            return shapes;
        }

        // ------------------------------------------------------------------ writing

        /// <summary>A patch of a whole instrument. Routes that lead nowhere are left out.</summary>
        public static SynthPatch Capture(float[] values, ParamTable table, EnvelopeShape[] envelopes, WavetableSet tables, SampleSet samples, string name)
        {
            var patch = new SynthPatch { name = name, instrument = SynthPatch.SemiModularInstrument };
            for (int s = 0; s < Slots; s++) CaptureSlot(values, table, s, tables, samples, patch);
            for (int p = SemiModularParameters.LevelA; p < SemiModularParameters.Route1; p++)
                if (table[p].persist) patch.entries.Add(new PatchEntry(table[p].id, values[p]));
            for (int r = 0; r < SemiModularParameters.Routes; r++)
            {
                int route = SemiModularParameters.Route(r);
                if (values[route] == 0f || values[route + 2] == 0f) continue;
                for (int k = 0; k < SemiModularParameters.RouteStride; k++) patch.entries.Add(new PatchEntry(table[route + k].id, values[route + k]));
            }
            foreach (EnvelopeShape shape in envelopes) patch.envelopes.Add(new PatchEnvelope(shape));
            return patch;
        }

        /// <summary>Writes a slot into a patch, in place of what the patch held for it.</summary>
        public static void CaptureSlot(float[] values, ParamTable table, int slot, WavetableSet tables, SampleSet samples, SynthPatch patch)
        {
            string prefix = SlotNames[slot] + ".";
            patch.entries.RemoveAll(e => e.id != null && e.id.StartsWith(prefix, StringComparison.Ordinal));
            patch.texts?.RemoveAll(t => t.id != null && t.id.StartsWith(prefix, StringComparison.Ordinal));
            ModuleType module = ModuleIn(values, slot);
            // Channel A plays a wave unless told otherwise, so its silence is written down.
            patch.SetText(SlotNames[slot], module == ModuleType.Off && slot != 0 ? null : module.ToString());
            if (module == ModuleType.Off) return;
            for (int k = 0; k < PerSlot; k++)
            {
                int p = SemiModularParameters.Of(slot, k);
                if (!table[p].persist) continue;
                patch.entries.Add(new PatchEntry(table[p].id, values[p]));
                WriteName(values, table, p, module, tables, samples, patch);
            }
        }

        /// <summary>For a cell that chooses a table or a sample: its name, so that the patch finds it in another set.</summary>
        public static void WriteName(float[] values, ParamTable table, int p, ModuleType module, WavetableSet tables, SampleSet samples, SynthPatch patch)
        {
            CellContent content = ContentOf(p, module);
            int index = (int)values[p];
            // With no set the name is kept: there is nothing to resolve it against.
            if (content == CellContent.Table && tables != null) patch.SetText(table[p].id, (uint)index < (uint)tables.Count && tables.tables[index] != null ? tables.tables[index].tableName : null);
            else if (content == CellContent.Sample && samples != null) patch.SetText(table[p].id, samples.NameOf(index));
        }
    }
}
