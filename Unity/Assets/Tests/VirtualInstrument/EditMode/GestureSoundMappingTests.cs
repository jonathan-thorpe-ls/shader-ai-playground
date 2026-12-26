using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Sonosthesia.VirtualInstrument.Demos.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.VirtualInstrument.SceneTests
{
    /// <summary>
    /// The mappings from a gesture to a synthesizer that the package keeps as assets, held to the code
    /// they are written from, and the common words of the four patches of Phase 1.
    /// </summary>
    public sealed class GestureSoundMappingTests
    {
        private readonly List<Object> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private T Keep<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        // ------------------------------------------------------------------ the default mappings and the patches' words

        [Test]
        public void TheDefaultAssetsAreTheCodesAndANeutralGestureChangesNothing([Values(false, true)] bool shared)
        {
            string path = shared ? GestureSoundMappings.ToSharedPath : GestureSoundMappings.ToVoicePath;
            SoundMapping asset = AssetDatabase.LoadAssetAtPath<SoundMapping>(path);
            Assert.That(asset, Is.Not.Null, path);
            SoundMapping code = Keep(shared ? GestureSoundMappings.ToShared() : GestureSoundMappings.ToVoice());
            Assert.That(EditorJsonUtility.ToJson(asset), Is.EqualTo(EditorJsonUtility.ToJson(code)));
            ChannelSchema output = shared ? SoundSharedSchema.Schema : SoundVoiceSchema.Schema;
            foreach (SoundMappingRow row in asset.Rows)
            {
                Assert.That(SoundMapping.TryResolve(row, GestureSchema.Schema, output, out _, out _, out _, out string error), Is.True, error);
                GestureField field = ((GestureField[])Enum.GetValues(typeof(GestureField))).First(f =>
                    GestureSchema.FieldName(f, out int c) + (c < 0 ? "" : c == 0 ? ".x" : ".y") == row.input);
                Assert.That(row.Amount(GestureSchema.NeutralOf(field)), Is.EqualTo(0f), $"{row.input} to {row.output}");
                GestureSchema.RangeOf(field, out float min, out float max);
                Assert.That((row.from, row.to), Is.EqualTo((min, max)), $"{row.input}: its whole range");
            }
        }

        [Test]
        public void ThePatchesHaveTheCommonWords([Values] Phase1Patch patch)
        {
            SynthPatch made = VirtualInstrumentPhase1Patches.ReadPatch(patch);
            Assert.That(SoundWords.FindDuplicate(WavetableParameters.Macros, made.MacroName), Is.Null);
            string[] words = SoundWords.All.Where(w => SoundWords.Find(w, WavetableParameters.Macros, made.MacroName) >= 0).ToArray();
            string[] expected = patch switch
            {
                Phase1Patch.BowedGlass => new[] { "brightness", "motion", "air", "body", "ring" },
                Phase1Patch.Breath => new[] { "brightness", "motion", "air", "ring" },
                _ => new[] { "brightness", "grit", "motion", "air", "ring" },
            };
            Assert.That(words, Is.EqualTo(expected));
        }
    }
}
