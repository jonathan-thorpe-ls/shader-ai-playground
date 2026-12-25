// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and D8, M13), on the pattern of WavetableSet.cs.

using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>The samples a semi-modular instrument's patches may name, in the order a chooser lists them.</summary>
    [CreateAssetMenu(menuName = "Sonosthesia/Sound/Sample Set", fileName = "SampleSet")]
    public sealed class SampleSet : ScriptableObject
    {
        public SampleAsset[] samples = new SampleAsset[0];

        public int Count => samples != null ? samples.Length : 0;

        /// <summary>The index of the sample named <paramref name="sampleName"/> (ordinal), or -1.</summary>
        public int IndexOf(string sampleName)
        {
            if (samples == null) return -1;
            for (int i = 0; i < samples.Length; i++)
                if (samples[i] != null && samples[i].sampleName == sampleName) return i;
            return -1;
        }

        /// <summary>The name of sample <paramref name="index"/>, or null.</summary>
        public string NameOf(int index) => (uint)index < (uint)Count && samples[index] != null ? samples[index].sampleName : null;
    }
}
