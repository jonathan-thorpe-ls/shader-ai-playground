// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M14), after WavetableSynthGeneratorEditor.

using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Editor
{
    /// <summary>
    /// Inspector for <see cref="SemiModularSynthGenerator"/>: the pages and macro strip of the
    /// panel, the diagram with them (<see cref="SemiModularPanelLayout"/>), bound by <see cref="SemiModularBinding"/>
    /// with the undo, dirty and prefab hooks of the subtractive synth's Inspector, then the other
    /// serialised fields (the sets of tables and samples among them) as property fields.
    /// </summary>
    [CustomEditor(typeof(SemiModularSynthGenerator))]
    public sealed class SemiModularSynthGeneratorEditor : UnityEditor.Editor
    {
        public const string ParamSheetPath = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/ParamPanel.uss";
        public const string WavetableSheetPath = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/WavetableSynthPanel.uss";
        public const string PanelSheetPath = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SemiModularSynthPanel.uss";
        public const string SynthSheetPath = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthPanel.uss";
        const string UndoName = "Change Synth Parameter";

        SemiModularBinding _binding;

        /// <summary>The binding of the last Inspector built (tests read it).</summary>
        public SemiModularBinding Binding => _binding;
        /// <summary>What the last Inspector built.</summary>
        public ParamPanel Pages { get; private set; }

        public override VisualElement CreateInspectorGUI()
        {
            var synth = (SemiModularSynthGenerator)target;
            var root = new VisualElement();
            root.AddToClassList("sound-ui");
            root.AddToClassList(SubtractiveSynthGeneratorEditor.RootUssClassName);
            foreach (string path in new[] { SubtractiveSynthGeneratorEditor.ControlsSheetPath, SynthSheetPath, ParamSheetPath, WavetableSheetPath, PanelSheetPath })
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (sheet != null) root.styleSheets.Add(sheet);
            }

            root.Add(new PropertyField(serializedObject.FindProperty("initialPatch.name"), "Patch Name"));
            root.Add(new PropertyField(serializedObject.FindProperty("tables")));
            root.Add(new PropertyField(serializedObject.FindProperty("samples")));

            var panel = new VisualElement();
            panel.AddToClassList("wavetable-panel");
            panel.AddToClassList("wavetable-panel--inspector");
            panel.AddToClassList("semi-modular-panel");
            panel.AddToClassList("semi-modular-panel--inspector");
            root.Add(panel);
            Pages = SemiModularPanelLayout.Populate(panel);
            _binding = new SemiModularBinding(panel, synth, BeforeChange, AfterChange);

            SerializedProperty property = serializedObject.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.propertyPath == "m_Script" || property.propertyPath == "initialPatch" || property.propertyPath == "tables" || property.propertyPath == "samples") continue;
                root.Add(new PropertyField(property.Copy()));
            }

            SemiModularBinding binding = _binding;
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                binding.Dispose();
                if (_binding == binding) _binding = null;
            });
            return root;
        }

        void BeforeChange()
        {
            Undo.RecordObject(target, UndoName);
        }

        void AfterChange()
        {
            EditorUtility.SetDirty(target);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            serializedObject.Update();
        }

        void OnDisable()
        {
            _binding?.Dispose();
            _binding = null;
        }
    }
}
