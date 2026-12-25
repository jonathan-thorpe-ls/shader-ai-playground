// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M14).

using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;
using L = Sonosthesia.Sound.UI.Synth.SemiModularPanelLayout;
using P = Sonosthesia.Sound.Engine.SemiModularParameters;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// The page of the semi-modular instrument's envelopes (phase 8, M14): one editor that shows the
    /// envelope chosen, whether it counts beats and starts again, and for the point last pressed what
    /// macro its time and its level follow. Every gesture gives the instrument a whole new shape.
    /// </summary>
    public sealed class SemiModularEnvelopeBinding : IDisposable
    {
        static readonly float[] AgainBeats = { 0f, 0.25f, 0.5f, 1f, 2f, 3f, 4f, 6f, 8f, 16f, 32f };

        readonly SemiModularSynthGenerator _synth;
        readonly Action _beforeChange, _afterChange;
        readonly ToggleButtonGroup _selector;
        readonly BreakpointEditor _editor;
        readonly Toggle _beats;
        readonly DropdownField _again, _timeMacro, _levelMacro;
        readonly Slider _timeAmount, _levelAmount;
        readonly Label _timeText, _levelText, _readout;
        readonly VisualElement _point;
        bool _sending;

        /// <summary>The envelope shown, from 0.</summary>
        public int Shown { get; private set; }
        public BreakpointEditor Editor => _editor;

        public SemiModularEnvelopeBinding(VisualElement root, SemiModularSynthGenerator synth, Action beforeChange, Action afterChange)
        {
            _synth = synth;
            _beforeChange = beforeChange;
            _afterChange = afterChange;
            _editor = root.Q<BreakpointEditor>(L.EnvelopeEditorName);
            _synth.EnvelopeChanged += OnEnvelopeChanged;
            if (_editor == null) return;
            _selector = root.Q<ToggleButtonGroup>(L.EnvelopeSelectorName);
            _beats = root.Q<Toggle>(L.BeatsName);
            _again = root.Q<DropdownField>(L.AgainName);
            _point = root.Q(L.PointName);
            _timeMacro = root.Q<DropdownField>(L.TimeMacroName);
            _levelMacro = root.Q<DropdownField>(L.LevelMacroName);
            _timeAmount = root.Q<Slider>(L.TimeAmountName);
            _levelAmount = root.Q<Slider>(L.LevelAmountName);
            _timeText = root.Q<Label>(L.TimeAmountName + "Text");
            _levelText = root.Q<Label>(L.LevelAmountName + "Text");
            _readout = root.Q<Label>(L.EnvelopeReadoutName);

            _editor.edited += OnEdited;
            _editor.selectionChanged += ShowPoint;
            _selector.RegisterValueChangedCallback(e =>
            {
                if (e.target != _selector) return;
                for (int k = 0; k < P.Envelopes; k++)
                    if (e.newValue[k]) Show(k);
            });
            _beats.RegisterValueChangedCallback(e =>
            {
                if (e.target == _beats) Change(s => CountIn(s, e.newValue, _synth.GetParameterTarget(P.Tempo)));
            });
            _again.choices = new List<string>(Array.ConvertAll(AgainBeats, AgainText));
            _again.RegisterValueChangedCallback(e =>
            {
                if (e.target == _again && _again.index >= 0) Change(s => s.retriggerBeats = AgainBeats[_again.index]);
            });
            _timeMacro.RegisterValueChangedCallback(e => { if (e.target == _timeMacro) OnMacro(true); });
            _levelMacro.RegisterValueChangedCallback(e => { if (e.target == _levelMacro) OnMacro(false); });
            _timeAmount.RegisterValueChangedCallback(e => { if (e.target == _timeAmount) OnMacro(true); });
            _levelAmount.RegisterValueChangedCallback(e => { if (e.target == _levelAmount) OnMacro(false); });
            root.Q<Button>(L.ZoomInName).clicked += () => _editor.Zoom(2f);
            root.Q<Button>(L.ZoomOutName).clicked += () => _editor.Zoom(0.5f);
            root.Q<Button>(L.ShowAllName).clicked += _editor.ShowAll;
            Show(0);
        }

        public void Dispose() => _synth.EnvelopeChanged -= OnEnvelopeChanged;

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        static string AgainText(float beats) => beats <= 0f ? "Never" : beats == 1f ? "Every beat" : beats < 1f ? Inv($"Every 1/{1f / beats:0.##} beat") : Inv($"Every {beats:0.##} beats");

        /// <summary>The same envelope with its times counted in beats, or in seconds: it sounds the same at this tempo.</summary>
        static void CountIn(PatchEnvelope shape, bool beats, float tempo)
        {
            if (shape.beats == beats) return;
            shape.beats = beats;
            float factor = beats ? tempo / 60f : 60f / tempo;
            for (int i = 0; i < shape.points.Count; i++)
            {
                PatchPoint p = shape.points[i];
                p.time *= factor;
                shape.points[i] = p;
            }
        }

        // ------------------------------------------------------------------ to the instrument

        void Change(Action<PatchEnvelope> change)
        {
            var shape = new PatchEnvelope(_synth.GetEnvelope(Shown));
            change(shape);
            Send(shape);
            ShowShape();
        }

        void Send(PatchEnvelope shape)
        {
            _beforeChange?.Invoke();
            _sending = true;
            try { _synth.SetEnvelope(Shown, shape.ToShape()); }
            finally { _sending = false; }
            _afterChange?.Invoke();
        }

        void OnEdited()
        {
            BreakpointEditorModel m = _editor.Model;
            var shape = new PatchEnvelope(_synth.GetEnvelope(Shown)) { sustain = m.Sustain, loopStart = m.LoopStart, loopEnd = m.LoopEnd };
            shape.points.Clear();
            for (int i = 0; i < m.Count; i++)
            {
                var p = new PatchPoint { time = m.TimeOf(i), level = m.LevelOf(i), curve = m.CurveOf(i) };
                p.timeMacro = m.MacroOf(i, true, out p.timeAmount);
                p.levelMacro = m.MacroOf(i, false, out p.levelAmount);
                shape.points.Add(p);
            }
            Send(shape);
            ShowTexts();
        }

        void OnMacro(bool time)
        {
            int point = _editor.Model.Selected;
            DropdownField choice = time ? _timeMacro : _levelMacro;
            if (point < 0 || choice.index < 0) return;
            float amount = (time ? _timeAmount : _levelAmount).value;
            // Something to hear at once when a macro is first chosen.
            if (choice.index > 0 && _editor.Model.MacroOf(point, time, out _) == 0 && amount == 0f) amount = 0.5f;
            _editor.SetMacroWithoutNotify(point, time, choice.index, choice.index == 0 ? 0f : amount);
            OnEdited();
            ShowPoint();
        }

        // ------------------------------------------------------------------ to the page

        void OnEnvelopeChanged(int envelope)
        {
            if (!_sending && envelope == Shown) ShowShape();
        }

        /// <summary>Shows another envelope, all of it.</summary>
        public void Show(int envelope)
        {
            Shown = Mathf.Clamp(envelope, 0, P.Envelopes - 1);
            if (_editor == null) return;
            var options = new bool[P.Envelopes];
            options[Shown] = true;
            _selector.SetValueWithoutNotify(ToggleButtonGroupState.CreateFromOptions(options));
            _editor.Model.ShowAll();
            _editor.Select(-1);
            ShowShape();
        }

        /// <summary>The editor and what is around it, from the instrument.</summary>
        public void ShowShape()
        {
            if (_editor == null) return;
            var shape = new PatchEnvelope(_synth.GetEnvelope(Shown));
            _editor.SetStructureWithoutNotify(shape.points.Count, shape.sustain, shape.loopStart, shape.loopEnd);
            for (int i = 0; i < shape.points.Count; i++)
            {
                PatchPoint p = shape.points[i];
                _editor.SetPointWithoutNotify(BreakpointField.Time, i, p.time);
                _editor.SetPointWithoutNotify(BreakpointField.Level, i, p.level);
                _editor.SetPointWithoutNotify(BreakpointField.Curve, i, p.curve);
                _editor.SetMacroWithoutNotify(i, true, p.timeMacro, p.timeAmount);
                _editor.SetMacroWithoutNotify(i, false, p.levelMacro, p.levelAmount);
            }
            _editor.beats = shape.beats;
            _beats.SetValueWithoutNotify(shape.beats);
            _again.SetValueWithoutNotify(AgainText(shape.retriggerBeats));
            ShowPoint();
        }

        /// <summary>The macros by the names the patch gives them.</summary>
        public string MacroName(int macro)
        {
            string name = _synth.GetMacroName(macro);
            return string.IsNullOrEmpty(name) ? "Macro " + (macro + 1).ToString(CultureInfo.InvariantCulture) : name;
        }

        /// <summary>What the chosen point follows, or how to choose one.</summary>
        public void ShowPoint()
        {
            if (_editor == null) return;
            int point = _editor.Model.Selected;
            _point.style.visibility = point < 0 ? Visibility.Hidden : Visibility.Visible;
            var names = new List<string> { "Nothing" };
            for (int m = 0; m < P.Macros; m++) names.Add(names.Contains(MacroName(m)) ? MacroName(m) + " (" + (m + 1) + ")" : MacroName(m));
            ShowFollow(_timeMacro, _timeAmount, _timeText, names, point, true);
            ShowFollow(_levelMacro, _levelAmount, _levelText, names, point, false);
            // The first point has no time to follow anything.
            _timeMacro.parent.SetEnabled(point != 0);
            ShowTexts();
        }

        void ShowFollow(DropdownField choice, Slider slider, Label text, List<string> names, int point, bool time)
        {
            float amount = 0f;
            int macro = point >= 0 ? _editor.Model.MacroOf(point, time, out amount) : 0;
            choice.choices = names;
            choice.SetValueWithoutNotify(names[Mathf.Clamp(macro, 0, names.Count - 1)]);
            slider.SetValueWithoutNotify(amount);
            slider.SetEnabled(macro > 0);
            text.text = macro == 0 ? "" : time ? Inv($"× {Mathf.Pow(2f, amount * EnvelopeShape.MacroOctaves):0.##}") : Inv($"{amount:+0.##;-0.##;0}");
        }

        void ShowTexts()
        {
            BreakpointEditorModel m = _editor.Model;
            string unit = _editor.beats ? "beats" : "s";
            string text = Inv($"Envelope {Shown + 1}: {m.Count} points, {m.StartTime(m.Count - 1):0.###} {unit}, sustain {(m.Sustain < 0 ? "none" : (m.Sustain + 1).ToString(CultureInfo.InvariantCulture))}, ") +
                          (m.LoopStart < 0 ? "no loop." : Inv($"loop {m.LoopStart + 1} to {m.LoopEnd + 1}."));
            int p = m.Selected;
            text += p < 0 ? "\nPress a point to see it and what it follows; press twice to add or remove one."
                : Inv($"\nPoint {p + 1}: {m.TimeOf(p):0.###} {unit} after the one before, level {m.LevelOf(p):0.##}.");
            _readout.text = text;
        }
    }
}
