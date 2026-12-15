// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Editor
{
    /// <summary>
    /// Inspector for <see cref="SubtractiveSynthGenerator"/> built from the runtime synth panel
    /// (phase 2 plan M8), with the class <see cref="SubtractiveSynthPanel.InspectorUssClassName"/>
    /// (no keyboard, scope or meter). A control's change goes through
    /// <see cref="SubtractiveSynthGenerator.SetParameter"/>, which writes the initial patch (and,
    /// in Play Mode, also sends to the engine); the binding's hooks record undo before it and mark
    /// the object dirty and record prefab overrides after it. An undo restores the patch, and
    /// the generator's <c>OnValidate</c> raises <see cref="SubtractiveSynthGenerator.ParameterChanged"/>,
    /// which moves the control. The other serialised fields follow as property fields.
    /// </summary>
    [CustomEditor(typeof(SubtractiveSynthGenerator))]
    public sealed class SubtractiveSynthGeneratorEditor : UnityEditor.Editor
    {
        public const string PanelPath = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthPanel.uxml";
        public const string ControlsSheetPath = "Packages/com.sonosthesia.sound.ui/Runtime/Controls/SoundControls.uss";
        public const string RootUssClassName = "synth-inspector";
        const string UndoName = "Change Synth Parameter";
        const long PollMilliseconds = 50;

        SubtractiveSynthBinding _binding;

        /// <summary>The binding of the last Inspector built (tests read it).</summary>
        public SubtractiveSynthBinding Binding => _binding;

        public override VisualElement CreateInspectorGUI()
        {
            var synth = (SubtractiveSynthGenerator)target;
            var root = new VisualElement();
            root.AddToClassList("sound-ui");
            root.AddToClassList(RootUssClassName);
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(ControlsSheetPath);
            if (sheet != null) root.styleSheets.Add(sheet);

            var nameField = new PropertyField(serializedObject.FindProperty("initialPatch.name"), "Patch Name");
            root.Add(nameField);

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PanelPath);
            if (tree != null)
            {
                tree.CloneTree(root);
                // The inspector class also hides the patch name label: the field above edits it.
                root.Q(className: SubtractiveSynthPanel.PanelUssClassName)?.AddToClassList(SubtractiveSynthPanel.InspectorUssClassName);
                _binding = new SubtractiveSynthBinding(root, synth, BeforeChange, AfterChange);
            }
            else
            {
                root.Add(new HelpBox($"Synth panel not found at {PanelPath}.", HelpBoxMessageType.Error));
            }

            SerializedProperty property = serializedObject.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.propertyPath == "m_Script" || property.propertyPath == "initialPatch") continue;
                root.Add(new PropertyField(property.Copy()));
            }

            SubtractiveSynthBinding binding = _binding;
            if (binding != null)
            {
                // Lamps in Play Mode; the controls follow ParameterChanged without polling.
                root.schedule.Execute(() =>
                {
                    if (EditorApplication.isPlaying && synth != null) binding.Poll(PollMilliseconds / 1000f);
                }).Every(PollMilliseconds);
                root.RegisterCallback<DetachFromPanelEvent>(_ =>
                {
                    binding.Dispose();
                    if (_binding == binding) _binding = null;
                });
            }
            return root;
        }

        void BeforeChange(SubtractiveParam parameter)
        {
            Undo.RecordObject(target, UndoName);
        }

        void AfterChange(SubtractiveParam parameter)
        {
            EditorUtility.SetDirty(target);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            // The serialised patch changed behind the SerializedObject: let the property fields see it.
            serializedObject.Update();
        }

        void OnDisable()
        {
            _binding?.Dispose();
            _binding = null;
        }
    }
}
