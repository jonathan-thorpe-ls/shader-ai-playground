// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M7), on the controls of ParamPanelBuilder and ParamControlBinder.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;
using E = Sonosthesia.Sound.Engine.EffectChainParameters;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// A chain of effects as controls (phase 8 plan §5.6): it fills <c>#effectSlots</c> with a
    /// column for each slot (which module, a switch, mix, level, then the module's own cells) and
    /// <c>#effectOutput</c> with the chain's gains and tempo, and keeps them in step with an
    /// <see cref="EffectHostBase"/>. A column is made again when its slot is given another module.
    /// <see cref="Poll"/> refreshes the scope <c>#scope</c> and the meter <c>#meter</c>. Main thread only.
    /// </summary>
    public sealed class EffectsBinding : IDisposable
    {
        public const string SlotsName = "effectSlots", OutputName = "effectOutput";
        public const string SlotUssClassName = "effect-slot";
        public const string EmptySlotUssClassName = "effect-slot--empty";
        public const string OffSlotUssClassName = "effect-slot--off";

        readonly EffectHostBase _effects;
        readonly Action _beforeChange, _afterChange;
        readonly VisualElement[] _slots = new VisualElement[E.Slots];
        readonly ParamControlBinder[] _binders = new ParamControlBinder[E.Slots + 1];
        /// <summary>A slot whose controls are to be made again: no module's.</summary>
        const ModuleType Stale = (ModuleType)(-1);
        readonly ModuleType[] _shown = new ModuleType[E.Slots];
        readonly Scope _scope;
        readonly Meter _meter;
        readonly float[] _scopeSamples = new float[2048];
        long _peakCursor;
        bool _choosing;

        public EffectHostBase Effects => _effects;

        /// <param name="beforeChange">Called before a control changes the effects (an Inspector records an undo).</param>
        /// <param name="afterChange">Called after it did.</param>
        public EffectsBinding(VisualElement root, EffectHostBase effects, Action beforeChange = null, Action afterChange = null)
        {
            _effects = effects != null ? effects : throw new ArgumentNullException(nameof(effects));
            _beforeChange = beforeChange;
            _afterChange = afterChange;
            VisualElement slots = root.Q(SlotsName);
            if (slots != null)
            {
                slots.Clear();
                for (int s = 0; s < E.Slots; s++)
                {
                    _slots[s] = new VisualElement { name = "slot" + (s + 1) };
                    _slots[s].AddToClassList(SlotUssClassName);
                    slots.Add(_slots[s]);
                    Build(s);
                }
            }
            VisualElement output = root.Q(OutputName);
            if (output != null)
            {
                output.Clear();
                ParamControlBinder binder = _binders[E.Slots] = Binder();
                for (int p = E.InputGainDb; p < E.Count; p++) output.Add(Make(binder, p));
            }
            _scope = root.Q<Scope>("scope");
            _meter = root.Q<Meter>("meter");
            _effects.ParameterChanged += OnParameterChanged;
            _effects.ModuleChanged += OnModuleChanged;
        }

        public void Dispose()
        {
            _effects.ParameterChanged -= OnParameterChanged;
            _effects.ModuleChanged -= OnModuleChanged;
            foreach (ParamControlBinder b in _binders) b?.Dispose();
        }

        ParamControlBinder Binder() => new ParamControlBinder(
            p => _effects.Info(p), _effects.GetParameterTarget, _effects.SetParameter,
            _beforeChange != null ? _ => _beforeChange() : (Action<int>)null, _afterChange != null ? _ => _afterChange() : (Action<int>)null);

        VisualElement Make(ParamControlBinder binder, int parameter)
        {
            ParamInfo info = _effects.Info(parameter);
            VisualElement control;
            if (info.kind == ParamKind.Toggle)
            {
                control = new Toggle();
                control.AddToClassList(ParamPanelBuilder.ToggleUssClassName);
            }
            else if (info.kind == ParamKind.Choice)
            {
                control = new DropdownField { label = info.label };
                control.AddToClassList(ParamPanelBuilder.DropdownUssClassName);
            }
            else control = new Knob { label = info.label };
            control.name = info.id;
            control.AddToClassList(ParamControlBinder.ParameterUssClassName);
            binder.Bind(control, parameter);
            binder.Show(parameter, _effects.GetParameterTarget(parameter));
            return control;
        }

        void Build(int slot)
        {
            VisualElement column = _slots[slot];
            if (column == null) return;
            _binders[slot]?.Dispose();
            column.Clear();
            ModuleType module = _shown[slot] = _effects.ModuleIn(slot);
            ModuleInfo info = ModuleInfo.Of(module);
            bool empty = module == ModuleType.Off;
            column.EnableInClassList(EmptySlotUssClassName, empty);

            var head = new VisualElement();
            head.AddToClassList("effect-slot__head");
            column.Add(head);
            var number = new Label((slot + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            number.AddToClassList("effect-slot__number");
            head.Add(number);
            var choice = new DropdownField { name = "module", tooltip = "The effect in this slot", choices = new List<string>(ModuleInfo.EffectLabels()) };
            choice.AddToClassList("effect-slot__module");
            choice.SetValueWithoutNotify(info.label);
            choice.RegisterValueChangedCallback(e =>
            {
                if (e.target != choice || choice.index < 0) return;
                _beforeChange?.Invoke();
                // Made again from here and not from the event this raises: the drop-down is still telling of its change.
                _choosing = true;
                try { _effects.SetModule(slot, (ModuleType)choice.index); }
                finally { _choosing = false; }
                _shown[slot] = Stale;
                _afterChange?.Invoke();
                column.schedule.Execute(() => { if (_shown[slot] != _effects.ModuleIn(slot)) Build(slot); });
            });
            head.Add(choice);

            ParamControlBinder binder = _binders[slot] = Binder();
            if (!empty) head.Add(Make(binder, E.Of(slot, E.On)));
            var summary = new Label(empty ? "Empty: the sound passes untouched." : info.summary);
            summary.AddToClassList("effect-slot__summary");
            column.Add(summary);
            if (!empty)
            {
                var cells = new VisualElement();
                cells.AddToClassList("effect-slot__cells");
                column.Add(cells);
                for (int k = 0; k < info.cells.Count; k++) cells.Add(Make(binder, E.Cell(slot, k)));
                var out_ = new VisualElement();
                out_.AddToClassList("effect-slot__out");
                column.Add(out_);
                out_.Add(Make(binder, E.Of(slot, E.Mix)));
                out_.Add(Make(binder, E.Of(slot, E.LevelDb)));
            }
            ShowOn(slot);
        }

        void ShowOn(int slot) => _slots[slot]?.EnableInClassList(OffSlotUssClassName,
            _shown[slot] != ModuleType.Off && _effects.GetParameterTarget(E.Of(slot, E.On)) < 0.5f);

        void OnModuleChanged(int slot)
        {
            if (!_choosing && _shown[slot] != _effects.ModuleIn(slot)) Build(slot);
        }

        void OnParameterChanged(int parameter, float value)
        {
            int slot = E.SlotOf(parameter);
            if (slot >= 0 && (_shown[slot] != _effects.ModuleIn(slot) || parameter == E.Of(slot, E.Type))) return;
            ParamControlBinder binder = _binders[slot < 0 ? E.Slots : slot];
            if (binder != null && !binder.IsSending(parameter)) binder.Show(parameter, value);
            if (slot >= 0) ShowOn(slot);
        }

        /// <summary>Refreshes the monitors; <paramref name="seconds"/> since the last call. Safe without an instance.</summary>
        public void Poll(float seconds)
        {
            if (_scope != null) _scope.SetSamples(_scopeSamples, _effects.ReadScope(_scopeSamples, out _));
            if (_meter == null) return;
            if (_effects.ReadPeaks(ref _peakCursor, out float left, out float right, out long clamped)) _meter.Feed(left, right, clamped, seconds);
            else _meter.Feed(0f, 0f, 0, seconds);
        }
    }
}
