// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 2 plan §7.6; the category chooser and Audition, phase 5 plan §5.10, M11).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Binds the preset bar of a synth panel (phase 2 plan §7.6) to a <see cref="SynthPresets"/>:
    /// the patch name (<c>#patchName</c>, with " *" when modified), previous and next
    /// (<c>#presetPrevious</c>, <c>#presetNext</c>), save, save as, revert and initialise
    /// (<c>#presetSave</c>, <c>#presetSaveAs</c>, <c>#presetRevert</c>, <c>#presetInit</c>).
    /// Save as shows a name field (<c>#presetSaveAsRow</c> with <c>#presetNameField</c>,
    /// <c>#presetSaveAsOk</c>, <c>#presetSaveAsCancel</c>) in place of the buttons
    /// (<c>#presetActions</c>); refusals are shown in <c>#presetMessage</c>. Since phase 5 (M11) a
    /// category chooser (<c>#presetCategory</c>, a drop-down of "All" and the library's categories,
    /// hidden when it has none) sets what Previous and Next walk, and <c>#presetAudition</c> plays
    /// the current patch's phrase. Missing elements are skipped. Main thread only.
    /// </summary>
    public sealed class SynthPresetBar : IDisposable
    {
        public const string HiddenUssClassName = "synth-presets--hidden";
        /// <summary>The category chooser's choice for every patch.</summary>
        public const string AllCategories = "All";

        readonly SynthPresets _presets;
        readonly Label _name;
        readonly Label _message;
        readonly VisualElement _actions;
        readonly VisualElement _saveAsRow;
        readonly TextField _nameField;
        readonly Button _save;
        readonly Button _revert;
        readonly DropdownField _category;
        readonly Button _audition;
        readonly List<Action> _unregister = new List<Action>();

        public SynthPresets Presets => _presets;
        public bool IsNaming => _saveAsRow != null && !_saveAsRow.ClassListContains(HiddenUssClassName);
        public string Message => _message != null ? _message.text : "";

        public SynthPresetBar(VisualElement root, SynthPresets presets)
        {
            _presets = presets ?? throw new ArgumentNullException(nameof(presets));
            _name = root.Q<Label>("patchName");
            _message = root.Q<Label>("presetMessage");
            _actions = root.Q("presetActions");
            _saveAsRow = root.Q("presetSaveAsRow");
            _nameField = root.Q<TextField>("presetNameField");
            _save = root.Q<Button>("presetSave");
            _revert = root.Q<Button>("presetRevert");
            _category = root.Q<DropdownField>("presetCategory");
            _audition = root.Q<Button>("presetAudition");
            On(_audition, () => Report(_presets.Audition(), "this instrument plays no notes"));
            if (_category != null)
            {
                EventCallback<ChangeEvent<string>> onCategory = e => _presets.CategoryFilter = e.newValue == AllCategories ? "" : e.newValue;
                _category.RegisterValueChangedCallback(onCategory);
                _unregister.Add(() => _category.UnregisterValueChangedCallback(onCategory));
            }

            On(root.Q<Button>("presetPrevious"), () => Report(_presets.Previous(), "the patch could not be read"));
            On(root.Q<Button>("presetNext"), () => Report(_presets.Next(), "the patch could not be read"));
            On(_save, () => Report(_presets.Save(out string error), error));
            On(root.Q<Button>("presetSaveAs"), BeginSaveAs);
            On(_revert, () => Report(_presets.Revert(), "nothing to revert to"));
            On(root.Q<Button>("presetInit"), () =>
            {
                _presets.Initialise();
                Report(true, null);
            });
            On(root.Q<Button>("presetSaveAsOk"), () => CommitSaveAs());
            On(root.Q<Button>("presetSaveAsCancel"), EndSaveAs);
            if (_nameField != null)
            {
                EventCallback<KeyDownEvent> onKey = e =>
                {
                    if (e.keyCode == UnityEngine.KeyCode.Return || e.keyCode == UnityEngine.KeyCode.KeypadEnter) _ = CommitSaveAs();
                    else if (e.keyCode == UnityEngine.KeyCode.Escape) EndSaveAs();
                };
                _nameField.RegisterCallback(onKey, TrickleDown.TrickleDown);
                _unregister.Add(() => _nameField.UnregisterCallback(onKey, TrickleDown.TrickleDown));
            }

            _presets.Changed += Refresh;
            EndSaveAs();
            Refresh();
        }

        public void Dispose()
        {
            _presets.Changed -= Refresh;
            foreach (Action a in _unregister) a();
            _unregister.Clear();
        }

        void On(Button button, Action action)
        {
            if (button == null) return;
            button.clicked += action;
            _unregister.Add(() => button.clicked -= action);
        }

        void Report(bool ok, string error)
        {
            if (_message != null) _message.text = ok ? "" : error ?? "";
        }

        /// <summary>Shows the name field, filled with the current name.</summary>
        public void BeginSaveAs()
        {
            _actions?.AddToClassList(HiddenUssClassName);
            _saveAsRow?.RemoveFromClassList(HiddenUssClassName);
            if (_nameField != null)
            {
                _nameField.value = _presets.CurrentName;
                _nameField.Focus();
            }
        }

        /// <summary>Saves under the name in the field; on success the buttons come back.</summary>
        public bool CommitSaveAs()
        {
            string name = _nameField != null ? _nameField.value : _presets.CurrentName;
            bool ok = _presets.SaveAs(name, out string error);
            Report(ok, error);
            if (ok) EndSaveAs();
            return ok;
        }

        public void EndSaveAs()
        {
            _saveAsRow?.AddToClassList(HiddenUssClassName);
            _actions?.RemoveFromClassList(HiddenUssClassName);
        }

        public void Refresh()
        {
            if (_name != null) _name.text = _presets.CurrentName + (_presets.Modified ? " *" : "");
            _save?.SetEnabled(_presets.CurrentIndex >= 0 && !_presets.CurrentIsFactory);
            _revert?.SetEnabled(_presets.CurrentIndex >= 0);
            _audition?.SetEnabled(_presets.CanAudition);
            if (_category != null)
            {
                IReadOnlyList<string> categories = _presets.Library.Categories;
                _category.style.display = categories.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                var choices = new List<string>(categories.Count + 1) { AllCategories };
                choices.AddRange(categories);
                _category.choices = choices;
                _category.SetValueWithoutNotify(string.IsNullOrEmpty(_presets.CategoryFilter) ? AllCategories : _presets.CategoryFilter);
            }
        }
    }
}
