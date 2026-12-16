// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 2 plan §7.5; on ParamControlBinder since phase 4 plan §5.6, M13).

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
        public const string ParameterUssClassName = ParamControlBinder.ParameterUssClassName;
        /// <summary>A label beside a bound slider that shows its value as text.</summary>
        public const string ReadoutUssClassName = ParamControlBinder.ReadoutUssClassName;
        public const string AmpEnvelopeName = "AmpEnvelope";
        public const string FilterEnvelopeName = "FilterEnvelope";

        readonly SubtractiveSynthGenerator _synth;
        /// <summary>The controls bound by name (phase 4, M13: shared with the resonator's panel).</summary>
        readonly ParamControlBinder _binder;
        readonly Dictionary<SubtractiveParam, (EnvelopeGraph graph, EnvelopeField field)> _envelopeFields =
            new Dictionary<SubtractiveParam, (EnvelopeGraph, EnvelopeField)>();
        readonly Dictionary<EnvelopeGraph, (SubtractiveParam[] parameters, Label readout)> _envelopes =
            new Dictionary<EnvelopeGraph, (SubtractiveParam[], Label)>();
        readonly List<string> _unknown = new List<string>();
        readonly List<Action> _unregister = new List<Action>();

        readonly Scope _scope;
        readonly Meter _meter;
        readonly VoiceLamps _lamps;
        readonly float[] _scopeSamples = new float[2048];
        readonly VoiceState[] _voices = new VoiceState[SubtractiveSynth.SlotCount];
        long _peakCursor;

        public SubtractiveSynthGenerator Synth => _synth;

        /// <summary>Parameters with a bound control, in the order found; a parameter bound twice appears twice.</summary>
        public List<SubtractiveParam> BoundParameters { get; } = new List<SubtractiveParam>();

        /// <summary>Names of elements marked as bound that name no parameter or envelope group.</summary>
        public IReadOnlyList<string> UnknownNames => _unknown;

        public SubtractiveSynthBinding(VisualElement root, SubtractiveSynthGenerator synth,
            Action<SubtractiveParam> beforeChange = null, Action<SubtractiveParam> afterChange = null)
        {
            _synth = synth ?? throw new ArgumentNullException(nameof(synth));
            _binder = new ParamControlBinder(
                p => SubtractiveParameters.Info((SubtractiveParam)p),
                p => _synth.GetParameterTarget((SubtractiveParam)p),
                (p, v) => _synth.SetParameter((SubtractiveParam)p, v),
                beforeChange != null ? p => beforeChange((SubtractiveParam)p) : (Action<int>)null,
                afterChange != null ? p => afterChange((SubtractiveParam)p) : (Action<int>)null,
                (p, v) => Text((SubtractiveParam)p, v));
            _binder.TextShown += OnTextShown;

            root.Query(className: ParameterUssClassName).ForEach(Bind);
            _scope = root.Q<Scope>("scope");
            _meter = root.Q<Meter>("meter");
            _lamps = root.Q<VoiceLamps>("voices");
            if (_lamps != null) _lamps.count = SubtractiveSynth.SlotCount;

            _synth.ParameterChanged += OnParameterChanged;
            Refresh();
        }

        public void Dispose()
        {
            _synth.ParameterChanged -= OnParameterChanged;
            _binder.TextShown -= OnTextShown;
            _binder.Dispose();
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

        ParamInfo Info(SubtractiveParam p) => _binder.Info((int)p);

        void Bind(VisualElement element)
        {
            string id = element.name ?? "";
            if (element is EnvelopeGraph graph && EnvelopeParameters(id) is SubtractiveParam[] envelope)
            {
                BindEnvelope(graph, envelope);
                return;
            }
            if (!SubtractiveParameters.TryParse(id, out SubtractiveParam p) || !_binder.Bind(element, (int)p))
            {
                _unknown.Add(id);
                return;
            }
            BoundParameters.Add(p);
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
            Action<EnvelopeField, float> onChange = (field, value) => _binder.Send((int)parameters[(int)field], value);
            graph.changed += onChange;
            _unregister.Add(() => graph.changed -= onChange);
        }

        void OnParameterChanged(SubtractiveParam p, float value)
        {
            if (_binder.IsSending((int)p)) return;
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
            if (_envelopeFields.TryGetValue(p, out var envelope)) envelope.graph.SetWithoutNotify(envelope.field, value);
            _binder.Show((int)p, value);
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

        /// <summary>After a value's text: a slot's amount follows its destination's unit; an envelope's readout follows its four values.</summary>
        void OnTextShown(int index, float value)
        {
            var p = (SubtractiveParam)index;
            // A new destination changes the unit of its slot's amount.
            int slot = SubtractiveParameters.SlotOf(p);
            if (slot >= 0 && p == SubtractiveParameters.SlotDestination(slot))
            {
                SubtractiveParam amount = SubtractiveParameters.SlotAmount(slot);
                _binder.ShowText((int)amount, _synth.GetParameterTarget(amount));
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
                for (int v = 0; v < SubtractiveSynth.SlotCount; v++)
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
