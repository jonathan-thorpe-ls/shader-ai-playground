// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using Sonosthesia.Sound.Editor;
using Object = UnityEngine.Object;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>Presets (phase 2 plan §7.6, M9). Edit Mode, with a temporary user folder.</summary>
    [NoAutoStaticsCleanup]
    public unsafe class SynthPresetTests
    {
        string _folder;
        readonly List<GameObject> _objects = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "SonosthesiaPresetTests_" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects) Object.DestroyImmediate(go);
            _objects.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        static string FactoryJson(string name, params (P p, float v)[] values)
        {
            var patch = new SynthPatch { name = name };
            foreach (var (p, v) in values) patch.Set(p, v);
            return patch.ToJson();
        }

        static readonly string[] Factory =
        {
            FactoryJson("Init"),
            FactoryJson("Bright", (P.CutoffHz, 9000f), (P.Resonance, 0.3f)),
        };

        SynthPresets MakePresets(bool active = false, IEnumerable<string> factory = null)
        {
            var go = new GameObject("Synth");
            _objects.Add(go);
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            go.AddComponent<SubtractiveSynthGenerator>().playOnEnable = false;
            var presets = go.AddComponent<SynthPresets>();
            presets.userFolderOverride = _folder;
            foreach (string json in factory ?? Factory) presets.factoryPatches.Add(new TextAsset(json));
            go.SetActive(active);
            return presets;
        }

        static float[] Targets(SubtractiveSynthGenerator g) =>
            Enumerable.Range(0, SubtractiveParameters.Count).Select(p => g.GetParameterTarget((P)p)).ToArray();

        static float[] Render(float[] initial)
        {
            var events = new List<SynthEvent>();
            for (int k = 0; k < 4; k++)
            {
                events.Add(SynthEvent.NoteOn(100 + 4000 * k, k + 1, 48 + 5 * k, 0.8f));
                events.Add(SynthEvent.NoteOff(30000 + 4000 * k, k + 1));
            }
            SubtractiveSynth* synth = SubtractiveSynth.Create(48000, 1);
            try
            {
                for (int p = 0; p < SubtractiveParameters.Count; p++) synth->Initialise((P)p, initial[p]);
                var output = new float[48000];
                fixed (float* o = output) OfflineRenderer.Render(synth, events, o, output.Length, 256);
                return output;
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        [Test]
        public void SaveThenLoadGivesEqualTargetsAndAnIdenticalRender()
        {
            SynthPresets a = MakePresets();
            a.Synth.SetParameter(P.CutoffHz, 1234.5f);
            a.Synth.SetParameter(P.Osc2Shape, 1f);
            a.Synth.SetParameter(P.Osc2Level, 0.37f);
            a.Synth.SetParameter(P.FilterType, 3f);
            a.Synth.SetParameter(P.AmpRelease, 0.75f);
            a.Synth.SetParameter(P.MasterGainDb, -20f);
            Assert.That(a.SaveAs("My Patch", out string error), Is.True, error);
            Assert.That(File.Exists(Path.Combine(_folder, "My Patch.json")), Is.True);

            SynthPresets b = MakePresets();
            int index = b.Library.IndexOf("My Patch");
            Assert.That(index, Is.EqualTo(Factory.Length), "the user patch comes after the factory patches");
            Assert.That(b.Select(index), Is.True);
            Assert.That(b.CurrentName, Is.EqualTo("My Patch"));

            float[] ta = Targets(a.Synth), tb = Targets(b.Synth);
            Assert.That(tb, Is.EqualTo(ta));
            float[] ra = Render(ta), rb = Render(tb);
            Assert.That(ra.Any(s => s != 0f), Is.True);
            for (int i = 0; i < ra.Length; i++)
                if (BitConverter.SingleToInt32Bits(ra[i]) != BitConverter.SingleToInt32Bits(rb[i]))
                    Assert.Fail($"renders differ from frame {i}");
        }

        [Test]
        public void PatchFromAnOlderParameterListLoadsWithDefaults()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "Old.json"),
                "{ \"name\": \"Old\", \"formatVersion\": 1, \"entries\": [ " +
                "{ \"id\": \"CutoffHz\", \"value\": 700 }, { \"id\": \"ParameterOfThePast\", \"value\": 3 } ] }");
            SynthPresets presets = MakePresets();
            presets.Synth.SetParameter(P.Resonance, 0.9f);
            Assert.That(presets.Select(presets.Library.IndexOf("Old")), Is.True);
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                float expected = (P)p == P.CutoffHz ? 700f : SubtractiveParameters.Spec((P)p).defaultValue;
                Assert.That(presets.Synth.GetParameterTarget((P)p), Is.EqualTo(expected), $"{(P)p}");
            }
        }

        [Test]
        public void FactoryPatchesCannotBeOverwritten()
        {
            SynthPresets presets = MakePresets();
            Assert.That(presets.Select(1), Is.True);
            Assert.That(presets.CurrentIsFactory, Is.True);
            Assert.That(presets.Save(out string error), Is.False);
            Assert.That(error, Does.Contain("factory"));
            Assert.That(presets.SaveAs("Bright", out error), Is.False);
            Assert.That(presets.SaveAs("init", out error), Is.False, "names are compared without case");
            Assert.That(error, Does.Contain("factory"));
            Assert.That(Directory.Exists(_folder) && Directory.GetFiles(_folder).Length > 0, Is.False, "a file was written");

            // A user file named like a factory patch is not listed.
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "Init.json"), FactoryJson("Init", (P.CutoffHz, 100f)));
            presets.Refresh();
            Assert.That(presets.Library.Entries.Select(e => e.name), Is.EqualTo(new[] { "Init", "Bright" }));
            Assert.That(presets.Library.Load(0).entries, Is.Empty);
        }

        [Test]
        public void NamesThatAreNotValidFileNamesAreSanitisedOrRefused()
        {
            Assert.That(SynthPresetLibrary.SanitiseName("Bass: low/dark?"), Is.EqualTo("Bass_ low_dark_"));
            Assert.That(SynthPresetLibrary.SanitiseName("  Pad.  "), Is.EqualTo("Pad"));
            Assert.That(SynthPresetLibrary.SanitiseName("..\\..\\x"), Is.EqualTo("_.._x"));
            Assert.That(SynthPresetLibrary.SanitiseName("v1.2"), Is.EqualTo("v1.2"));
            Assert.That(SynthPresetLibrary.SanitiseName(new string('a', 100)).Length, Is.EqualTo(SynthPresetLibrary.MaxNameLength));
            Assert.That(SynthPresetLibrary.SanitiseName("Pad (soft) - 2"), Is.EqualTo("Pad (soft) - 2"));
            Assert.That(SynthPresetLibrary.SanitiseName("Écho"), Is.EqualTo("Écho"));
            foreach (string bad in new[] { null, "", "   ", "...", "///", "CON", "lpt1" })
                Assert.That(SynthPresetLibrary.SanitiseName(bad), Is.Null, $"\"{bad}\"");

            SynthPresets presets = MakePresets();
            Assert.That(presets.SaveAs("../escape", out string error), Is.True, error);
            Assert.That(Directory.GetFiles(_folder).Select(Path.GetFileName), Is.EqualTo(new[] { "_escape.json" }));
            Assert.That(presets.CurrentName, Is.EqualTo("_escape"));
            Assert.That(presets.SaveAs("?/?", out error), Is.False);
            Assert.That(error, Does.Contain("cannot be used"));
        }

        [Test]
        public void NextAndPreviousWalkFactoryThenUserPatches()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "zeta.json"), FactoryJson("zeta"));
            File.WriteAllText(Path.Combine(_folder, "Alpha.json"), FactoryJson("Alpha"));
            File.WriteAllText(Path.Combine(_folder, "notes.txt"), "not a patch");
            SynthPresets presets = MakePresets();
            Assert.That(presets.Library.Entries.Select(e => e.name), Is.EqualTo(new[] { "Init", "Bright", "Alpha", "zeta" }));
            Assert.That(presets.CurrentIndex, Is.EqualTo(0), "the generator starts on Init");

            var seen = new List<string>();
            for (int i = 0; i < 5; i++)
            {
                Assert.That(presets.Next(), Is.True);
                seen.Add(presets.CurrentName);
            }
            Assert.That(seen, Is.EqualTo(new[] { "Bright", "Alpha", "zeta", "Init", "Bright" }));
            seen.Clear();
            for (int i = 0; i < 3; i++)
            {
                Assert.That(presets.Previous(), Is.True);
                seen.Add(presets.CurrentName);
            }
            Assert.That(seen, Is.EqualTo(new[] { "Init", "zeta", "Alpha" }));
        }

        [Test]
        public void LoadingSetsParametersThroughTheEventsAndTracksChanges()
        {
            SynthPresets presets = MakePresets(true);
            var changes = new List<P>();
            int noteEvents = 0;
            presets.Synth.ParameterChanged += (p, v) => changes.Add(p);
            presets.Synth.NoteEnded += _ => noteEvents++;
            presets.Synth.AllNotesEnded += () => noteEvents++;

            Assert.That(presets.Select(1), Is.True);
            int persisted = Enumerable.Range(0, SubtractiveParameters.Count).Count(p => SubtractiveParameters.Info((P)p).persist);
            Assert.That(changes.Count, Is.EqualTo(persisted));
            Assert.That(noteEvents, Is.EqualTo(0), "loading a patch stopped notes");
            Assert.That(presets.Synth.GetParameterTarget(P.CutoffHz), Is.EqualTo(9000f));
            Assert.That(presets.Modified, Is.False);

            presets.Synth.SetParameter(P.PitchBendSemitones, 1f);
            Assert.That(presets.Modified, Is.False, "a performance value marked the patch modified");
            presets.Synth.SetParameter(P.CutoffHz, 500f);
            Assert.That(presets.Modified, Is.True);
            Assert.That(presets.Revert(), Is.True);
            Assert.That(presets.Modified, Is.False);
            Assert.That(presets.Synth.GetParameterTarget(P.CutoffHz), Is.EqualTo(9000f));

            presets.Initialise();
            Assert.That(presets.CurrentName, Is.EqualTo("Init"));
            Assert.That(presets.CurrentIndex, Is.EqualTo(0));
            Assert.That(presets.Synth.GetParameterTarget(P.CutoffHz), Is.EqualTo(4000f));
        }

        /// <summary>
        /// Outside Play Mode a panel or an Inspector that listens sees a parameter change made
        /// before anything has read the library (phase 7, F33).
        /// </summary>
        [Test]
        public void ListeningIsEnoughToSeeAChangeInEditMode()
        {
            SynthPresets presets = MakePresets(true);
            int changed = 0;
            presets.Changed += () => changed++;
            presets.Synth.SetParameter(P.CutoffHz, 700f);
            Assert.That(presets.Modified, Is.True);
            Assert.That(changed, Is.EqualTo(1));
        }

        [Test]
        public void FactoryPatchFilesAreValid()
        {
            string[] guids = AssetDatabase.FindAssets("t:TextAsset", new[] { SoundFolders.Patches });
            var names = new List<string>();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                SynthPatch patch = SynthPatch.FromJson(asset.text);
                Assert.That(patch, Is.Not.Null, path);
                Assert.That(SynthPresetLibrary.SanitiseName(patch.name), Is.EqualTo(patch.name), path);
                // Since phase 4 (M13) the folder also holds the resonator's patches, resolved against its parameters.
                int unknown;
                // Since phase 5 (M11) its Wavetable folder holds the wavetable synth's, resolved against its own.
                if (patch.IsResonator) patch.ResolveResonator(out unknown);
                else if (patch.IsWavetable) patch.ResolveWavetable(out unknown);
                // Since phase 8 (M7) its Effects folder holds the chain of effects'.
                else if (patch.IsEffects) EffectPatches.Resolve(patch, out unknown);
                // And its SemiModular folder (M15) the semi-modular instrument's.
                else if (patch.IsSemiModular) SemiModularPatches.Resolve(patch, null, null, out _, out unknown, out _);
                else patch.Resolve(out unknown);
                Assert.That(unknown, Is.EqualTo(0), $"{path} names unknown parameters");
                names.Add(patch.name);
            }
            Assert.That(names, Does.Contain("Init"));
            Assert.That(names.Count, Is.GreaterThanOrEqualTo(5));
            Assert.That(names.Distinct(StringComparer.OrdinalIgnoreCase).Count(), Is.EqualTo(names.Count));
        }
    }
}
