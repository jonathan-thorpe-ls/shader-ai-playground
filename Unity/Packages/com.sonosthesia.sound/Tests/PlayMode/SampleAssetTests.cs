// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and D8, M9).

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>A <c>.soundsample</c> file, its recording, and the store.</summary>
    public unsafe class SampleAssetTests
    {
        const string Folder = SoundFolders.Wavetables, Wav = Folder + "/SampleFixture.wav", Recipe = Folder + "/SampleFixture.soundsample";

        static float[] Recording() => Enumerable.Range(0, 22050).Select(i => (float)Math.Sin(2 * Math.PI * 220 * i / 44100)).ToArray();

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Recipe);
            AssetDatabase.DeleteAsset(Wav);
        }

        static void Import(string recipe)
        {
            File.WriteAllBytes(Wav, WavReader.WriteFloat(Recording(), 44100));
            File.WriteAllText(Recipe, recipe);
            AssetDatabase.ImportAsset(Wav, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(Recipe, ImportAssetOptions.ForceSynchronousImport);
        }

        [Test]
        public void ARecipeAndItsRecordingImport()
        {
            Import("{ \"name\": \"Fixture\", \"wav\": \"SampleFixture.wav\", \"root\": 57, \"loopStart\": 8000, \"loopEnd\": 20000, \"crossfade\": 0.02 }");
            var asset = AssetDatabase.LoadAssetAtPath<SampleAsset>(Recipe);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True);
            Assert.That(asset.sampleName, Is.EqualTo("Fixture"));
            Assert.That(asset.sampleRate, Is.EqualTo(44100f));
            Assert.That(asset.rootHz, Is.EqualTo(220f).Within(1e-3));
            Assert.That(asset.frames, Is.EqualTo(20000), "to the end of its loop");
            Assert.That(asset.loopStart, Is.EqualTo(8000));
            Assert.That(asset.samples[SampleDescriptor.Pad + 777], Is.EqualTo(Recording()[777]));
        }

        [Test]
        public void ARecipeThatIsWrongSaysSo()
        {
            LogAssert.Expect(LogType.Error, new Regex("SampleFixture.soundsample: a loop from 100 to 99999"));
            Import("{ \"wav\": \"SampleFixture.wav\", \"loopStart\": 100, \"loopEnd\": 99999 }");
            Assert.That(AssetDatabase.LoadAssetAtPath<SampleAsset>(Recipe), Is.Null);
        }

        [Test]
        public void TheStoreSharesOneCopyAndFreesItAfterTheLast()
        {
            SampleAsset asset = SampleAsset.Create("s", SampleBuilder.Build(Recording(), 44100, 220));
            try
            {
                int before = SampleStore.Count;
                Assert.That(SampleStore.Acquire(asset, out SampleDescriptor a), Is.True);
                Assert.That(SampleStore.Acquire(asset, out SampleDescriptor b), Is.True);
                Assert.That((IntPtr)a.samples, Is.EqualTo((IntPtr)b.samples), "one copy for two holders");
                Assert.That(a.Level(0)[500], Is.EqualTo(Recording()[500]));
                Assert.That(a.IsLooped, Is.False);
                SampleStore.Release(asset);
                Assert.That(SampleStore.References(asset), Is.EqualTo(1));
                SampleStore.Release(asset);
                Assert.That(SampleStore.Count, Is.EqualTo(before));
                Assert.That(SampleStore.Acquire(null, out SampleDescriptor none), Is.False);
                Assert.That(none.IsEmpty, Is.True);
            }
            finally { Object.DestroyImmediate(asset); }
        }
    }
}
