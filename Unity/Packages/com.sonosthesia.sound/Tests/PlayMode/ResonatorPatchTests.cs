// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Sonosthesia.Sound.Editor;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// The resonator's patches and presets, and the patch's instrument field (phase 4 plan §5.6,
    /// M13). Edit Mode, with a temporary user folder.
    /// </summary>
    public class ResonatorPatchTests
    {
        string _folder;
        readonly List<GameObject> _objects = new List<GameObject>();

        [SetUp]
        public void SetUp() =>
            _folder = Path.Combine(Path.GetTempPath(), "SonosthesiaResonatorPresetTests_" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects) Object.DestroyImmediate(go);
            _objects.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        T Make<T>(bool presets, IEnumerable<string> factory = null) where T : SynthGeneratorBase
        {
            var go = new GameObject(typeof(T).Name);
            _objects.Add(go);
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var generator = go.AddComponent<T>();
            generator.playOnEnable = false;
            if (presets)
            {
                var p = go.AddComponent<SynthPresets>();
                p.userFolderOverride = _folder;
                foreach (string json in factory ?? Array.Empty<string>()) p.factoryPatches.Add(new TextAsset(json));
            }
            go.SetActive(true);
            return generator;
        }

        static float[] Targets(ResonatorGenerator r) =>
            Enumerable.Range(0, ResonatorParameters.Count).Select(p => r.GetParameterTarget((ResonatorParam)p)).ToArray();

        static float[] Targets(SubtractiveSynthGenerator s) =>
            Enumerable.Range(0, SubtractiveParameters.Count).Select(p => s.GetParameterTarget((SubtractiveParam)p)).ToArray();

        static string Asset(string name) => AssetDatabase.LoadAssetAtPath<TextAsset>(SoundFolders.Patches + "/" + name + ".json").text;

        [Test] // Phase 4, M13
        public void ResonatorPatchRoundTripsThroughTheUserFolder()
        {
            ResonatorGenerator a = Make<ResonatorGenerator>(true);
            a.SetParameter(ResonatorParam.Tune, 52.5f);
            a.SetParameter(ResonatorParam.Shape, 1.4f);
            a.SetParameter(ResonatorParam.Modes, 9f);
            a.SetParameter(ResonatorParam.Roughness, 0.83f);
            a.SetParameter(ResonatorParam.MasterGainDb, -20f);
            SynthPresets presetsA = a.GetComponent<SynthPresets>();
            Assert.That(presetsA.SaveAs("My Plate", out string error), Is.True, error);
            string file = Path.Combine(_folder, "My Plate.json");
            Assert.That(File.Exists(file), Is.True);
            StringAssert.Contains("\"instrument\": \"Resonator\"", File.ReadAllText(file));

            ResonatorGenerator b = Make<ResonatorGenerator>(true);
            SynthPresets presetsB = b.GetComponent<SynthPresets>();
            int index = presetsB.Library.IndexOf("My Plate");
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            Assert.That(presetsB.Select(index), Is.True);
            Assert.That(Targets(b), Is.EqualTo(Targets(a)));
            Assert.That(presetsB.CurrentName, Is.EqualTo("My Plate"));
            Assert.That(presetsB.Modified, Is.False);
            b.SetParameter(ResonatorParam.Width, 0.1f);
            Assert.That(presetsB.Modified, Is.True, "a stored parameter's change marks the preset modified");
        }

        [Test] // Phase 4, M13
        public void ResonatorUserPatchesHaveTheirOwnFolder()
        {
            ResonatorGenerator r = Make<ResonatorGenerator>(false);
            SubtractiveSynthGenerator s = Make<SubtractiveSynthGenerator>(false);
            Assert.That(r.UserPatchFolderName, Is.EqualTo("ResonatorPatches"));
            Assert.That(s.UserPatchFolderName, Is.EqualTo(SynthPresets.UserFolderName));
        }

        [Test] // Phase 4, M13
        public void AnOldSubtractivePatchFileLoadsAsBefore()
        {
            // A file written before the instrument field existed: Ladder Bass as committed in phase 2.
            string json = Asset("LadderBass");
            StringAssert.DoesNotContain("instrument", json);
            SynthPatch patch = SynthPatch.FromJson(json);
            Assert.That(patch.instrument, Is.EqualTo(""));
            Assert.That(patch.IsResonator, Is.False);
            SubtractiveSynthGenerator s = Make<SubtractiveSynthGenerator>(false);
            Assert.That(s.ApplyPatch(patch), Is.True);
            float[] expected = patch.Resolve();
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                if (SubtractiveParameters.Info((SubtractiveParam)p).persist)
                    Assert.That(s.GetParameterTarget((SubtractiveParam)p), Is.EqualTo(expected[p]), ((SubtractiveParam)p).ToString());
        }

        [Test] // Phase 4, M13
        public void TheSynthRefusesAResonatorPatchWithAMessage()
        {
            SubtractiveSynthGenerator s = Make<SubtractiveSynthGenerator>(false);
            float[] before = Targets(s);
            LogAssert.Expect(LogType.Warning, new Regex("\"Wooden Bar\" is a patch for the resonator, not the subtractive synth"));
            Assert.That(s.ApplyPatch(SynthPatch.FromJson(Asset("WoodenBar"))), Is.False);
            Assert.That(Targets(s), Is.EqualTo(before), "nothing changed");
        }

        [Test] // Phase 4, M13
        public void TheResonatorRefusesASynthPatchWithAMessage()
        {
            ResonatorGenerator r = Make<ResonatorGenerator>(false);
            float[] before = Targets(r);
            LogAssert.Expect(LogType.Warning, new Regex("\"Ladder Bass\" is a patch for the subtractive synth, not the resonator"));
            Assert.That(r.ApplyPatch(SynthPatch.FromJson(Asset("LadderBass"))), Is.False);
            Assert.That(Targets(r), Is.EqualTo(before), "nothing changed");
        }

        [Test] // Phase 4, M13
        public void PresetsListOnlyTheirInstrumentsFactoryPatches()
        {
            string[] factory = { Asset("Init"), Asset("LadderBass"), Asset("SteelString"), Asset("WoodenBar"), Asset("BronzePlate") };
            ResonatorGenerator r = Make<ResonatorGenerator>(true, factory);
            SubtractiveSynthGenerator s = Make<SubtractiveSynthGenerator>(true, factory);
            Assert.That(r.GetComponent<SynthPresets>().Library.Entries.Select(e => e.name), Is.EqualTo(new[] { "Steel String", "Wooden Bar", "Bronze Plate" }));
            Assert.That(s.GetComponent<SynthPresets>().Library.Entries.Select(e => e.name), Is.EqualTo(new[] { "Init", "Ladder Bass" }));
            SynthPresets presets = r.GetComponent<SynthPresets>();
            Assert.That(presets.Next(), Is.True);
            Assert.That(r.GetParameterTarget(ResonatorParam.Shape), Is.EqualTo(0f));
            Assert.That(presets.Next(), Is.True);
            Assert.That(r.GetParameterTarget(ResonatorParam.Shape), Is.EqualTo(1f));
            Assert.That(presets.Next(), Is.True);
            Assert.That(r.GetParameterTarget(ResonatorParam.Shape), Is.EqualTo(2f));
        }

        [Test] // Phase 4, M13
        public void FactoryResonatorPatchesAreOnePerShapeAndQuiet()
        {
            var shapes = new List<float>();
            foreach (string name in new[] { "SteelString", "WoodenBar", "BronzePlate" })
            {
                SynthPatch patch = SynthPatch.FromJson(Asset(name));
                Assert.That(patch.IsResonator, Is.True, name);
                float[] values = patch.ResolveResonator(out int unknown);
                Assert.That(unknown, Is.EqualTo(0), name);
                Assert.That(patch.entries.Count, Is.EqualTo(ResonatorParameters.Count), $"{name} sets every parameter");
                Assert.That(values[(int)ResonatorParam.MasterGainDb], Is.LessThanOrEqualTo(-12f), $"{name}: rule 8, −12 dB");
                shapes.Add(values[(int)ResonatorParam.Shape]);
            }
            Assert.That(shapes, Is.EqualTo(new[] { 0f, 1f, 2f }));
        }

        [Test] // Phase 4, M13
        public void InitialiseGivesTheResonatorDefaults()
        {
            ResonatorGenerator r = Make<ResonatorGenerator>(true);
            r.SetParameter(ResonatorParam.Tune, 70f);
            r.GetComponent<SynthPresets>().Initialise();
            for (int p = 0; p < ResonatorParameters.Count; p++)
                Assert.That(r.GetParameterTarget((ResonatorParam)p), Is.EqualTo(ResonatorParameters.Spec((ResonatorParam)p).defaultValue), ((ResonatorParam)p).ToString());
            Assert.That(r.initialPatch.IsResonator, Is.True);
        }
    }
}
