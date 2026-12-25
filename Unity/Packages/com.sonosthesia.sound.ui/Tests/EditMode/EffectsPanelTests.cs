// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M7).

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Editor;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using E = Sonosthesia.Sound.Engine.EffectChainParameters;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.UI.Tests
{
    public class EffectsPanelTests
    {
        const string PanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/EffectsPanel.uxml";

        static T Create<T>() where T : EffectHostBase
        {
            var go = new GameObject(typeof(T).Name);
            go.SetActive(false);
            return go.AddComponent<T>();
        }

        static VisualElement LoadPanel(TestPanel panel)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PanelUxml);
            Assert.That(tree, Is.Not.Null, PanelUxml);
            VisualElement root = tree.Instantiate();
            panel.Root.Add(root);
            return root;
        }

        [Test] // Phase 8, M7
        public void EveryCellOfEveryModuleHasOneControlOfItsKind()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SoundEffects effects = Create<SoundEffects>();
            try
            {
                using var binding = new EffectsBinding(root, effects);
                for (var m = ModuleType.Off; m <= ModuleCatalogue.LastEffect; m++)
                {
                    effects.SetModule(1, m);
                    VisualElement slot = root.Q("slot2");
                    Assert.That(slot.Q<DropdownField>("module").value, Is.EqualTo(ModuleInfo.Of(m).label));
                    List<VisualElement> controls = slot.Query(className: ParamControlBinder.ParameterUssClassName).ToList();
                    if (m == ModuleType.Off)
                    {
                        Assert.That(controls, Is.Empty);
                        continue;
                    }
                    var wanted = new List<string> { "Slot2.On", "Slot2.Mix", "Slot2.Level" };
                    wanted.AddRange(ModuleInfo.Of(m).cells.Select(c => "Slot2." + c.id));
                    Assert.That(controls.Select(c => c.name), Is.EquivalentTo(wanted), m.ToString());
                    foreach (ModuleCellInfo c in ModuleInfo.Of(m).cells)
                        Assert.That(slot.Q("Slot2." + c.id), c.kind == ParamKind.Choice ? Is.InstanceOf<DropdownField>() : (NUnit.Framework.Constraints.Constraint)Is.InstanceOf<Knob>(), c.id);
                }
                Assert.That(root.Q("effectOutput").Query<Knob>().ToList().Select(k => k.name), Is.EquivalentTo(new[] { "InputGain", "OutputGain", "Tempo" }));
            }
            finally { Object.DestroyImmediate(effects.gameObject); }
        }

        [Test] // Phase 8, M7
        public void AControlSetsItsCellAndAChangeElsewhereMovesTheControl()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SoundEffects effects = Create<SoundEffects>();
            var log = new List<string>();
            try
            {
                effects.SetModule(0, ModuleType.Phaser);
                using var binding = new EffectsBinding(root, effects, () => log.Add("before"), () => log.Add("after"));
                effects.ParameterChanged += (p, v) => log.Add(effects.Info(p).id);
                ParamInfo centre = effects.Info(E.Cell(0, 0));
                root.Q<Knob>("Slot1.Centre").value = centre.ToNormalised(2000f);
                Assert.That(effects.GetParameterTarget(E.Cell(0, 0)), Is.EqualTo(2000f).Within(1f));
                Assert.That(log, Is.EqualTo(new[] { "before", "Slot1.Centre", "after" }));

                root.Q<DropdownField>("Slot1.Stages").value = "12";
                Assert.That(effects.GetParameterTarget(E.Cell(0, 4)), Is.EqualTo(5f));
                root.Q<Toggle>("Slot1.On").value = false;
                Assert.That(effects.GetParameterTarget(E.Of(0, E.On)), Is.Zero);
                Assert.That(root.Q("slot1").ClassListContains(EffectsBinding.OffSlotUssClassName), Is.True);

                effects.SetParameter(E.Of(0, E.Mix), 0.25f);
                Assert.That(root.Q<Knob>("Slot1.Mix").value, Is.EqualTo(0.25f).Within(1e-5f));
                effects.SetParameter(E.OutputGainDb, -6f);
                Assert.That(root.Q<Knob>("OutputGain").value, Is.EqualTo(effects.Info(E.OutputGainDb).ToNormalised(-6f)).Within(1e-5f));
            }
            finally { Object.DestroyImmediate(effects.gameObject); }
        }

        [Test] // Phase 8, M7
        public void ChoosingAModuleChangesTheSlotAndAPatchRebuildsThemAll()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SoundBus bus = Create<SoundBus>();
            try
            {
                using var binding = new EffectsBinding(root, bus);
                root.Q("slot3").Q<DropdownField>("module").value = "Plate";
                Assert.That(bus.ModuleIn(2), Is.EqualTo(ModuleType.Plate));
                Assert.That(bus.GetParameterTarget(E.Of(2, E.Mix)), Is.EqualTo(1f), "on a bus");
                var patch = new SynthPatch { name = "Two", instrument = SynthPatch.EffectsInstrument };
                patch.SetText("Slot1", "Tube");
                patch.SetText("Slot4", "Bodies");
                Assert.That(bus.ApplyPatch(patch), Is.True);
                Assert.That(Enumerable.Range(1, 4).Select(s => root.Q("slot" + s).Q<DropdownField>("module").value), Is.EqualTo(new[] { "Tube", "Off", "Off", "Bodies" }));
                Assert.That(root.Q<Knob>("Slot1.Tune"), Is.Not.Null);
                Assert.That(root.Q<Knob>("Slot3.Decay"), Is.Null, "the plate has gone");
            }
            finally { Object.DestroyImmediate(bus.gameObject); }
        }

        [Test] // Phase 8, M7
        public void TheInspectorChangesAModuleAndUndoesIt()
        {
            SoundEffects effects = Create<SoundEffects>();
            effects.gameObject.SetActive(true);
            var editor = (EffectHostEditor)UnityEditor.Editor.CreateEditor(effects);
            using var panel = new TestPanel();
            try
            {
                VisualElement inspector = editor.CreateInspectorGUI();
                panel.Root.Add(inspector);
                Undo.IncrementCurrentGroup();
                inspector.Q("slot1").Q<DropdownField>("module").value = "Echoes";
                Assert.That(effects.ModuleIn(0), Is.EqualTo(ModuleType.Echoes));
                Assert.That(effects.initialPatch.TryGetText("Slot1", out string stored) ? stored : "", Is.EqualTo("Echoes"));
                Undo.PerformUndo();
                Assert.That(effects.initialPatch.TryGetText("Slot1", out _), Is.False);
                Assert.That(effects.ModuleIn(0), Is.EqualTo(ModuleType.Off), "and the sound follows");
            }
            finally
            {
                Object.DestroyImmediate(editor);
                Object.DestroyImmediate(effects.gameObject);
            }
        }
    }
}
