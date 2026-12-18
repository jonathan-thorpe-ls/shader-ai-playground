// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2).

using System;
using System.IO;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>The imported tables, the WAV recipe and the store (phase 5 plan §5.2, M2).</summary>
    public unsafe class WavetableAssetTests
    {
        const string Folder = "Assets/Wavetables";

        static ulong Hash(float[] samples) => GoldenRenderTests.Hash(samples);

        [Test, Category("P5M2")]
        public void EveryFactoryRecipeImportsToAValidTable()
        {
            string[] guids = AssetDatabase.FindAssets("", new[] { Folder });
            int tables = 0;
            long bytes = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".wavetable")) continue;
                var asset = AssetDatabase.LoadAssetAtPath<WavetableAsset>(path);
                Assert.That(asset, Is.Not.Null, path);
                Assert.That(asset.IsValid, Is.True, path);
                Assert.That(asset.frameCount, Is.EqualTo(32), path);
                tables++;
                bytes += asset.Bytes;
            }
            Assert.That(tables, Is.EqualTo(16));
            Debug.Log(FormattableString.Invariant($"P5M2 imported: {tables} tables, {bytes / 1048576.0:F1} MB in all, {bytes / (double)tables / 1048576.0:F2} MB each"));
        }

        [Test, Category("P5M2")]
        public void ImportingTheSameRecipeTwiceGivesTheSameBytes()
        {
            const string path = Folder + "/Vowels.wavetable";
            ulong before = Hash(AssetDatabase.LoadAssetAtPath<WavetableAsset>(path).samples);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            ulong after = Hash(AssetDatabase.LoadAssetAtPath<WavetableAsset>(path).samples);
            Assert.That(after, Is.EqualTo(before));
        }

        /// <summary>A WAV file of a table's level-0 frames, read back and cut into frames, builds the same table (plan M2).</summary>
        [Test, Category("P5M2")]
        public void AWavRecipeRoundTripsAKnownTable()
        {
            WavetableData known = WavetableGenerators.Build(new WavetableRecipe { name = "k", generator = "Basics", frames = 8 });
            var concatenated = new float[known.frameCount * WavetableBuilder.FrameSize];
            Array.Copy(known.samples, 0, concatenated, 0, concatenated.Length);
            byte[] wav = WavReader.WriteFloat(concatenated, 48000);
            float[] read = WavReader.ReadMono(wav);
            Assert.That(read, Is.EqualTo(concatenated));
            WavetableData again = WavetableBuilder.Build(WavetableImporter.CutFrames(read, WavetableBuilder.FrameSize, 64));
            Assert.That(again.frameCount, Is.EqualTo(known.frameCount));
            for (int i = 0; i < known.samples.Length; i++)
                Assert.That(again.samples[i], Is.EqualTo(known.samples[i]).Within(1e-6), "sample " + i);
        }

        [Test, Category("P5M2")]
        public void AWavRecipeFileImports()
        {
            const string wavPath = Folder + "/RoundTripFixture.wav", recipePath = Folder + "/RoundTripFixture.wavetable";
            try
            {
                WavetableData known = WavetableGenerators.Build(new WavetableRecipe { name = "k", generator = "OddEven", frames = 4 });
                var frames = new float[4 * WavetableBuilder.FrameSize];
                Array.Copy(known.samples, 0, frames, 0, frames.Length);
                File.WriteAllBytes(wavPath, WavReader.WriteFloat(frames, 48000));
                File.WriteAllText(recipePath, "{ \"name\": \"Round Trip\", \"wav\": \"RoundTripFixture.wav\", \"frameLength\": 2048, \"frames\": 64 }");
                AssetDatabase.ImportAsset(wavPath, ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(recipePath, ImportAssetOptions.ForceSynchronousImport);
                var asset = AssetDatabase.LoadAssetAtPath<WavetableAsset>(recipePath);
                Assert.That(asset, Is.Not.Null);
                Assert.That(asset.tableName, Is.EqualTo("Round Trip"));
                Assert.That(asset.frameCount, Is.EqualTo(4));
                for (int i = 0; i < known.samples.Length; i++)
                    Assert.That(asset.samples[i], Is.EqualTo(known.samples[i]).Within(1e-6), "sample " + i);
            }
            finally
            {
                AssetDatabase.DeleteAsset(recipePath);
                AssetDatabase.DeleteAsset(wavPath);
            }
        }

        [Test, Category("P5M2")]
        public void TheStoreSharesOneCopyAndFreesItAfterTheLast()
        {
            WavetableAsset asset = WavetableAsset.Create("t", WavetableGenerators.Build(new WavetableRecipe { name = "t", generator = "Glass", frames = 2 }));
            try
            {
                int before = WavetableStore.Count;
                Assert.That(WavetableStore.Acquire(asset, out WavetableDescriptor a), Is.True);
                Assert.That(WavetableStore.Acquire(asset, out WavetableDescriptor b), Is.True);
                Assert.That(WavetableStore.Count, Is.EqualTo(before + 1));
                Assert.That((IntPtr)a.samples, Is.EqualTo((IntPtr)b.samples), "one copy for two holders");
                Assert.That(WavetableStore.References(asset), Is.EqualTo(2));
                Assert.That(a.frameCount, Is.EqualTo(2));
                Assert.That(a.Cycle(3, 1)[17], Is.EqualTo(asset.samples[(3 * 2 + 1) * WavetableBuilder.FrameSize + 17]));
                WavetableStore.Release(asset);
                Assert.That(WavetableStore.Count, Is.EqualTo(before + 1), "one holder left");
                WavetableStore.Release(asset);
                Assert.That(WavetableStore.Count, Is.EqualTo(before), "freed after the last");
                Assert.That(WavetableStore.References(asset), Is.EqualTo(0));
                Assert.That(WavetableStore.Acquire(null, out WavetableDescriptor none), Is.False);
                Assert.That(none.IsEmpty, Is.True);
            }
            finally { Object.DestroyImmediate(asset); }
        }
    }
}
