// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13).

using System;
using System.Collections.Generic;
using System.Linq;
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
    /// <summary>The resonator's panel and its binding, on the shared <see cref="ParamControlBinder"/> (phase 4 plan §5.6, M13).</summary>
    public class ResonatorPanelTests
    {
        const string PanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/ResonatorPanel.uxml";

        static ResonatorGenerator CreateResonator()
        {
            var go = new GameObject("Resonator");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var resonator = go.AddComponent<ResonatorGenerator>();
            resonator.playOnEnable = false;
            go.SetActive(true);
            return resonator;
        }

        static VisualElement LoadPanel(TestPanel panel)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PanelUxml);
            Assert.That(tree, Is.Not.Null, PanelUxml);
            VisualElement root = tree.Instantiate();
            panel.Root.Add(root);
            return root;
        }

        [Test, Category("P4M13")]
        public void EveryResonatorParameterHasExactlyOneBoundControl()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            ResonatorGenerator resonator = CreateResonator();
            try
            {
                using var binding = new ResonatorBinding(root, resonator);
                Assert.That(binding.UnknownNames, Is.Empty);
                for (int i = 0; i < ResonatorParameters.Count; i++)
                {
                    var p = (ResonatorParam)i;
                    Assert.That(binding.BoundParameters.Count(b => b == p), Is.EqualTo(1), p.ToString());
                }
                Assert.That(root.Query<Knob>(className: ParamControlBinder.ParameterUssClassName).ToList().Count, Is.EqualTo(ResonatorParameters.Count), "all knobs");
                Knob modes = root.Q<Knob>("Modes");
                Assert.That(modes.steps, Is.EqualTo(ResonatorParameters.MaxModes - ResonatorParameters.MinModes), "Modes is stepped");
                Assert.That(root.Q<VoiceLamps>("contacts").count, Is.EqualTo(ResonatorBinding.LampCount));
            }
            finally { Object.DestroyImmediate(resonator.gameObject); }
        }

        [Test, Category("P4M13")]
        public void MovingAKnobSetsTheParameterOnceAndAChangeElsewhereMovesTheKnob()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            ResonatorGenerator resonator = CreateResonator();
            var log = new List<string>();
            resonator.ParameterChanged += (p, v) => log.Add(FormattableString.Invariant($"{p} {v}"));
            try
            {
                using var binding = new ResonatorBinding(root, resonator, p => log.Add("before " + p), p => log.Add("after " + p));
                ParamInfo decay = ResonatorParameters.Info(ResonatorParam.DecaySeconds);
                var knob = root.Q<Knob>("DecaySeconds");
                knob.value = decay.ToNormalised(5f);
                Assert.That(log, Has.Count.EqualTo(3));
                Assert.That(log[0], Is.EqualTo("before DecaySeconds"));
                StringAssert.StartsWith("DecaySeconds ", log[1]);
                Assert.That(log[2], Is.EqualTo("after DecaySeconds"));
                Assert.That(resonator.GetParameterTarget(ResonatorParam.DecaySeconds), Is.EqualTo(5f).Within(1e-3f));

                // A stepped knob lands on a whole number of modes.
                var modes = root.Q<Knob>("Modes");
                modes.value = ResonatorParameters.Info(ResonatorParam.Modes).ToNormalised(13.4f);
                Assert.That(resonator.GetParameterTarget(ResonatorParam.Modes), Is.EqualTo(13f));

                log.Clear();
                resonator.SetParameter(ResonatorParam.Tune, 60f);
                Assert.That(log, Is.EqualTo(new[] { "Tune 60" }), "no echo from the knob");
                ParamInfo tune = ResonatorParameters.Info(ResonatorParam.Tune);
                Assert.That(root.Q<Knob>("Tune").value, Is.EqualTo(tune.ToNormalised(60f)).Within(1e-6f));
            }
            finally { Object.DestroyImmediate(resonator.gameObject); }
        }

        [Test, Category("P4M13")]
        public void ShapeIsShownByItsBodies()
        {
            Assert.That(ResonatorBinding.Text(ResonatorParam.Shape, 0f), Is.EqualTo("String"));
            Assert.That(ResonatorBinding.Text(ResonatorParam.Shape, 1f), Is.EqualTo("Bar"));
            Assert.That(ResonatorBinding.Text(ResonatorParam.Shape, 2f), Is.EqualTo("Plate"));
            Assert.That(ResonatorBinding.Text(ResonatorParam.Shape, 1.4f), Is.EqualTo("Bar > Plate 40%"));
            Assert.That(ResonatorBinding.Text(ResonatorParam.Shape, 0.99f), Is.EqualTo("Bar"));
        }

        [Test, Category("P4M13")]
        public void PollWithoutAnInstanceShowsFreeLamps()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            ResonatorGenerator resonator = CreateResonator();
            try
            {
                using var binding = new ResonatorBinding(root, resonator);
                Assert.DoesNotThrow(() => binding.Poll(0.016f));
            }
            finally { Object.DestroyImmediate(resonator.gameObject); }
        }

        [Test, Category("P4M13")]
        public void ThePanelComponentBindsThePresetBarOfTheResonatorsPresets()
        {
            var go = new GameObject("Resonator");
            try
            {
                go.SetActive(false);
                go.AddComponent<AudioSource>().playOnAwake = false;
                var resonator = go.AddComponent<ResonatorGenerator>();
                resonator.playOnEnable = false;
                var presets = go.AddComponent<SynthPresets>();
                presets.userFolderOverride = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SonosthesiaResonatorPanel_" + Guid.NewGuid().ToString("N"));
                go.SetActive(true);
                // Edit Mode runs no OnEnable: the presets subscribe when their library is first read.
                Assert.That(presets.Library.Entries, Is.Empty);
                using var panel = new TestPanel();
                VisualElement root = LoadPanel(panel);
                using var bar = new SynthPresetBar(root, presets);
                Assert.That(root.Q<Label>("patchName").text, Is.EqualTo("Init"));
                resonator.SetParameter(ResonatorParam.Hardness, 0.1f);
                Assert.That(root.Q<Label>("patchName").text, Is.EqualTo("Init *"));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
