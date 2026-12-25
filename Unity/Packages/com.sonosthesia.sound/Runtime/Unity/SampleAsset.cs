// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and D8, M9).

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// An imported sample: the levels <see cref="SampleBuilder"/> made of a recording, in one array,
    /// laid out as <see cref="SampleDescriptor"/> reads it. Made by the importer of
    /// <c>.soundsample</c> files. Patches name it by <see cref="sampleName"/>.
    /// </summary>
    public sealed class SampleAsset : ScriptableObject
    {
        public string sampleName;
        public int frames;
        /// <summary>-1 for a sample with no loop.</summary>
        public int loopStart = -1;
        public float sampleRate, rootHz;
        [HideInInspector] public float[] samples;

        public long Bytes => samples != null ? samples.LongLength * sizeof(float) : 0;
        public float Seconds => sampleRate > 0f ? frames / sampleRate : 0f;
        public bool IsValid => samples != null && frames > 0 && loopStart < frames && sampleRate > 0f && rootHz > 0f && samples.LongLength == SampleDescriptor.TotalLength(frames);

        public static SampleAsset Create(string name, SampleData data)
        {
            var asset = CreateInstance<SampleAsset>();
            asset.name = asset.sampleName = name;
            asset.frames = data.frames;
            asset.loopStart = data.loopStart;
            asset.sampleRate = data.sampleRate;
            asset.rootHz = data.rootHz;
            asset.samples = data.samples;
            return asset;
        }
    }
}
