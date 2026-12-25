// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and D8, M9).

using Sonosthesia.Sound.Dsp;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>One native copy of each sample in use, as <see cref="WavetableStore"/> keeps for tables. Main thread only.</summary>
    [NoAutoStaticsCleanup]
    public static unsafe class SampleStore
    {
        static readonly NativeCopies<SampleAsset> Copies = new NativeCopies<SampleAsset>();

        public static int Count => Copies.Count;
        public static long NativeBytes => Copies.Bytes;
        public static int References(SampleAsset asset) => Copies.References(asset);

        /// <summary>A descriptor of the sample's copy, and one more reference to it. False, and empty, for a missing or invalid asset.</summary>
        public static bool Acquire(SampleAsset asset, out SampleDescriptor descriptor)
        {
            descriptor = default;
            if (asset == null || !asset.IsValid) return false;
            descriptor = new SampleDescriptor
            {
                samples = Copies.Acquire(asset, asset.samples), frames = asset.frames, loopStart = asset.loopStart, sampleRate = asset.sampleRate, rootHz = asset.rootHz,
            };
            return true;
        }

        public static void Release(SampleAsset asset) => Copies.Release(asset);
    }
}
