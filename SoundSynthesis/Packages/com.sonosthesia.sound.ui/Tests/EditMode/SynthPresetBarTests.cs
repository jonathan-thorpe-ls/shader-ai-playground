// SPDX-License-Identifier: MIT

using System;
using System.IO;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>The preset bar of the synth panel (phase 2 plan M9).</summary>
    public class SynthPresetBarTests
    {
        const string PanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthPanel.uxml";

        string _folder;
        GameObject _go;

        [SetUp]
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "SonosthesiaPresetBar_" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        SynthPresets CreatePresets()
        {
            _go = new GameObject("Synth");
            _go.SetActive(false);
            _go.AddComponent<AudioSource>().playOnAwake = false;
            _go.AddComponent<SubtractiveSynthGenerator>().playOnEnable = false;
            var presets = _go.AddComponent<SynthPresets>();
            presets.userFolderOverride = _folder;
            presets.factoryPatches.Add(new TextAsset(SynthPatch.CreateDefault("Init").ToJson()));
            SynthPatch bright = SynthPatch.CreateDefault("Bright");
            bright.Set(SubtractiveParam.CutoffHz, 9000f);
            presets.factoryPatches.Add(new TextAsset(bright.ToJson()));
            _go.SetActive(true);
            return presets;
        }

        static void Click(VisualElement root, string name)
        {
            var button = root.Q<Button>(name);
            Assert.That(button, Is.Not.Null, name);
            using NavigationSubmitEvent e = NavigationSubmitEvent.GetPooled();
            e.target = button;
            button.SendEvent(e);
        }

        [Test]
        public void ButtonsWalkLoadSaveAndShowTheName()
        {
            using var panel = new TestPanel();
            VisualElement root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PanelUxml).Instantiate();
            panel.Root.Add(root);
            SynthPresets presets = CreatePresets();
            using var binding = new SubtractiveSynthBinding(root, presets.Synth);
            using var bar = new SynthPresetBar(root, presets);
            var name = root.Q<Label>("patchName");
            Assert.That(name.text, Is.EqualTo("Init"));
            Assert.That(root.Q<Button>("presetSave").enabledSelf, Is.False, "save is off on a factory patch");

            Click(root, "presetNext");
            Assert.That(name.text, Is.EqualTo("Bright"));
            Assert.That(root.Q<Knob>("CutoffHz").valueText, Is.EqualTo("9.00 kHz"), "the panel follows the loaded patch");

            root.Q<Knob>("CutoffHz").value = 0.5f;
            Assert.That(name.text, Is.EqualTo("Bright *"));

            Click(root, "presetSaveAs");
            Assert.That(bar.IsNaming, Is.True);
            Assert.That(root.Q("presetActions").ClassListContains(SynthPresetBar.HiddenUssClassName), Is.True);
            root.Q<TextField>("presetNameField").value = "Bright";
            Click(root, "presetSaveAsOk");
            Assert.That(bar.IsNaming, Is.True, "a factory name is refused and the field stays");
            Assert.That(bar.Message, Does.Contain("factory"));

            root.Q<TextField>("presetNameField").value = "Mine";
            Click(root, "presetSaveAsOk");
            Assert.That(bar.IsNaming, Is.False);
            Assert.That(bar.Message, Is.Empty);
            Assert.That(name.text, Is.EqualTo("Mine"));
            Assert.That(File.Exists(Path.Combine(_folder, "Mine.json")), Is.True);
            Assert.That(root.Q<Button>("presetSave").enabledSelf, Is.True);

            Click(root, "presetInit");
            Assert.That(name.text, Is.EqualTo("Init"));
            Assert.That(presets.Synth.GetParameterTarget(SubtractiveParam.CutoffHz), Is.EqualTo(4000f));
            Click(root, "presetPrevious");
            Assert.That(name.text, Is.EqualTo("Mine"));
            Click(root, "presetPrevious");
            Assert.That(name.text, Is.EqualTo("Bright"));
        }
    }
}
