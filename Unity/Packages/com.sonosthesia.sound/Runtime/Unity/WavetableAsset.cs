// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2).

using Sonosthesia.Sound.Engine;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// An imported wavetable (phase 5 plan §5.2): the levels the builder made from a recipe, in one
    /// array, laid out as <see cref="WavetableData"/>. Made by the importer of <c>.wavetable</c>
    /// files, kept in the Library (the recipe is what git holds). Patches name it by
    /// <see cref="tableName"/>.
    /// </summary>
    public sealed class WavetableAsset : ScriptableObject
    {
        public string tableName;
        public int frameCount;
        [HideInInspector] public float[] samples;

        public int LevelCount => WavetableBuilder.LevelCount;
        public long Bytes => samples != null ? samples.LongLength * sizeof(float) : 0;
        public bool IsValid => samples != null && frameCount > 0 && samples.Length == WavetableBuilder.LevelCount * frameCount * WavetableBuilder.FrameSize;

        /// <summary>Fills the asset from built data.</summary>
        public void Set(string name, WavetableData data)
        {
            tableName = name;
            frameCount = data.frameCount;
            samples = data.samples;
        }

        /// <summary>Makes an asset in memory (tests, and a run-time import later).</summary>
        public static WavetableAsset Create(string name, WavetableData data)
        {
            var asset = CreateInstance<WavetableAsset>();
            asset.name = name;
            asset.Set(name, data);
            return asset;
        }

        /// <summary>
        /// Level 0 of frame <paramref name="frame"/> (for display: the whole cycle as drawn), copied
        /// into <paramref name="destination"/> of <see cref="WavetableBuilder.FrameSize"/> floats or
        /// fewer, by decimation.
        /// </summary>
        public void CopyFrame(int frame, float[] destination)
        {
            if (!IsValid || destination == null || destination.Length == 0) return;
            frame = Mathf.Clamp(frame, 0, frameCount - 1);
            int offset = frame * WavetableBuilder.FrameSize;
            int step = Mathf.Max(1, WavetableBuilder.FrameSize / destination.Length);
            for (int i = 0; i < destination.Length; i++) destination[i] = samples[offset + Mathf.Min(WavetableBuilder.FrameSize - 1, i * step)];
        }
    }
}
