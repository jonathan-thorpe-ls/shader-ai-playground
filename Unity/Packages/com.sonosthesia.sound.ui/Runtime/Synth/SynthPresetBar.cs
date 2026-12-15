// SPDX-License-Identifier: MIT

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
    /// (<c>#presetActions</c>); refusals are shown in <c>#presetMessage</c>. Missing elements are
    /// skipped. Main thread only.
    /// </summary>
    public sealed class SynthPresetBar : IDisposable
    {
        public const string HiddenUssClassName = "synth-presets--hidden";

        readonly SynthPresets _presets;
        readonly Label _name;
        readonly Label _message;
        readonly VisualElement _actions;
        readonly VisualElement _saveAsRow;
        readonly TextField _nameField;
        readonly Button _save;
        readonly Button _revert;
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
        }
    }
}
