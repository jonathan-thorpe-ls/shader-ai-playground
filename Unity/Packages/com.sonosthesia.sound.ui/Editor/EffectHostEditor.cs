// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M7), after WavetableSynthGeneratorEditor.

using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Editor
{
    /// <summary>
    /// Inspector of a chain of effects, beside a source or on a bus: its slots as in the panel, one
    /// under the other, with undo, then the other serialised fields.
    /// </summary>
    [CustomEditor(typeof(EffectHostBase), true)]
    public sealed class EffectHostEditor : UnityEditor.Editor
    {
        public const string PanelSheetPath = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/EffectsPanel.uss";
        const string UndoName = "Change Effect";

        EffectsBinding _binding;

        /// <summary>The binding of the last Inspector built (tests read it).</summary>
        public EffectsBinding Binding => _binding;

        public override VisualElement CreateInspectorGUI()
        {
            var effects = (EffectHostBase)target;
            var root = new VisualElement();
            root.AddToClassList("sound-ui");
            root.AddToClassList(SubtractiveSynthGeneratorEditor.RootUssClassName);
            foreach (string path in new[] { SubtractiveSynthGeneratorEditor.ControlsSheetPath, WavetableSynthGeneratorEditor.SynthSheetPath, WavetableSynthGeneratorEditor.ParamSheetPath, PanelSheetPath })
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (sheet != null) root.styleSheets.Add(sheet);
            }
            root.Add(new PropertyField(serializedObject.FindProperty("initialPatch.name"), "Patch Name"));
            var panel = new VisualElement();
            panel.AddToClassList("effects-panel--inspector");
            var slots = new VisualElement { name = EffectsBinding.SlotsName };
            slots.AddToClassList("effects-panel__slots");
            var output = new VisualElement { name = EffectsBinding.OutputName };
            output.AddToClassList("effects-panel__output");
            panel.Add(slots);
            panel.Add(output);
            root.Add(panel);
            _binding?.Dispose();
            _binding = new EffectsBinding(panel, effects, BeforeChange, AfterChange);

            SerializedProperty property = serializedObject.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.propertyPath == "m_Script" || property.propertyPath == "initialPatch") continue;
                root.Add(new PropertyField(property.Copy()));
            }

            EffectsBinding binding = _binding;
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                binding.Dispose();
                if (_binding == binding) _binding = null;
            });
            return root;
        }

        void BeforeChange() => Undo.RecordObject(target, UndoName);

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
