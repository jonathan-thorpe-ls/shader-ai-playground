// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 2 plan §7.2; the instrument field, phase 4 plan §5.6, M13).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using UnityEngine;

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

        /// <summary>The instrument's name for a message: "subtractive synth" or "resonator".</summary>
        public static string InstrumentLabel(string instrument) =>
            instrument == ResonatorInstrument ? "resonator" : instrument == WavetableInstrument ? "wavetable synth" : "subtractive synth";

        /// <summary>A wavetable patch holding every persisted parameter at its default (phase 5, M10).</summary>
        public static SynthPatch CreateWavetableDefault(string name = "Init")
        {
            var patch = new SynthPatch { name = name, instrument = WavetableInstrument };
            for (int p = 0; p < WavetableParameters.Count; p++)
            {
                ParamInfo info = WavetableParameters.Info((WavetableParam)p);
                if (info.persist) patch.entries.Add(new PatchEntry(info.id, info.spec.defaultValue));
            }
            return patch;
        }

        /// <summary>The value of every wavetable parameter, indexed by <see cref="WavetableParam"/> and clamped: stored values for persisted parameters, defaults otherwise.</summary>
        public float[] ResolveWavetable(out int unknown)
        {
            var values = new float[WavetableParameters.Count];
            for (int p = 0; p < values.Length; p++) values[p] = WavetableParameters.Spec((WavetableParam)p).defaultValue;
            unknown = 0;
            foreach (PatchEntry e in entries)
            {
                if (!WavetableParameters.TryParse(e.id, out WavetableParam p) || !WavetableParameters.Info(p).persist)
                {
                    unknown++;
                    continue;
                }
                values[(int)p] = WavetableParameters.Spec(p).Clamp(e.value);
            }
            return values;
        }

        public float[] ResolveWavetable() => ResolveWavetable(out _);

        /// <summary>A resonator patch holding every parameter at its default.</summary>
        public static SynthPatch CreateResonatorDefault(string name = "Init")
        {
            var patch = new SynthPatch { name = name, instrument = ResonatorInstrument };
            for (int p = 0; p < ResonatorParameters.Count; p++)
            {
                ParamInfo info = ResonatorParameters.Info((ResonatorParam)p);
                if (info.persist) patch.entries.Add(new PatchEntry(info.id, info.spec.defaultValue));
            }
            return patch;
        }

        /// <summary>Stores a resonator parameter's value (clamped).</summary>
        public void Set(ResonatorParam parameter, float value) =>
            SetEntry(parameter.ToString(), ResonatorParameters.Spec(parameter).Clamp(value));

        /// <summary>The value of every resonator parameter, indexed by <see cref="ResonatorParam"/> and clamped; defaults for missing entries.</summary>
        public float[] ResolveResonator(out int unknown)
        {
            var values = new float[ResonatorParameters.Count];
            for (int p = 0; p < values.Length; p++) values[p] = ResonatorParameters.Spec((ResonatorParam)p).defaultValue;
            unknown = 0;
            foreach (PatchEntry e in entries)
            {
                if (!ResonatorParameters.TryParse(e.id, out ResonatorParam p))
                {
                    unknown++;
                    continue;
                }
                values[(int)p] = ResonatorParameters.Spec(p).Clamp(e.value);
            }
            return values;
        }

        public float[] ResolveResonator() => ResolveResonator(out _);

        /// <summary>A patch holding every persisted parameter at its default.</summary>
        public static SynthPatch CreateDefault(string name = "Init")
        {
            var patch = new SynthPatch { name = name };
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                ParamInfo info = SubtractiveParameters.Info((SubtractiveParam)p);
                if (info.persist) patch.entries.Add(new PatchEntry(info.id, info.spec.defaultValue));
            }
            return patch;
        }

        public SynthPatch Clone() =>
            new SynthPatch
            {
                name = name, formatVersion = formatVersion, entries = new List<PatchEntry>(entries), instrument = instrument,
                texts = texts != null ? new List<PatchText>(texts) : new List<PatchText>(),
                tags = tags != null ? new List<string>(tags) : new List<string>(),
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
            int i = IndexOf(parameter.ToString());
            value = i >= 0 ? entries[i].value : 0f;
            return i >= 0;
        }

        /// <summary>Stores a persisted parameter's value (clamped); does nothing for a performance parameter.</summary>
        public void Set(SubtractiveParam parameter, float value)
        {
            ParamInfo info = SubtractiveParameters.Info(parameter);
            if (!info.persist) return;
            var entry = new PatchEntry(info.id, info.spec.Clamp(value));
            int i = IndexOf(info.id);
            if (i >= 0) entries[i] = entry;
            else entries.Add(entry);
        }

        /// <summary>
        /// Sets the entry named <paramref name="id"/> (a stored parameter's enum name) to a value
        /// already clamped, without reading the parameter's metadata, which allocates: once the
        /// entry exists this allocates nothing (phase 4, M4: streams write the patch every frame).
        /// </summary>
        public void SetEntry(string id, float value)
        {
            var entry = new PatchEntry(id, value);
            int i = IndexOf(id);
            if (i >= 0) entries[i] = entry;
            else entries.Add(entry);
        }

        /// <summary>
        /// The value of every parameter, indexed by <see cref="SubtractiveParam"/> and clamped:
        /// stored values for persisted parameters, defaults for missing entries and for
        /// performance parameters. <paramref name="unknown"/> counts entries naming no
        /// persisted parameter.
        /// </summary>
        public float[] Resolve(out int unknown)
        {
            var values = new float[SubtractiveParameters.Count];
            for (int p = 0; p < values.Length; p++) values[p] = SubtractiveParameters.Spec((SubtractiveParam)p).defaultValue;
            unknown = 0;
            foreach (PatchEntry e in entries)
            {
                if (!SubtractiveParameters.TryParse(e.id, out SubtractiveParam p) || !SubtractiveParameters.Info(p).persist)
                {
                    unknown++;
                    continue;
                }
                values[(int)p] = SubtractiveParameters.Spec(p).Clamp(e.value);
            }
            return values;
        }

        public float[] Resolve() => Resolve(out _);

        public string ToJson(bool pretty = true) => JsonUtility.ToJson(this, pretty);

        public static SynthPatch FromJson(string json) => JsonUtility.FromJson<SynthPatch>(json);
    }
}
