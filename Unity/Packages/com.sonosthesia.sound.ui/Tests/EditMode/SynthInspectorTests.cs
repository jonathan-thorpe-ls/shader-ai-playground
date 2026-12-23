// SPDX-License-Identifier: MIT

using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Editor;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Sonosthesia.Testing;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>The synth generator's Inspector (phase 2 plan M8).</summary>
    public class SynthInspectorTests
    {
        const string PrefabPath = TestAssets.Folder + "/SynthInspectorTestPrefab.prefab";

        static SubtractiveSynthGenerator CreateSynth(GameObject go)
        {
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<SubtractiveSynthGenerator>();
            synth.playOnEnable = false;
            go.SetActive(true);
            return synth;
        }

        static (SubtractiveSynthGeneratorEditor editor, VisualElement root) BuildInspector(TestPanel panel, Object target)
        {
            var editor = (SubtractiveSynthGeneratorEditor)UnityEditor.Editor.CreateEditor(target, typeof(SubtractiveSynthGeneratorEditor));
            VisualElement root = editor.CreateInspectorGUI();
            panel.Root.Add(root);
            return (editor, root);
        }

        [Test]
        public void AnInspectorEditChangesThePatchAndCanBeUndone()
        {
            using var panel = new TestPanel();
            SubtractiveSynthGenerator synth = CreateSynth(new GameObject("Synth"));
            SubtractiveSynthGeneratorEditor editor = null;
            try
            {
                VisualElement root;
                (editor, root) = BuildInspector(panel, synth);
                Assert.That(editor.Binding, Is.Not.Null);
                Assert.That(editor.Binding.UnknownNames, Is.Empty);
                Assert.That(root.Q(className: SubtractiveSynthPanel.InspectorUssClassName), Is.Not.Null);
                int persisted = Enumerable.Range(0, SubtractiveParameters.Count).Count(i => SubtractiveParameters.Info((SubtractiveParam)i).persist);
                Assert.That(editor.Binding.BoundParameters.Count, Is.EqualTo(persisted));

                var knob = root.Q<Knob>("CutoffHz");
                float before = synth.GetParameterTarget(SubtractiveParam.CutoffHz);
                float beforeKnob = knob.value;
                EditorUtility.ClearDirty(synth);
                Undo.IncrementCurrentGroup();
                knob.value = 0.25f;
                float expected = SubtractiveParameters.Info(SubtractiveParam.CutoffHz).FromNormalised(0.25f);
                Assert.That(expected, Is.Not.EqualTo(before));
                Assert.That(synth.initialPatch.TryGet(SubtractiveParam.CutoffHz, out float stored) && stored == expected, Is.True);
                Assert.That(EditorUtility.IsDirty(synth), Is.True, "marked dirty");

                Undo.PerformUndo();
                Assert.That(synth.GetParameterTarget(SubtractiveParam.CutoffHz), Is.EqualTo(before), "target restored");
                Assert.That(synth.initialPatch.TryGet(SubtractiveParam.CutoffHz, out float restored) ? restored : before, Is.EqualTo(before), "patch restored");
                Assert.That(knob.value, Is.EqualTo(beforeKnob).Within(1e-6f), "the knob follows the undo");
            }
            finally
            {
                if (editor != null) Object.DestroyImmediate(editor);
                Object.DestroyImmediate(synth.gameObject);
            }
        }

        [Test]
        public void AnInspectorEditOfAPrefabInstanceIsAnOverride()
        {
            using var panel = new TestPanel();
            var source = new GameObject("SynthPrefabSource");
            CreateSynth(source);
            TestAssets.Begin();
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(source, PrefabPath);
            Object.DestroyImmediate(source);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            SubtractiveSynthGeneratorEditor editor = null;
            try
            {
                var synth = instance.GetComponent<SubtractiveSynthGenerator>();
                VisualElement root;
                (editor, root) = BuildInspector(panel, synth);
                Assert.That(PrefabUtility.GetPropertyModifications(instance)?.Any(m => m.target is SubtractiveSynthGenerator) ?? false, Is.False);
                root.Q<Knob>("Resonance").value = 0.7f;
                PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(instance);
                Assert.That(modifications.Any(m => m.target is SubtractiveSynthGenerator && m.propertyPath.StartsWith("initialPatch.entries")), Is.True,
                    "the patch change is recorded as an override");
            }
            finally
            {
                if (editor != null) Object.DestroyImmediate(editor);
                Object.DestroyImmediate(instance);
                TestAssets.Clear();
            }
        }
    }
}
