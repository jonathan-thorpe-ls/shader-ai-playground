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

    /// <summary>
    /// A set of parameter values for an instrument (phase 2 plan §7.2), serialisable by Unity and
    /// by <see cref="JsonUtility"/>. Entries are keyed by parameter id. When read, a missing entry
    /// takes the parameter's default and an unknown entry is ignored and counted; performance
    /// parameters (<see cref="ParamInfo.persist"/> false) are never stored. <see cref="instrument"/>
    /// names the instrument (phase 4, M13): empty (and absent from older files) for the subtractive
    /// synthesizer, <see cref="ResonatorInstrument"/> for the scraped resonator, whose entries are
    /// <see cref="ResonatorParam"/> ids.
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

        public const string ResonatorInstrument = "Resonator";

        public bool IsResonator => instrument == ResonatorInstrument;

        /// <summary>The instrument's name for a message: "subtractive synth" or "resonator".</summary>
        public static string InstrumentLabel(string instrument) => instrument == ResonatorInstrument ? "resonator" : "subtractive synth";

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
            new SynthPatch { name = name, formatVersion = formatVersion, entries = new List<PatchEntry>(entries), instrument = instrument };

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
