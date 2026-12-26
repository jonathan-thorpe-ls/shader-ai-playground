// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M13).

using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Binds a generated wavetable panel (<see cref="WavetablePanelLayout"/>) to a
    /// <see cref="WavetableSynthGenerator"/> (phase 5 plan §5.11), as
    /// <see cref="SubtractiveSynthBinding"/> binds the subtractive synth's: an element with the
    /// class <see cref="ParamControlBinder.ParameterUssClassName"/> named by a
    /// <see cref="WavetableParam"/> id goes through <see cref="ParamControlBinder"/>; three more
    /// kinds are bound here. A <see cref="WavetableView"/> named by an oscillator's position shows
    /// that oscillator's table and sets its position; a <see cref="BreakpointEditor"/> named
    /// <see cref="WavetablePanelLayout.EnvelopeName"/> stands for its envelope's 28 parameters
    /// (the sustain and loop points stored 1-based, 0 for none); a <see cref="StepEditor"/> named
    /// <see cref="WavetablePanelLayout.PatternName"/> for its modulator's 16 steps, showing as
    /// many as the modulator plays. A table choice lists the names of the generator's
    /// <see cref="WavetableSynthGenerator.tables"/>. The macro knobs and the routes' lists show
    /// the patch's macro names, and a macro that moves nothing is dimmed. A control
    /// that the macros or the wheel move through a route shows how far (<see cref="SharedReach"/>).
    /// A modulator's kind shows its LFO's controls or its sequence's. A change from elsewhere moves
    /// the controls without an echo. <see cref="Poll"/> refreshes the monitors. Main thread only.
    /// </summary>
    public sealed class WavetableBinding : IDisposable
    {
        /// <summary>Samples drawn of each frame of a table.</summary>
        public const int DrawnFrameLength = 128;

        readonly WavetableSynthGenerator _synth;
        readonly ParamControlBinder _binder;
        readonly List<string> _unknown = new List<string>();
        readonly List<Action> _unregister = new List<Action>();
        readonly Dictionary<int, WavetableView> _views = new Dictionary<int, WavetableView>();
        readonly BreakpointEditor[] _envelopes = new BreakpointEditor[WavetableParameters.Envelopes];
        readonly StepEditor[] _patterns = new StepEditor[WavetableParameters.Modulators];
        readonly VisualElement[] _lfoGroups = new VisualElement[WavetableParameters.Modulators];
        readonly VisualElement[] _stepGroups = new VisualElement[WavetableParameters.Modulators];
        readonly Knob[] _macros = new Knob[WavetableParameters.Macros];
        readonly string[] _tableNames;
        /// <summary>What a route's source and scale list: the macros by the patch's names.</summary>
        string[] _sources;
        readonly SharedReach _reach;
        readonly Dictionary<WavetableAsset, float[]> _drawn = new Dictionary<WavetableAsset, float[]>();
        readonly Label _envelopeReadout;
        readonly ToggleButtonGroup _envelopeSelector;

        readonly Scope _scope;
        readonly Meter _meter;
        readonly VoiceLamps _lamps;
        readonly float[] _scopeSamples = new float[2048];
        readonly VoiceState[] _voices = new VoiceState[WavetableSynth.SlotCount];
        long _peakCursor;
        int _shownEnvelope;

        public WavetableSynthGenerator Synth => _synth;

        /// <summary>Parameters with a bound control, in the order found; a parameter bound twice appears twice.</summary>
        public List<WavetableParam> BoundParameters { get; } = new List<WavetableParam>();

        /// <summary>Names of elements marked as bound that name no parameter and no custom control.</summary>
        public IReadOnlyList<string> UnknownNames => _unknown;

        /// <summary>The names a table choice lists: the set's tables, in its order.</summary>
        public IReadOnlyList<string> TableNames => _tableNames;

        /// <summary>
        /// The class of controls bound where a document also holds another instrument's controls
        /// (the touch surface's band, phase 5, M15): pass it as <c>parameterClassName</c>, so the
        /// other instrument's binding, which looks for <see cref="ParamControlBinder.ParameterUssClassName"/>,
        /// leaves them alone.
        /// </summary>
        public const string WavetableParameterUssClassName = "wavetable-param";

        public WavetableBinding(VisualElement root, WavetableSynthGenerator synth,
            Action<WavetableParam> beforeChange = null, Action<WavetableParam> afterChange = null, string parameterClassName = null)
        {
            _synth = synth ?? throw new ArgumentNullException(nameof(synth));
            _tableNames = TableNamesOf(synth.tables);
            _sources = Sources();
            _reach = new SharedReach(WavetableParameters.Count, p => Target((WavetableParam)p), p => _binder.Info(p), ShowReach);
            _binder = new ParamControlBinder(
                p => Info((WavetableParam)p),
                p => _synth.GetParameterTarget((WavetableParam)p),
                (p, v) => _synth.SetParameter((WavetableParam)p, v),
                beforeChange != null ? p => beforeChange((WavetableParam)p) : (Action<int>)null,
                afterChange != null ? p => afterChange((WavetableParam)p) : (Action<int>)null);

            root.Query(className: parameterClassName ?? ParamControlBinder.ParameterUssClassName).ForEach(Bind);
            _envelopeReadout = root.Q<Label>(WavetablePanelLayout.EnvelopeReadoutName);
            _envelopeSelector = root.Q<ToggleButtonGroup>(WavetablePanelLayout.EnvelopeSelectorName);
            if (_envelopeSelector != null)
            {
                EventCallback<ChangeEvent<ToggleButtonGroupState>> onSelect = e =>
                {
                    if (e.target != _envelopeSelector) return;
                    for (int k = 0; k < e.newValue.length; k++)
                        if (e.newValue[k]) _shownEnvelope = k;
                    ShowEnvelopeText(_shownEnvelope);
                };
                _envelopeSelector.RegisterValueChangedCallback(onSelect);
                _unregister.Add(() => _envelopeSelector.UnregisterValueChangedCallback(onSelect));
            }
            for (int m = 0; m < WavetableParameters.Modulators; m++)
            {
                _lfoGroups[m] = root.Q(WavetablePanelLayout.LfoGroupName(m));
                _stepGroups[m] = root.Q(WavetablePanelLayout.StepsGroupName(m));
            }
            _scope = root.Q<Scope>("scope");
            _meter = root.Q<Meter>("meter");
            _lamps = root.Q<VoiceLamps>("voices");
            if (_lamps != null) _lamps.count = WavetableSynth.SlotCount;

            _synth.ParameterChanged += OnParameterChanged;
            _synth.StoredParameterChanged += OnStoredParameterChanged;
            Refresh();
        }

        public void Dispose()
        {
            _synth.ParameterChanged -= OnParameterChanged;
            _synth.StoredParameterChanged -= OnStoredParameterChanged;
            _binder.Dispose();
            foreach (Action a in _unregister) a();
            _unregister.Clear();
        }

        static string[] TableNamesOf(WavetableSet set)
        {
            if (set == null || set.Count == 0) return null;
            int n = Math.Min(set.Count, WavetableParameters.TableSlots);
            var names = new string[n];
            for (int i = 0; i < n; i++)
                names[i] = set.tables[i] != null && !string.IsNullOrEmpty(set.tables[i].tableName)
                    ? set.tables[i].tableName
                    : "Table " + (i + 1).ToString(CultureInfo.InvariantCulture);
            return names;
        }

        static bool IsTable(WavetableParam p, out int osc)
        {
            int offset = p - WavetableParam.Osc1Table;
            osc = offset / WavetableParameters.OscillatorStride;
            return offset >= 0 && offset < WavetableParameters.Oscillators * WavetableParameters.OscillatorStride &&
                   offset % WavetableParameters.OscillatorStride == 0;
        }

        /// <summary>A parameter's description; a table choice lists the set's names, a route's source the patch's macros.</summary>
        ParamInfo Info(WavetableParam p)
        {
            ParamInfo info = WavetableParameters.Info(p);
            if (_tableNames != null && IsTable(p, out _)) info.choices = _tableNames;
            int route = p - WavetableParam.Route1Source;
            if (route >= 0 && route < WavetableParameters.Routes * WavetableParameters.RouteStride && route % WavetableParameters.RouteStride < 2) info.choices = _sources;
            return info;
        }

        void Bind(VisualElement element)
        {
            string id = element.name ?? "";
            switch (element)
            {
                case WavetableView view when WavetableParameters.TryParse(id, out WavetableParam position):
                    BindView(view, position);
                    return;
                case BreakpointEditor editor when EnvelopeOf(id) is int envelope:
                    BindEnvelope(editor, envelope);
                    return;
                case StepEditor steps when PatternOf(id) is int modulator:
                    BindPattern(steps, modulator);
                    return;
            }
            if (!WavetableParameters.TryParse(id, out WavetableParam p) || !_binder.Bind(element, (int)p))
            {
                _unknown.Add(id);
                return;
            }
            BoundParameters.Add(p);
            int macro = p - WavetableParam.Macro1;
            if (macro >= 0 && macro < WavetableParameters.Macros && element is Knob knob) _macros[macro] = knob;
        }

        static int? EnvelopeOf(string id)
        {
            for (int e = 0; e < WavetableParameters.Envelopes; e++)
                if (id == WavetablePanelLayout.EnvelopeName(e)) return e;
            return null;
        }

        static int? PatternOf(string id)
        {
            for (int m = 0; m < WavetableParameters.Modulators; m++)
                if (id == WavetablePanelLayout.PatternName(m)) return m;
            return null;
        }

        void BindView(WavetableView view, WavetableParam position)
        {
            int offset = position - WavetableParam.Osc1Table;
            if (offset < 0 || offset >= WavetableParameters.Oscillators * WavetableParameters.OscillatorStride ||
                offset % WavetableParameters.OscillatorStride != WavetableParam.Osc1Position - WavetableParam.Osc1Table)
            {
                _unknown.Add(view.name);
                return;
            }
            _views[offset / WavetableParameters.OscillatorStride] = view;
            BoundParameters.Add(position);
            Action<float> onChange = v => _binder.Send((int)position, v);
            view.changed += onChange;
            _unregister.Add(() => view.changed -= onChange);
        }

        // An envelope's parameter for a change of its editor, and the value stored.
        static WavetableParam EnvelopeParameter(int envelope, BreakpointChange change)
        {
            WavetableParam first = WavetableParameters.EnvelopeBase(envelope);
            switch (change.field)
            {
                case BreakpointField.Count: return first;
                case BreakpointField.Sustain: return first + 1;
                case BreakpointField.LoopStart: return first + 2;
                case BreakpointField.LoopEnd: return first + 3;
                case BreakpointField.Time: return WavetableParameters.PointTime(envelope, change.point);
                case BreakpointField.Level: return WavetableParameters.PointTime(envelope, change.point) + 1;
                default: return WavetableParameters.PointTime(envelope, change.point) + 2;
            }
        }

        /// <summary>
        /// The newest note's envelope levels on the envelope editors, and the step each of its
        /// modulators plays on the step editors (phase 7, item 31); none without a note.
        /// </summary>
        void ShowLive(int count)
        {
            int newest = -1;
            for (int v = 0; v < count; v++)
                if (_voices[v].voiceId >= 0 && (newest < 0 || _voices[v].startFrame >= _voices[newest].startFrame)) newest = v;
            for (int e = 0; e < _envelopes.Length; e++)
                if (_envelopes[e] != null) _envelopes[e].liveLevel = newest >= 0 ? _voices[newest].envelopes[e] : float.NaN;
            for (int m = 0; m < _patterns.Length; m++)
                if (_patterns[m] != null) _patterns[m].playingStep = newest >= 0 ? _voices[newest].steps[m] : -1;
        }

        static bool IsPointIndex(BreakpointField field) =>
            field == BreakpointField.Sustain || field == BreakpointField.LoopStart || field == BreakpointField.LoopEnd;

        void BindEnvelope(BreakpointEditor editor, int envelope)
        {
            _envelopes[envelope] = editor;
            WavetableParam first = WavetableParameters.EnvelopeBase(envelope);
            for (int p = 0; p < WavetableParameters.EnvelopeStride; p++) BoundParameters.Add(first + p);
            Action<BreakpointChange, float> onChange = (change, value) =>
            {
                WavetableParam p = EnvelopeParameter(envelope, change);
                // The editor counts points from 0 with -1 for none; the parameters from 1 with 0 for none.
                _binder.Send((int)p, IsPointIndex(change.field) ? value + 1f : value);
                ShowEnvelopeText(envelope);
            };
            editor.changed += onChange;
            _unregister.Add(() => editor.changed -= onChange);
        }

        void BindPattern(StepEditor steps, int modulator)
        {
            _patterns[modulator] = steps;
            for (int k = 0; k < StepModulator.MaxSteps; k++) BoundParameters.Add(WavetableParameters.Step(modulator, k));
            Action<int, float> onChange = (step, value) => _binder.Send((int)WavetableParameters.Step(modulator, step), value);
            steps.changed += onChange;
            _unregister.Add(() => steps.changed -= onChange);
        }

        void OnParameterChanged(WavetableParam p, float value)
        {
            if (_binder.IsSending((int)p))
            {
                // The control moved itself; what depends on the value still follows.
                ShowDependents(p, value);
                return;
            }
            Show(p, value);
        }

        /// <summary>Moves every control to the generator's current targets, without change events.</summary>
        public void Refresh()
        {
            for (int p = 0; p < WavetableParameters.Count; p++)
                Show((WavetableParam)p, _synth.GetParameterTarget((WavetableParam)p));
            OnStoredParameterChanged();
            ShowEnvelopeText(_shownEnvelope);
        }

        void Show(WavetableParam p, float value)
        {
            _binder.Show((int)p, value);
            int osc = p - WavetableParam.Osc1Position;
            if (osc >= 0 && osc % WavetableParameters.OscillatorStride == 0 &&
                _views.TryGetValue(osc / WavetableParameters.OscillatorStride, out WavetableView view))
                view.position = value;
            ShowEnvelope(p);
            int m = ModulatorOf(p, out int field);
            if (m >= 0 && _patterns[m] != null && field >= WavetableParameters.ModulatorHeader)
                _patterns[m].SetWithoutNotify(field - WavetableParameters.ModulatorHeader, value);
            ShowDependents(p, value);
        }

        /// <summary>What follows a value besides its own control: a table's drawing, a modulator's kind and step count.</summary>
        void ShowDependents(WavetableParam p, float value)
        {
            if (IsTable(p, out int osc) && _views.TryGetValue(osc, out WavetableView view)) ShowTable(view, (int)Math.Round(value));
            int m = ModulatorOf(p, out int field);
            if (m < 0) return;
            if (field == 0)
            {
                bool steps = (int)Math.Round(value) == (int)ModulatorKind.Steps;
                if (_lfoGroups[m] != null) _lfoGroups[m].style.display = steps ? DisplayStyle.None : DisplayStyle.Flex;
                if (_stepGroups[m] != null) _stepGroups[m].style.display = steps ? DisplayStyle.Flex : DisplayStyle.None;
            }
            else if (field == 6 && _patterns[m] != null) _patterns[m].steps = (int)Math.Round(value);
        }

        static int ModulatorOf(WavetableParam p, out int field)
        {
            int offset = p - WavetableParam.Modulator1Kind;
            field = offset % WavetableParameters.ModulatorStride;
            if (offset < 0 || offset >= WavetableParameters.Modulators * WavetableParameters.ModulatorStride) return -1;
            return offset / WavetableParameters.ModulatorStride;
        }

        void ShowEnvelope(WavetableParam p)
        {
            int offset = p - WavetableParam.Env1Points;
            if (offset < 0 || offset >= WavetableParameters.Envelopes * WavetableParameters.EnvelopeStride) return;
            int envelope = offset / WavetableParameters.EnvelopeStride;
            BreakpointEditor editor = _envelopes[envelope];
            if (editor == null) return;
            int e = offset % WavetableParameters.EnvelopeStride;
            WavetableParam first = WavetableParameters.EnvelopeBase(envelope);
            if (e < WavetableParameters.EnvelopeHeader)
            {
                editor.SetStructureWithoutNotify(
                    (int)Math.Round(Target(first)),
                    (int)Math.Round(Target(first + 1)) - 1,
                    (int)Math.Round(Target(first + 2)) - 1,
                    (int)Math.Round(Target(first + 3)) - 1);
            }
            else
            {
                int point = (e - WavetableParameters.EnvelopeHeader) / 3;
                var field = (BreakpointField)((int)BreakpointField.Time + (e - WavetableParameters.EnvelopeHeader) % 3);
                editor.SetPointWithoutNotify(field, point, Target(p));
            }
            if (envelope == _shownEnvelope) ShowEnvelopeText(envelope);
        }

        float Target(WavetableParam p) => _synth.GetParameterTarget(p);

        void ShowEnvelopeText(int envelope)
        {
            if (_envelopeReadout == null || envelope != _shownEnvelope) return;
            WavetableParam first = WavetableParameters.EnvelopeBase(envelope);
            int count = (int)Math.Round(Target(first));
            int sustain = (int)Math.Round(Target(first + 1));
            int loopStart = (int)Math.Round(Target(first + 2));
            int loopEnd = (int)Math.Round(Target(first + 3));
            string text = string.Format(CultureInfo.InvariantCulture, "Envelope {0}: {1} points, sustain {2}, loop {3}",
                envelope + 1, count, sustain > 0 ? sustain.ToString(CultureInfo.InvariantCulture) : "none",
                loopStart > 0 && loopEnd >= loopStart ? loopStart.ToString(CultureInfo.InvariantCulture) + " to " + loopEnd.ToString(CultureInfo.InvariantCulture) : "none");
            float total = 0f;
            for (int k = 0; k < count; k++) total += Target(WavetableParameters.PointTime(envelope, k));
            text += string.Format(CultureInfo.InvariantCulture, ", {0:0.###} s to the last point", total);
            _envelopeReadout.text = text;
        }

        void OnStoredParameterChanged()
        {
            RefreshMacroNames();
            ShowReach();
        }

        string[] Sources() => MacroNames.Listed(WavetableParameters.Info(WavetableParam.Route1Source).choices, (int)WavetableSource.Macro1, _synth);

        /// <summary>The macros by the patch's names, else "Macro N", on their knobs and in the routes' lists; one that moves nothing is dimmed.</summary>
        public void RefreshMacroNames()
        {
            MacroNames.Show(_macros, _synth, MovingMacros());
            string[] sources = Sources();
            if (MacroNames.Same(sources, _sources)) return;
            _sources = sources;
            for (int r = 0; r < WavetableParameters.Routes; r++)
            {
                _binder.SetChoices((int)WavetableParameters.RouteSource(r), sources);
                _binder.SetChoices((int)WavetableParameters.RouteScale(r), sources);
            }
        }

        /// <summary>The macros that move something, a bit each: the source or the scale of a route with an amount and somewhere to go.</summary>
        int MovingMacros()
        {
            int moving = 0;
            for (int r = 0; r < WavetableParameters.Routes; r++)
            {
                int source = (int)Target(WavetableParameters.RouteSource(r)), scale = (int)Target(WavetableParameters.RouteScale(r));
                if (source == 0 || Target(WavetableParameters.RouteAmount(r)) == 0f || Target(WavetableParameters.RouteDestination(r)) == 0f) continue;
                if (source >= (int)WavetableSource.Macro1) moving |= 1 << source - (int)WavetableSource.Macro1;
                if (scale >= (int)WavetableSource.Macro1) moving |= 1 << scale - (int)WavetableSource.Macro1;
            }
            return moving;
        }

        // ------------------------------------------------------------------ what the macros and the wheel move

        /// <summary>A source's value for every note, with what pulls on it now.</summary>
        float SharedValue(int source) => _synth.GetSoundingValue(source == (int)WavetableSource.ModWheel
            ? (int)WavetableParam.ModWheel : (int)WavetableParam.Macro1 + source - (int)WavetableSource.Macro1);

        /// <summary>Shows on every control where the macros and the wheel take it. A route that a note's own source scales is left out: it is another for each note.</summary>
        void ShowReach()
        {
            _reach.Begin();
            for (int r = 0; r < WavetableParameters.Routes; r++)
            {
                int source = (int)Target(WavetableParameters.RouteSource(r)), scale = (int)Target(WavetableParameters.RouteScale(r));
                float amount = Target(WavetableParameters.RouteAmount(r));
                if (amount == 0f || !WavetableModulation.IsGlobal((WavetableSource)source) || scale != 0 && !WavetableModulation.IsGlobal((WavetableSource)scale)) continue;
                var destination = (WavetableDestination)(int)Target(WavetableParameters.RouteDestination(r));
                if (!WavetableModulation.BaseParameters(destination, out WavetableParam first, out int count, out int stride)) continue;
                float value = SharedValue(source) * (scale == 0 ? 1f : WavetableModulation.AsScale(scale, SharedValue(scale)));
                bool octaves = destination == WavetableDestination.Cutoff || destination == WavetableDestination.Filter1Cutoff || destination == WavetableDestination.Filter2Cutoff ||
                               destination >= WavetableDestination.Modulator1Rate && destination <= WavetableDestination.Modulator4Rate;
                for (int k = 0; k < count; k++)
                    _reach.Add((int)first + k * stride, amount * WavetableModulation.Unit(destination), octaves, value, source == (int)WavetableSource.ModWheel ? 0f : -1f);
            }
            _reach.End();
        }

        void ShowReach(int p, float now, float low, float high)
        {
            if (_binder.TryGetKnob(p, out Knob knob)) knob.SetReach(now, low, high);
            int osc = p - (int)WavetableParam.Osc1Position;
            if (osc >= 0 && osc % WavetableParameters.OscillatorStride == 0 && _views.TryGetValue(osc / WavetableParameters.OscillatorStride, out WavetableView view))
                view.SetReach(now, low, high);
        }

        void ShowTable(WavetableView view, int index)
        {
            WavetableSet set = _synth.tables;
            WavetableAsset asset = set != null && index >= 0 && index < set.Count ? set.tables[index] : null;
            if (asset == null || !asset.IsValid)
            {
                view.SetFrames(null, 0, 0);
                return;
            }
            if (!_drawn.TryGetValue(asset, out float[] samples))
            {
                samples = DrawnSamples(asset);
                _drawn[asset] = samples;
            }
            view.SetFrames(samples, asset.frameCount, DrawnFrameLength);
        }

        /// <summary>A table's frames as drawn: <see cref="DrawnFrameLength"/> samples of each, one frame after the other. Allocates.</summary>
        public static float[] DrawnSamples(WavetableAsset asset)
        {
            var samples = new float[asset.frameCount * DrawnFrameLength];
            var frame = new float[DrawnFrameLength];
            for (int f = 0; f < asset.frameCount; f++)
            {
                asset.CopyFrame(f, frame);
                Array.Copy(frame, 0, samples, f * DrawnFrameLength, DrawnFrameLength);
            }
            return samples;
        }

        /// <summary>Refreshes the monitors from the generator; <paramref name="seconds"/> since the last call. Safe without an instance.</summary>
        public void Poll(float seconds)
        {
            ShowReach();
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
            bool live = Array.Exists(_envelopes, e => e != null) || Array.Exists(_patterns, s => s != null);
            int voices = _lamps != null || live ? _synth.ReadVoices(_voices) : 0;
            if (live) ShowLive(voices);
            if (_lamps != null)
            {
                for (int v = 0; v < WavetableSynth.SlotCount; v++)
                {
                    if (v >= voices)
                    {
                        _lamps.SetLamp(v, VoiceLampState.Free, 0f);
                        continue;
                    }
                    VoiceState s = _voices[v];
                    _lamps.SetLamp(v, SubtractiveSynthBinding.LampState(s.flags), s.level);
                }
            }
        }
    }
}
