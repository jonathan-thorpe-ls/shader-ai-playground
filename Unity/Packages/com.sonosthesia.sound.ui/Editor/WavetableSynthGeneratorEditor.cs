// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M13), after SubtractiveSynthGeneratorEditor.

using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Editor
{
    /// <summary>
    /// Inspector for <see cref="WavetableSynthGenerator"/>: the pages and macro strip of the
    /// generated panel (<see cref="WavetablePanelLayout"/>), bound by <see cref="WavetableBinding"/>
    /// with the undo, dirty and prefab hooks of the subtractive synth's Inspector, then the other
    /// serialised fields (the table set among them) as property fields.
    /// </summary>
    [CustomEditor(typeof(WavetableSynthGenerator))]
    public sealed class WavetableSynthGeneratorEditor : UnityEditor.Editor
    {
        public const string ParamSheetPath = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/ParamPanel.uss";
        public const string PanelSheetPath = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/WavetableSynthPanel.uss";
        public const string SynthSheetPath = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthPanel.uss";
        const string UndoName = "Change Synth Parameter";

        WavetableBinding _binding;

        /// <summary>The binding of the last Inspector built (tests read it).</summary>
        public WavetableBinding Binding => _binding;
        /// <summary>What the last Inspector built.</summary>
        public ParamPanel Pages { get; private set; }

        public override VisualElement CreateInspectorGUI()
        {
            var synth = (WavetableSynthGenerator)target;
            var root = new VisualElement();
            root.AddToClassList("sound-ui");
            root.AddToClassList(SubtractiveSynthGeneratorEditor.RootUssClassName);
            foreach (string path in new[] { SubtractiveSynthGeneratorEditor.ControlsSheetPath, SynthSheetPath, ParamSheetPath, PanelSheetPath })
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (sheet != null) root.styleSheets.Add(sheet);
            }

            root.Add(new PropertyField(serializedObject.FindProperty("initialPatch.name"), "Patch Name"));
            root.Add(new PropertyField(serializedObject.FindProperty("tables")));

            var panel = new VisualElement();
            panel.AddToClassList("wavetable-panel");
            panel.AddToClassList("wavetable-panel--inspector");
            root.Add(panel);
            Pages = WavetablePanelLayout.Populate(panel);
            _binding = new WavetableBinding(panel, synth, BeforeChange, AfterChange);

            SerializedProperty property = serializedObject.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.propertyPath == "m_Script" || property.propertyPath == "initialPatch" || property.propertyPath == "tables") continue;
                root.Add(new PropertyField(property.Copy()));
            }

            WavetableBinding binding = _binding;
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                binding.Dispose();
                if (_binding == binding) _binding = null;
            });
            return root;
        }

        void BeforeChange(WavetableParam parameter)
        {
            Undo.RecordObject(target, UndoName);
        }

        void AfterChange(WavetableParam parameter)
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
