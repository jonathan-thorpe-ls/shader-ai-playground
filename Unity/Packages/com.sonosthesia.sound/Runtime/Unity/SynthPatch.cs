// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 2 plan §7.2; the instrument field, phase 4 plan §5.6, M13).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>One stored parameter value, keyed by the parameter's stable id (its enum name).</summary>
    [Serializable]
    public struct PatchEntry
    {
        public string id;
        public float value;

        public PatchEntry(string id, float value)
        {
            this.id = id;
            this.value = value;
        }
    }

    /// <summary>One stored text, keyed by an id (phase 5, M11): a table's name for <c>Osc1Table</c> to <c>Osc3Table</c>, a macro's name for <c>Macro1Name</c> to <c>Macro8Name</c>.</summary>
    [Serializable]
    public struct PatchText
    {
        public string id;
        public string text;

        public PatchText(string id, string text)
        {
            this.id = id;
            this.text = text;
        }
    }

    /// <summary>
    /// A set of parameter values for an instrument (phase 2 plan §7.2), serialisable by Unity and
    /// by <see cref="JsonUtility"/>. Entries are keyed by parameter id. When read, a missing entry
    /// takes the parameter's default and an unknown entry is ignored and counted; performance
    /// parameters (<see cref="ParamInfo.persist"/> false) are never stored. <see cref="instrument"/>
    /// names the instrument (phase 4, M13): empty (and absent from older files) for the subtractive
    /// synthesizer, <see cref="ResonatorInstrument"/> for the scraped resonator, whose entries are
    /// <see cref="ResonatorParam"/> ids. <see cref="WavetableInstrument"/> (phase 5, M10) for the wavetable synthesizer, whose
    /// entries are <see cref="WavetableParam"/> ids. Since phase 5 (M11) two optional lists, absent
    /// from every earlier file (which load as before, with both empty): <see cref="texts"/> (table
    /// and macro names) and <see cref="tags"/> (one category and one energy band).
    /// </summary>
    [Serializable]
    [NoAutoStaticsCleanup]
    public sealed class SynthPatch
    {
        public const int CurrentFormatVersion = 1;

        public string name = "Init";
        public int formatVersion = CurrentFormatVersion;
        public List<PatchEntry> entries = new List<PatchEntry>();
        /// <summary>The instrument the patch is for: empty for the subtractive synthesizer (phase 4, M13).</summary>
        public string instrument = "";
        /// <summary>Texts by id (phase 5, M11): <c>Osc1Table</c> to <c>Osc3Table</c> name a table of the generator's set, <c>Macro1Name</c> to <c>Macro8Name</c> name the macros.</summary>
        public List<PatchText> texts = new List<PatchText>();
        /// <summary>Tags (phase 5, M11): one of <see cref="Categories"/> and one of <see cref="Energies"/>.</summary>
        public List<string> tags = new List<string>();
        /// <summary>The semi-modular instrument's envelopes (phase 8, M13); empty for the others, and in every earlier file.</summary>
        public List<PatchEnvelope> envelopes = new List<PatchEnvelope>();

        /// <summary>The categories of the factory patches (phase 5 plan §5.10, D12).</summary>
        public static readonly string[] Categories = { "Bass", "Lead", "Pad", "Pluck", "Motion", "Drone", "Percussion", "Effect" };

        /// <summary>The energy bands of the factory patches (phase 5 plan §5.10).</summary>
        public static readonly string[] Energies = { "Calm", "Flowing", "Charged" };

        /// <summary>The id of macro <paramref name="macro"/>'s (0-based) name in <see cref="texts"/>.</summary>
        public static string MacroNameId(int macro) => "Macro" + (macro + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "Name";

        /// <summary>The patch's category tag, or "" when it has none.</summary>
        public string Category => FirstTagIn(Categories);

        /// <summary>The patch's energy band tag, or "" when it has none.</summary>
        public string Energy => FirstTagIn(Energies);

        string FirstTagIn(string[] set)
        {
            if (tags == null) return "";
            foreach (string t in tags)
                if (Array.IndexOf(set, t) >= 0) return t;
            return "";
        }

        /// <summary>The text stored under <paramref name="id"/>; false when there is none (or it is empty).</summary>
        public bool TryGetText(string id, out string text)
        {
            if (texts != null)
                foreach (PatchText t in texts)
                    if (t.id == id && !string.IsNullOrEmpty(t.text))
                    {
                        text = t.text;
                        return true;
                    }
            text = null;
            return false;
        }

        /// <summary>Stores a text under <paramref name="id"/>; null or empty removes it.</summary>
        public void SetText(string id, string text)
        {
            texts ??= new List<PatchText>();
            for (int i = 0; i < texts.Count; i++)
            {
                if (texts[i].id != id) continue;
                if (string.IsNullOrEmpty(text)) texts.RemoveAt(i);
                else if (texts[i].text != text) texts[i] = new PatchText(id, text);
                return;
            }
            if (!string.IsNullOrEmpty(text)) texts.Add(new PatchText(id, text));
        }

        /// <summary>The name of macro <paramref name="macro"/> (0-based), or null when it has none.</summary>
        public string MacroName(int macro) => TryGetText(MacroNameId(macro), out string t) ? t : null;

        /// <summary>
        /// <see cref="ResolveWavetable(out int)"/>, with each oscillator's table taken from its name in
        /// <see cref="texts"/> where there is one: the name's index in <paramref name="tables"/>. A name
        /// the set does not hold gives the first table, and is returned in
        /// <paramref name="unknownTable"/> (the first such name) for the caller to warn about.
        /// </summary>
        public float[] ResolveWavetable(WavetableSet tables, out int unknown, out string unknownTable)
        {
            float[] values = ResolveWavetable(out unknown);
            unknownTable = null;
            for (int j = 0; j < WavetableParameters.Oscillators; j++)
            {
                WavetableParam p = WavetableParameters.Osc(j, WavetableParam.Osc1Table);
                if (!TryGetText(p.ToString(), out string tableName)) continue;
                int index = tables != null ? tables.IndexOf(tableName) : -1;
                if (index < 0)
                {
                    unknownTable ??= tableName;
                    index = 0;
                }
                values[(int)p] = index;
            }
            return values;
        }

        /// <summary>The subtractive synthesizer's <see cref="instrument"/>: empty (phase 4, M13).</summary>
        public const string SubtractiveInstrument = "";

        public const string ResonatorInstrument = "Resonator";

        public bool IsResonator => instrument == ResonatorInstrument;

        public const string WavetableInstrument = "Wavetable";

        public bool IsWavetable => instrument == WavetableInstrument;

        /// <summary>A chain of effects (phase 8, M5): <see cref="EffectPatches"/> says how it is stored.</summary>
        public const string EffectsInstrument = "Effects";

        public bool IsEffects => instrument == EffectsInstrument;

        /// <summary>The semi-modular instrument (phase 8, M13): <see cref="SemiModularPatches"/> says how it is stored.</summary>
        public const string SemiModularInstrument = "SemiModular";

        public bool IsSemiModular => instrument == SemiModularInstrument;

        /// <summary>The instrument's name for a message: "subtractive synth" or "resonator".</summary>
        public static string InstrumentLabel(string instrument) =>
            instrument == ResonatorInstrument ? "resonator" : instrument == WavetableInstrument ? "wavetable synth" :
            instrument == EffectsInstrument ? "effects" : instrument == SemiModularInstrument ? "semi-modular synth" : "subtractive synth";

        /// <summary>A wavetable patch holding every persisted parameter at its default (phase 5, M10).</summary>
        public static SynthPatch CreateWavetableDefault(string name = "Init") => CreateDefault(WavetableParameters.Table, WavetableInstrument, name);

        /// <summary>The value of every wavetable parameter, indexed by <see cref="WavetableParam"/> and clamped: stored values for persisted parameters, defaults otherwise.</summary>
        public float[] ResolveWavetable(out int unknown) => Resolve(WavetableParameters.Table, out unknown);

        public float[] ResolveWavetable() => ResolveWavetable(out _);

        /// <summary>A resonator patch holding every parameter at its default.</summary>
        public static SynthPatch CreateResonatorDefault(string name = "Init") => CreateDefault(ResonatorParameters.Table, ResonatorInstrument, name);

        /// <summary>Stores a resonator parameter's value (clamped).</summary>
        public void Set(ResonatorParam parameter, float value) => Set(ResonatorParameters.Table, (int)parameter, value);

        /// <summary>The value of every resonator parameter, indexed by <see cref="ResonatorParam"/> and clamped; defaults for missing entries.</summary>
        public float[] ResolveResonator(out int unknown) => Resolve(ResonatorParameters.Table, out unknown);

        public float[] ResolveResonator() => ResolveResonator(out _);

        /// <summary>A subtractive patch holding every persisted parameter at its default.</summary>
        public static SynthPatch CreateDefault(string name = "Init") => CreateDefault(SubtractiveParameters.Table, SubtractiveInstrument, name);

        /// <summary>A patch for an instrument, holding every parameter its table persists at its default.</summary>
        public static SynthPatch CreateDefault(ParamTable table, string instrument, string name = "Init")
        {
            var patch = new SynthPatch { name = name, instrument = instrument };
            for (int p = 0; p < table.Count; p++)
                if (table[p].persist) patch.entries.Add(new PatchEntry(table[p].id, table[p].spec.defaultValue));
            return patch;
        }

        public SynthPatch Clone() =>
            new SynthPatch
            {
                name = name, formatVersion = formatVersion, entries = new List<PatchEntry>(entries), instrument = instrument,
                texts = texts != null ? new List<PatchText>(texts) : new List<PatchText>(),
                tags = tags != null ? new List<string>(tags) : new List<string>(),
                envelopes = envelopes != null ? envelopes.ConvertAll(e => e?.Clone()) : new List<PatchEnvelope>(),
            };

        int IndexOf(string id)
        {
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].id == id) return i;
            return -1;
        }

        /// <summary>The stored value of a parameter; false when the patch has no entry for it.</summary>
        public bool TryGet(SubtractiveParam parameter, out float value)
        {
            int i = IndexOf(SubtractiveParameters.Table[(int)parameter].id);
            value = i >= 0 ? entries[i].value : 0f;
            return i >= 0;
        }

        /// <summary>Stores a persisted parameter's value (clamped); does nothing for a performance parameter.</summary>
        public void Set(SubtractiveParam parameter, float value) => Set(SubtractiveParameters.Table, (int)parameter, value);

        /// <summary>Stores the value (clamped) of a parameter of <paramref name="table"/>; does nothing for one it does not persist.</summary>
        public void Set(ParamTable table, int parameter, float value)
        {
            ref readonly ParamInfo info = ref table[parameter];
            if (info.persist) SetEntry(info.id, info.spec.Clamp(value));
        }

        /// <summary>
        /// Sets the entry named <paramref name="id"/> (a stored parameter's enum name) to a value
        /// already clamped. Once the entry exists this allocates nothing (phase 4, M4: streams write
        /// the patch every frame).
        /// </summary>
        public void SetEntry(string id, float value)
        {
            var entry = new PatchEntry(id, value);
            int i = IndexOf(id);
            if (i >= 0) entries[i] = entry;
            else entries.Add(entry);
        }

        /// <summary>
        /// The value of every parameter of <paramref name="table"/>, by number and clamped: stored
        /// values for persisted parameters, defaults for missing entries and for performance
        /// parameters. <paramref name="unknown"/> counts entries naming no persisted parameter.
        /// </summary>
        public float[] Resolve(ParamTable table, out int unknown)
        {
            var values = new float[table.Count];
            for (int p = 0; p < values.Length; p++) values[p] = table[p].spec.defaultValue;
            unknown = 0;
            foreach (PatchEntry e in entries)
            {
                if (!table.TryFind(e.id, out int p) || !table[p].persist)
                {
                    unknown++;
                    continue;
                }
                values[p] = table[p].spec.Clamp(e.value);
            }
            return values;
        }

        /// <summary><see cref="Resolve(ParamTable, out int)"/> for the subtractive synthesizer, indexed by <see cref="SubtractiveParam"/>.</summary>
        public float[] Resolve(out int unknown) => Resolve(SubtractiveParameters.Table, out unknown);

        public float[] Resolve() => Resolve(out _);

        public string ToJson(bool pretty = true) => JsonUtility.ToJson(this, pretty);

        public static SynthPatch FromJson(string json) => JsonUtility.FromJson<SynthPatch>(json);
    }
}
