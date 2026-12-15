// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Binds the controls of a synth panel to a <see cref="SubtractiveSynthGenerator"/> by
    /// parameter id (phase 2 plan §7.5). A bound control carries the class
    /// <see cref="ParameterUssClassName"/>; its <c>name</c> is a <see cref="SubtractiveParam"/>
    /// id (a <see cref="Knob"/>, a <see cref="ToggleButtonGroup"/> or a <see cref="DropdownField"/>
    /// for a choice, a <see cref="Toggle"/> for an on and off parameter, or a <see cref="Slider"/>
    /// whose value text goes to a <see cref="ReadoutUssClassName"/> label beside it), or the
    /// envelope group <c>AmpEnvelope</c> or <c>FilterEnvelope</c> (an <see cref="EnvelopeGraph"/>
    /// standing for its four parameters). A control's change calls the optional
    /// <c>beforeChange</c> hook (the Inspector records undo there), then
    /// <see cref="SubtractiveSynthGenerator.SetParameter"/>, then the optional <c>afterChange</c>
    /// hook (the Inspector marks the object dirty and records prefab overrides). A
    /// <see cref="SubtractiveSynthGenerator.ParameterChanged"/>
    /// from elsewhere moves the control without raising its change event, so nothing echoes.
    /// <see cref="Poll"/> refreshes the monitors (scope <c>#scope</c>, meter <c>#meter</c>,
    /// lamps <c>#voices</c>) from the generator. Main thread only.
    /// </summary>
    public sealed class SubtractiveSynthBinding : IDisposable
    {
        public const string ParameterUssClassName = "sound-param";
        /// <summary>A label beside a bound slider that shows its value as text.</summary>
        public const string ReadoutUssClassName = "sound-param__readout";
        public const string AmpEnvelopeName = "AmpEnvelope";
        public const string FilterEnvelopeName = "FilterEnvelope";

        readonly SubtractiveSynthGenerator _synth;
        readonly Action<SubtractiveParam> _beforeChange;
        readonly Action<SubtractiveParam> _afterChange;
        readonly Dictionary<SubtractiveParam, Knob> _knobs = new Dictionary<SubtractiveParam, Knob>();
        readonly Dictionary<SubtractiveParam, ToggleButtonGroup> _choices = new Dictionary<SubtractiveParam, ToggleButtonGroup>();
        readonly Dictionary<SubtractiveParam, Toggle> _toggles = new Dictionary<SubtractiveParam, Toggle>();
        readonly Dictionary<SubtractiveParam, DropdownField> _dropdowns = new Dictionary<SubtractiveParam, DropdownField>();
        readonly Dictionary<SubtractiveParam, Slider> _sliders = new Dictionary<SubtractiveParam, Slider>();
        readonly Dictionary<SubtractiveParam, Label> _readouts = new Dictionary<SubtractiveParam, Label>();
        readonly Dictionary<SubtractiveParam, (EnvelopeGraph graph, EnvelopeField field)> _envelopeFields =
            new Dictionary<SubtractiveParam, (EnvelopeGraph, EnvelopeField)>();
        readonly Dictionary<EnvelopeGraph, (SubtractiveParam[] parameters, Label readout)> _envelopes =
            new Dictionary<EnvelopeGraph, (SubtractiveParam[], Label)>();
        readonly Dictionary<SubtractiveParam, ParamInfo> _info = new Dictionary<SubtractiveParam, ParamInfo>();
        readonly List<string> _unknown = new List<string>();
        readonly List<Action> _unregister = new List<Action>();

        readonly Scope _scope;
        readonly Meter _meter;
        readonly VoiceLamps _lamps;
        readonly float[] _scopeSamples = new float[2048];
        readonly VoiceState[] _voices = new VoiceState[SubtractiveSynth.MaxVoices];
        long _peakCursor;

        int _sending = -1;

        public SubtractiveSynthGenerator Synth => _synth;

        /// <summary>Parameters with a bound control, in the order found; a parameter bound twice appears twice.</summary>
        public List<SubtractiveParam> BoundParameters { get; } = new List<SubtractiveParam>();

        /// <summary>Names of elements marked as bound that name no parameter or envelope group.</summary>
        public IReadOnlyList<string> UnknownNames => _unknown;

        public SubtractiveSynthBinding(VisualElement root, SubtractiveSynthGenerator synth,
            Action<SubtractiveParam> beforeChange = null, Action<SubtractiveParam> afterChange = null)
        {
            _synth = synth ?? throw new ArgumentNullException(nameof(synth));
            _beforeChange = beforeChange;
            _afterChange = afterChange;

            root.Query(className: ParameterUssClassName).ForEach(Bind);
            _scope = root.Q<Scope>("scope");
            _meter = root.Q<Meter>("meter");
            _lamps = root.Q<VoiceLamps>("voices");
            if (_lamps != null) _lamps.count = SubtractiveSynth.MaxVoices;

            _synth.ParameterChanged += OnParameterChanged;
            Refresh();
        }

        public void Dispose()
        {
            _synth.ParameterChanged -= OnParameterChanged;
            foreach (Action a in _unregister) a();
            _unregister.Clear();
        }

        /// <summary>The parameters of an envelope group, in the order attack, decay, sustain, release.</summary>
        public static SubtractiveParam[] EnvelopeParameters(string groupName)
        {
            switch (groupName)
            {
                case AmpEnvelopeName:
                    return new[] { SubtractiveParam.AmpAttack, SubtractiveParam.AmpDecay, SubtractiveParam.AmpSustain, SubtractiveParam.AmpRelease };
                case FilterEnvelopeName:
                    return new[] { SubtractiveParam.FilterAttack, SubtractiveParam.FilterDecay, SubtractiveParam.FilterSustain, SubtractiveParam.FilterRelease };
                default:
                    return null;
            }
        }

        ParamInfo Info(SubtractiveParam p)
        {
            if (!_info.TryGetValue(p, out ParamInfo i)) _info[p] = i = SubtractiveParameters.Info(p);
            return i;
        }

        void Bind(VisualElement element)
        {
            string id = element.name ?? "";
            if (element is EnvelopeGraph graph && EnvelopeParameters(id) is SubtractiveParam[] envelope)
            {
                BindEnvelope(graph, envelope);
                return;
            }
            if (!SubtractiveParameters.TryParse(id, out SubtractiveParam p))
            {
                _unknown.Add(id);
                return;
            }
            switch (element)
            {
                case Knob knob:
                    BindKnob(knob, p);
                    break;
                case ToggleButtonGroup group:
                    BindChoice(group, p);
                    break;
                case Toggle toggle:
                    BindToggle(toggle, p);
                    break;
                case DropdownField dropdown:
                    BindDropdown(dropdown, p);
                    break;
                case Slider slider:
                    BindSlider(slider, p);
                    break;
                default:
                    _unknown.Add(id);
                    return;
            }
            BoundParameters.Add(p);
        }

        void BindDropdown(DropdownField dropdown, SubtractiveParam p)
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

        /// <summary>
        /// A slider moves over the normalised range, like a knob; its value text goes to a label
        /// with the class <see cref="ReadoutUssClassName"/> beside it (in the same parent).
        /// </summary>
        void BindSlider(Slider slider, SubtractiveParam p)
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

        void BindKnob(Knob knob, SubtractiveParam p)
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

        void BindChoice(ToggleButtonGroup group, SubtractiveParam p)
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

        void BindToggle(Toggle toggle, SubtractiveParam p)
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

        void BindEnvelope(EnvelopeGraph graph, SubtractiveParam[] parameters)
        {
            ParamInfo time = Info(parameters[0]);
            graph.SetTimeScale(time.spec.min, time.spec.max, time.ToNormalised, time.FromNormalised);
            Label readout = graph.parent?.Q<Label>(className: "synth-envelope__readout");
            _envelopes[graph] = (parameters, readout);
            for (int i = 0; i < 4; i++)
            {
                _envelopeFields[parameters[i]] = (graph, (EnvelopeField)i); // attack, decay, sustain, release
                BoundParameters.Add(parameters[i]);
            }
            Action<EnvelopeField, float> onChange = (field, value) => Send(parameters[(int)field], value);
            graph.changed += onChange;
            _unregister.Add(() => graph.changed -= onChange);
        }

        /// <summary>A stepped continuous parameter (<see cref="ParamInfo.steps"/>) lands exactly on a step.</summary>
        static float Snap(ParamInfo info, float value)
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

        void Send(SubtractiveParam p, float value)
        {
            _beforeChange?.Invoke(p);
            int previous = _sending;
            _sending = (int)p;
            try
            {
                _synth.SetParameter(p, value);
            }
            finally
            {
                _sending = previous;
            }
            _afterChange?.Invoke(p);
            // The control already shows the value; only its text follows the (clamped) target.
            ShowText(p, _synth.GetParameterTarget(p));
        }

        void OnParameterChanged(SubtractiveParam p, float value)
        {
            if ((int)p == _sending) return;
            Show(p, value);
        }

        /// <summary>Moves every control to the generator's current targets, without change events.</summary>
        public void Refresh()
        {
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                Show((SubtractiveParam)p, _synth.GetParameterTarget((SubtractiveParam)p));
        }

        void Show(SubtractiveParam p, float value)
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
            if (_envelopeFields.TryGetValue(p, out var envelope)) envelope.graph.SetWithoutNotify(envelope.field, value);
            ShowText(p, value);
        }

        /// <summary>
        /// A value as text. A slot's amount is shown in its destination's unit (phase 2 plan
        /// §7.8), so "+12.0 st" for half the amount on pitch.
        /// </summary>
        string Text(SubtractiveParam p, float value)
        {
            int slot = SubtractiveParameters.SlotOf(p);
            if (slot >= 0 && p == SubtractiveParameters.SlotAmount(slot))
            {
                var destination = (ModDestination)(int)Math.Round(_synth.GetParameterTarget(SubtractiveParameters.SlotDestination(slot)));
                return ModulationText.FormatAmount(destination, value);
            }
            return Info(p).Format(value);
        }

        void ShowText(SubtractiveParam p, float value)
        {
            if (_knobs.TryGetValue(p, out Knob knob)) knob.valueText = Text(p, value);
            if (_readouts.TryGetValue(p, out Label readout)) readout.text = Text(p, value);
            // A new destination changes the unit of its slot's amount.
            int slot = SubtractiveParameters.SlotOf(p);
            if (slot >= 0 && p == SubtractiveParameters.SlotDestination(slot))
            {
                SubtractiveParam amount = SubtractiveParameters.SlotAmount(slot);
                ShowText(amount, _synth.GetParameterTarget(amount));
            }
            if (_envelopeFields.TryGetValue(p, out var envelope) && _envelopes.TryGetValue(envelope.graph, out var group) && group.readout != null)
            {
                SubtractiveParam[] ps = group.parameters;
                group.readout.text =
                    "A " + Info(ps[0]).Format(_synth.GetParameterTarget(ps[0])) +
                    "   D " + Info(ps[1]).Format(_synth.GetParameterTarget(ps[1])) +
                    "   S " + Info(ps[2]).Format(_synth.GetParameterTarget(ps[2])) +
                    "   R " + Info(ps[3]).Format(_synth.GetParameterTarget(ps[3]));
            }
        }

        /// <summary>Refreshes the monitors from the generator; <paramref name="seconds"/> since the last call. Safe without an instance.</summary>
        public void Poll(float seconds)
        {
            if (_scope != null)
            {
                int n = _synth.ReadScope(_scopeSamples, out _);
                _scope.SetSamples(_scopeSamples, n);
            }
            if (_meter != null)
            {
                if (_synth.ReadPeaks(ref _peakCursor, out float left, out float right, out long clamped))
                    _meter.Feed(left, right, clamped, seconds);
                else
                    _meter.Feed(0f, 0f, 0, seconds);
            }
            if (_lamps != null)
            {
                int n = _synth.ReadVoices(_voices);
                for (int v = 0; v < SubtractiveSynth.MaxVoices; v++)
                {
                    if (v >= n)
                    {
                        _lamps.SetLamp(v, VoiceLampState.Free, 0f);
                        continue;
                    }
                    VoiceState s = _voices[v];
                    _lamps.SetLamp(v, LampState(s.flags), s.level);
                }
            }
        }

        /// <summary>A slot's lamp state from its flags.</summary>
        public static VoiceLampState LampState(VoiceFlags flags)
        {
            if ((flags & VoiceFlags.Stolen) != 0) return VoiceLampState.Stolen;
            if ((flags & VoiceFlags.Active) == 0) return VoiceLampState.Free;
            return (flags & VoiceFlags.Released) != 0 ? VoiceLampState.Released : VoiceLampState.Sounding;
        }
    }
}
