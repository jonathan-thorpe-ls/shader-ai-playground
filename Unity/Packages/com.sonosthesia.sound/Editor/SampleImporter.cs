// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and D8, M9).

using System;
using System.IO;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>What a <c>.soundsample</c> file says (JSON): of the WAV file beside it, or of the generator that makes its sound.</summary>
    [Serializable]
    public sealed class SampleRecipe
    {
        /// <summary>The name patches use for the sample.</summary>
        public string name;
        /// <summary>One of <see cref="SampleGenerators.Names"/>, which makes the sound (M15); empty when <see cref="wav"/> is set.</summary>
        public string generator;
        public int seed = 1;
        /// <summary>How long a generated sound is.</summary>
        public float seconds = 4f;
        /// <summary>A WAV file in the same folder; its first channel is read.</summary>
        public string wav;
        /// <summary>The note it was recorded at, middle C being 60. A part of a semitone is allowed.</summary>
        public float root = 60f;
        /// <summary>The first frame of the loop, and the frame after its last; an end of 0 for no loop.</summary>
        public int loopStart, loopEnd;
        /// <summary>Seconds over which the loop's end passes into what comes before its start.</summary>
        public float crossfade = 0.05f;
    }

    /// <summary>Imports a <c>.soundsample</c> recipe into a <see cref="SampleAsset"/>. The same recipe and recording import to the same bytes.</summary>
    [ScriptedImporter(2, "soundsample")]
    public sealed class SampleImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            try
            {
                SampleRecipe recipe = JsonUtility.FromJson<SampleRecipe>(File.ReadAllText(ctx.assetPath)) ?? throw new InvalidDataException("empty recipe.");
                string name = string.IsNullOrEmpty(recipe.name) ? Path.GetFileNameWithoutExtension(ctx.assetPath) : recipe.name;
                float rootHz = 440f * Mathf.Pow(2f, (recipe.root - 69f) / 12f);
                float[] recording;
                int sampleRate = SampleGenerators.SampleRate;
                if (!string.IsNullOrEmpty(recipe.wav))
                {
                    string wav = Path.Combine(Path.GetDirectoryName(ctx.assetPath) ?? "", recipe.wav).Replace('\\', '/');
                    ctx.DependsOnSourceAsset(wav);
                    recording = WavReader.ReadMono(File.ReadAllBytes(wav), out sampleRate);
                }
                else if (!string.IsNullOrEmpty(recipe.generator)) recording = SampleGenerators.Render(recipe.generator, (uint)Math.Max(1, recipe.seed), recipe.seconds, rootHz);
                else throw new InvalidDataException("the recipe names neither a WAV file nor a generator.");
                SampleAsset asset = SampleAsset.Create(name, SampleBuilder.Build(recording, sampleRate, rootHz, recipe.loopStart, recipe.loopEnd, recipe.crossfade));
                ctx.AddObjectToAsset("sample", asset);
                ctx.SetMainObject(asset);
            }
            catch (Exception e)
            {
                ctx.LogImportError($"{ctx.assetPath}: {e.Message}");
            }
        }
    }
}
