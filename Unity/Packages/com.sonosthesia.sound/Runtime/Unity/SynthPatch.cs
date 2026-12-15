// SPDX-License-Identifier: MIT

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
    /// A set of parameter values for the subtractive synthesizer (phase 2 plan §7.2), serialisable
    /// by Unity and by <see cref="JsonUtility"/>. Entries are keyed by parameter id. When read,
    /// a missing entry takes the parameter's default and an unknown entry is ignored and counted;
    /// performance parameters (<see cref="ParamInfo.persist"/> false) are never stored.
    /// </summary>
    [Serializable]
    public sealed class SynthPatch
    {
        public const int CurrentFormatVersion = 1;

        public string name = "Init";
        public int formatVersion = CurrentFormatVersion;
        public List<PatchEntry> entries = new List<PatchEntry>();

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
            new SynthPatch { name = name, formatVersion = formatVersion, entries = new List<PatchEntry>(entries) };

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
