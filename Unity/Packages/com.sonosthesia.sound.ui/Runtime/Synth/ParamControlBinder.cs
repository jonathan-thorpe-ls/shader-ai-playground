// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13): extracted from SubtractiveSynthBinding,
// unchanged in behaviour, so the synth's panel and the resonator's bind their controls the same way.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Binds controls to an instrument's parameters by index (phase 4 plan §5.6): a
    /// <see cref="Knob"/>, a <see cref="ToggleButtonGroup"/> or a <see cref="DropdownField"/> for a
    /// choice, a <see cref="Toggle"/> for an on and off parameter, or a <see cref="Slider"/> whose
    /// value text goes to a <see cref="ReadoutUssClassName"/> label beside it. The instrument is
    /// reached through delegates: its parameters' <see cref="ParamInfo"/>, their targets, and the
    /// setter. A control's change calls the optional <c>beforeChange</c> hook, the setter, then the
    /// optional <c>afterChange</c> hook. <see cref="Show"/> moves a control without raising its
    /// change event; <see cref="IsSending"/> tells a parameter-change handler to ignore the echo of
    /// a change this binder is sending. Main thread only.
    /// </summary>
    public sealed class ParamControlBinder : IDisposable
    {
        public const string ParameterUssClassName = "sound-param";
        /// <summary>A label beside a bound slider that shows its value as text.</summary>
        public const string ReadoutUssClassName = "sound-param__readout";

        readonly Func<int, ParamInfo> _infoOf;
        readonly Func<int, float> _get;
        readonly Action<int, float> _set;
        readonly Func<int, float, string> _text;
        readonly Action<int> _beforeChange;
        readonly Action<int> _afterChange;
        readonly Dictionary<int, Knob> _knobs = new Dictionary<int, Knob>();
        readonly Dictionary<int, ToggleButtonGroup> _choices = new Dictionary<int, ToggleButtonGroup>();
        readonly Dictionary<int, Toggle> _toggles = new Dictionary<int, Toggle>();
        readonly Dictionary<int, DropdownField> _dropdowns = new Dictionary<int, DropdownField>();
        readonly Dictionary<int, Slider> _sliders = new Dictionary<int, Slider>();
        readonly Dictionary<int, Label> _readouts = new Dictionary<int, Label>();
        readonly Dictionary<int, ParamInfo> _info = new Dictionary<int, ParamInfo>();
        readonly List<Action> _unregister = new List<Action>();
        int _sending = -1;

        /// <summary>A parameter's value text was shown (after <see cref="ShowText"/>), for text that depends on it elsewhere.</summary>
        public event Action<int, float> TextShown;

        /// <param name="info">A parameter's description.</param>
        /// <param name="get">A parameter's current target.</param>
        /// <param name="set">Sets a parameter's target.</param>
        /// <param name="text">A value as text; null: <see cref="ParamInfo.Format"/>.</param>
        public ParamControlBinder(Func<int, ParamInfo> info, Func<int, float> get, Action<int, float> set,
            Action<int> beforeChange = null, Action<int> afterChange = null, Func<int, float, string> text = null)
        {
            _infoOf = info ?? throw new ArgumentNullException(nameof(info));
            _get = get ?? throw new ArgumentNullException(nameof(get));
            _set = set ?? throw new ArgumentNullException(nameof(set));
            _text = text;
            _beforeChange = beforeChange;
            _afterChange = afterChange;
        }

        public void Dispose()
        {
            foreach (Action a in _unregister) a();
            _unregister.Clear();
        }

        public ParamInfo Info(int p)
        {
            if (!_info.TryGetValue(p, out ParamInfo i)) _info[p] = i = _infoOf(p);
            return i;
        }

        /// <summary>True while this binder sends a change of <paramref name="p"/>: its parameter-changed echo is to be ignored.</summary>
        public bool IsSending(int p) => p == _sending;

        /// <summary>Binds a control to a parameter. False when the element is not a kind of control it binds.</summary>
        public bool Bind(VisualElement element, int p)
        {
            switch (element)
            {
                case Knob knob:
                    BindKnob(knob, p);
                    return true;
                case ToggleButtonGroup group:
                    BindChoice(group, p);
                    return true;
                case Toggle toggle:
                    BindToggle(toggle, p);
                    return true;
                case DropdownField dropdown:
                    BindDropdown(dropdown, p);
                    return true;
                case Slider slider:
                    BindSlider(slider, p);
                    return true;
                default:
                    return false;
            }
        }

        void BindDropdown(DropdownField dropdown, int p)
        {
            ParamInfo info = Info(p);
            _dropdowns[p] = dropdown;
            // No label is added: a slot's fields sit in a row under column headings.
            dropdown.choices = new List<string>(info.choices ?? Array.Empty<string>());
            EventCallback<ChangeEvent<string>> onChange = e =>
            {
                if (e.target != dropdown) return;
                int index = dropdown.index;
                if (index >= 0) Send(p, info.spec.min + index);
            };
            dropdown.RegisterValueChangedCallback(onChange);
            _unregister.Add(() => dropdown.UnregisterValueChangedCallback(onChange));
        }

        /// <summary>Other names for a choice's options, as many as before: a drop-down lists them and shows the value of now by its new name.</summary>
        public void SetChoices(int p, string[] choices)
        {
            ParamInfo info = Info(p);
            info.choices = choices;
            _info[p] = info;
            if (!_dropdowns.TryGetValue(p, out DropdownField dropdown)) return;
            dropdown.choices = new List<string>(choices);
            Show(p, _get(p));
        }

        /// <summary>
        /// A slider moves over the normalised range, like a knob; its value text goes to a label
        /// with the class <see cref="ReadoutUssClassName"/> beside it (in the same parent).
        /// </summary>
        void BindSlider(Slider slider, int p)
        {
            ParamInfo info = Info(p);
            _sliders[p] = slider;
            slider.lowValue = 0f;
            slider.highValue = 1f;
            Label readout = slider.parent?.Q<Label>(className: ReadoutUssClassName);
            if (readout != null) _readouts[p] = readout;
            EventCallback<ChangeEvent<float>> onChange = e =>
            {
                if (e.target != slider) return;
                Send(p, Snap(info, info.FromNormalised(e.newValue)));
            };
            slider.RegisterValueChangedCallback(onChange);
            _unregister.Add(() => slider.UnregisterValueChangedCallback(onChange));
        }

        void BindKnob(Knob knob, int p)
        {
            ParamInfo info = Info(p);
            _knobs[p] = knob;
            if (string.IsNullOrEmpty(knob.label)) knob.label = info.label;
            knob.bipolar = info.Bipolar;
            knob.steps = info.kind != ParamKind.Continuous ? (int)Math.Round(info.spec.max - info.spec.min) : info.steps;
            knob.defaultValue = info.ToNormalised(info.spec.defaultValue);
            EventCallback<ChangeEvent<float>> onChange = e =>
            {
                if (e.target != knob) return;
                Send(p, Snap(info, info.FromNormalised(e.newValue)));
            };
            knob.RegisterValueChangedCallback(onChange);
            _unregister.Add(() => knob.UnregisterValueChangedCallback(onChange));
        }

        void BindChoice(ToggleButtonGroup group, int p)
        {
            ParamInfo info = Info(p);
            _choices[p] = group;
            if (string.IsNullOrEmpty(group.label)) group.label = info.label;
            group.isMultipleSelection = false;
            group.allowEmptySelection = false;
            if (group.Query<Button>().ToList().Count == 0 && info.choices != null)
                foreach (string choice in info.choices) group.Add(new Button { text = choice });
            EventCallback<ChangeEvent<ToggleButtonGroupState>> onChange = e =>
            {
                if (e.target != group) return;
                int selected = Selected(e.newValue);
                if (selected >= 0) Send(p, info.spec.min + selected);
            };
            group.RegisterValueChangedCallback(onChange);
            _unregister.Add(() => group.UnregisterValueChangedCallback(onChange));
        }

        void BindToggle(Toggle toggle, int p)
        {
            _toggles[p] = toggle;
            if (string.IsNullOrEmpty(toggle.label)) toggle.label = Info(p).label;
            EventCallback<ChangeEvent<bool>> onChange = e =>
            {
                if (e.target != toggle) return;
                Send(p, e.newValue ? 1f : 0f);
            };
            toggle.RegisterValueChangedCallback(onChange);
            _unregister.Add(() => toggle.UnregisterValueChangedCallback(onChange));
        }

        /// <summary>A stepped continuous parameter (<see cref="ParamInfo.steps"/>) lands exactly on a step.</summary>
        public static float Snap(ParamInfo info, float value)
        {
            if (info.kind != ParamKind.Continuous || info.steps <= 0) return value;
            double step = (info.spec.max - info.spec.min) / (double)info.steps;
            return (float)(info.spec.min + Math.Round((value - info.spec.min) / step) * step);
        }

        static int Selected(ToggleButtonGroupState state)
        {
            for (int i = 0; i < state.length; i++)
                if (state[i]) return i;
            return -1;
        }

        /// <summary>A change from a control (or another control the caller binds): the hooks, the setter, then the value text of the (clamped) target.</summary>
        public void Send(int p, float value)
        {
            _beforeChange?.Invoke(p);
            int previous = _sending;
            _sending = p;
            try
            {
                _set(p, value);
            }
            finally
            {
                _sending = previous;
            }
            _afterChange?.Invoke(p);
            // The control already shows the value; only its text follows the (clamped) target.
            ShowText(p, _get(p));
        }

        /// <summary>Moves the parameter's controls to a value, without change events, and shows its text.</summary>
        public void Show(int p, float value)
        {
            ParamInfo info = Info(p);
            if (_knobs.TryGetValue(p, out Knob knob)) knob.SetValueWithoutNotify(info.ToNormalised(value));
            if (_choices.TryGetValue(p, out ToggleButtonGroup group))
            {
                int count = group.Query<Button>().ToList().Count;
                int index = (int)Math.Round(value - info.spec.min);
                if (count > 0 && index >= 0 && index < count)
                {
                    var options = new bool[count];
                    options[index] = true;
                    group.SetValueWithoutNotify(ToggleButtonGroupState.CreateFromOptions(options));
                }
            }
            if (_toggles.TryGetValue(p, out Toggle toggle)) toggle.SetValueWithoutNotify(value >= 0.5f);
            if (_dropdowns.TryGetValue(p, out DropdownField dropdown))
            {
                int index = (int)Math.Round(value - info.spec.min);
                if (index >= 0 && index < dropdown.choices.Count) dropdown.SetValueWithoutNotify(dropdown.choices[index]);
            }
            if (_sliders.TryGetValue(p, out Slider slider)) slider.SetValueWithoutNotify(info.ToNormalised(value));
            ShowText(p, value);
        }

        /// <summary>A value as text: the <c>text</c> delegate's, else <see cref="ParamInfo.Format"/>.</summary>
        public string Text(int p, float value) => _text != null ? _text(p, value) : Info(p).Format(value);

        /// <summary>The value text of a knob and of a slider's readout, then <see cref="TextShown"/>.</summary>
        public void ShowText(int p, float value)
        {
            if (_knobs.TryGetValue(p, out Knob knob)) knob.valueText = Text(p, value);
            if (_readouts.TryGetValue(p, out Label readout)) readout.text = Text(p, value);
            TextShown?.Invoke(p, value);
        }

        /// <summary>The knob bound to a parameter, if any.</summary>
        public bool TryGetKnob(int p, out Knob knob) => _knobs.TryGetValue(p, out knob);
    }
}
