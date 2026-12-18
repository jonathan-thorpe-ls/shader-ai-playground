// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2).

using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>The tables a wavetable generator's patches may name (phase 5 plan §5.2), in the order a chooser lists them.</summary>
    [CreateAssetMenu(menuName = "Sonosthesia/Sound/Wavetable Set", fileName = "WavetableSet")]
    public sealed class WavetableSet : ScriptableObject
    {
        public WavetableAsset[] tables = new WavetableAsset[0];

        public int Count => tables != null ? tables.Length : 0;

        /// <summary>The table named <paramref name="tableName"/> (ordinal), or null.</summary>
        public WavetableAsset Find(string tableName)
        {
            if (tables == null || string.IsNullOrEmpty(tableName)) return null;
            foreach (WavetableAsset t in tables)
                if (t != null && t.tableName == tableName) return t;
            return null;
        }

        /// <summary>The index of the table named <paramref name="tableName"/>, or -1.</summary>
        public int IndexOf(string tableName)
        {
            if (tables == null) return -1;
            for (int i = 0; i < tables.Length; i++)
                if (tables[i] != null && tables[i].tableName == tableName) return i;
            return -1;
        }

        public WavetableAsset First => tables != null && tables.Length > 0 ? tables[0] : null;
    }
}
