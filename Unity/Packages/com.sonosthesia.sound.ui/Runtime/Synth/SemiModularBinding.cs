// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M14), after WavetableBinding and EffectsBinding.

using System;
using System.Collections.Generic;
using System.Text;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;
using L = Sonosthesia.Sound.UI.Synth.SemiModularPanelLayout;
using P = Sonosthesia.Sound.Engine.SemiModularParameters;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Keeps the pages of <see cref="SemiModularPanelLayout"/> in step with a
    /// <see cref="SemiModularSynthGenerator"/> (phase 8, M14): the diagram, the controls of the slot
    /// chosen in it, which are made again when the slot or its module changes, the envelopes
    /// (<see cref="SemiModularEnvelopeBinding"/>), modulators, routes, macros and voice.
    /// <see cref="Poll"/> refreshes the monitors. Main thread only.
    /// </summary>
    public sealed class SemiModularBinding : IDisposable
    {
        public const string OffSlotUssClassName = "patch-slot--off";
        /// <summary>On a route from what belongs to one note to a slot all notes share: it moves nothing.</summary>
        public const string IdleRouteUssClassName = "patch-route--idle";
        /// <summary>A slot whose controls are to be made again: no module's.</summary>
        const ModuleType Stale = (ModuleType)(-1);

        readonly SemiModularSynthGenerator _synth;
        readonly Action _beforeChange, _afterChange;
        readonly ParamControlBinder _binder;
        readonly VisualElement _root, _slot;
        readonly SemiModularDiagram _diagram;
        readonly DropdownField[] _destinations = new DropdownField[P.Routes];
        /// <summary>The destinations the drop-downs offer, by their place.</summary>
        readonly List<int> _offered = new List<int>();
        readonly Knob[] _macros = new Knob[P.Macros];
        /// <summary>What a route's source and scale list: the macros by the patch's names.</summary>
        string[] _sources;
        readonly SharedReach _reach;
        readonly StepEditor[] _patterns = new StepEditor[P.Modulators];
        readonly VisualElement[] _lfoGroups = new VisualElement[P.Modulators], _stepGroups = new VisualElement[P.Modulators];
        readonly Scope _scope;
        readonly Meter _meter;
        readonly VoiceLamps _lamps;
        readonly float[] _scopeSamples = new float[2048];
        readonly VoiceState[] _voices = new VoiceState[EngineLimits.SlotCount];
        long _peakCursor;
        ParamControlBinder _slotBinder;
        Label _slotRoutes;
        ModuleType _shown = Stale;
        bool _choosing;

        /// <summary>The slot whose controls are beside the diagram.</summary>
        public int Chosen { get; private set; }
        public SemiModularEnvelopeBinding Envelopes { get; }

        public SemiModularBinding(VisualElement root, SemiModularSynthGenerator synth, Action beforeChange = null, Action afterChange = null)
        {
            _synth = synth != null ? synth : throw new ArgumentNullException(nameof(synth));
            _root = root;
            _beforeChange = beforeChange;
            _afterChange = afterChange;
            _sources = Sources();
            _reach = new SharedReach(P.Count, _synth.GetParameterTarget, InfoNow, ShowReach);
            _binder = Binder();
            root.Query(className: ParamControlBinder.ParameterUssClassName).ForEach(Bind);
            for (int m = 0; m < P.Modulators; m++) BindModulator(m);
            Envelopes = new SemiModularEnvelopeBinding(root, synth, beforeChange, afterChange);
            _diagram = root.Q<SemiModularDiagram>(L.DiagramName);
            _slot = root.Q(L.SlotName);
            if (_diagram != null) _diagram.chosen += Choose;
            _scope = root.Q<Scope>("scope");
            _meter = root.Q<Meter>("meter");
            _lamps = root.Q<VoiceLamps>("voices");
            if (_lamps != null) _lamps.count = EngineLimits.SlotCount;

            _synth.ParameterChanged += OnParameterChanged;
            _synth.ModuleChanged += OnModuleChanged;
            _synth.StoredParameterChanged += OnStoredParameterChanged;
            for (int p = P.LevelA; p < P.Count; p++) Show(p, _synth.GetParameterTarget(p));
            ShowDestinations();
            ShowMacroNames();
            Choose(0);
        }

        public void Dispose()
        {
            _synth.ParameterChanged -= OnParameterChanged;
            _synth.ModuleChanged -= OnModuleChanged;
            _synth.StoredParameterChanged -= OnStoredParameterChanged;
            if (_diagram != null) _diagram.chosen -= Choose;
            _binder.Dispose();
            _slotBinder?.Dispose();
            Envelopes.Dispose();
        }

        ParamControlBinder Binder() => new ParamControlBinder(Info, _synth.GetParameterTarget, _synth.SetParameter,
            _beforeChange != null ? _ => _beforeChange() : (Action<int>)null, _afterChange != null ? _ => _afterChange() : (Action<int>)null);

        /// <summary>A parameter with the modules of now; a cell that chooses a table or a sample lists the instrument's.</summary>
        ParamInfo Info(int p)
        {
            ParamInfo info = _synth.ParameterTable[p];
            if (p >= P.Route1 && (p - P.Route1) % P.RouteStride < 2) info.choices = _sources;
            int slot = P.SlotOf(p);
            if (slot < 0) return info;
            string[] names = SemiModularPatches.ContentOf(p, _synth.ModuleIn(slot)) switch
            {
                CellContent.Table => Names(_synth.tables != null ? _synth.tables.Count : 0, k => _synth.tables.tables[k] != null ? _synth.tables.tables[k].tableName : null, "Table "),
                CellContent.Sample => Names(_synth.samples != null ? _synth.samples.Count : 0, k => _synth.samples.NameOf(k), "Sample "),
                _ => null,
            };
            if (names != null) info.choices = names;
            return info;
        }

        static string[] Names(int count, Func<int, string> nameOf, string otherwise)
        {
            if (count == 0) return null;
            var names = new string[Math.Min(count, ModuleCatalogue.TableSlots)];
            for (int i = 0; i < names.Length; i++)
            {
                string name = nameOf(i);
                names[i] = string.IsNullOrEmpty(name) ? otherwise + (i + 1) : name;
            }
            return names;
        }

        // ------------------------------------------------------------------ the parameters that no module changes

        void Bind(VisualElement element)
        {
            int p = _synth.Find(element.name);
            if (p < P.LevelA) return;
            if (p >= P.Route1 && (p - P.Route1) % P.RouteStride == 2)
            {
                int route = (p - P.Route1) / P.RouteStride;
                DropdownField choice = _destinations[route] = (DropdownField)element;
                choice.RegisterValueChangedCallback(e =>
                {
                    if (e.target != choice || choice.index < 0 || choice.index >= _offered.Count) return;
                    _beforeChange?.Invoke();
                    _synth.SetParameter(p, _offered[choice.index]);
                    _afterChange?.Invoke();
                });
                return;
            }
            _binder.Bind(element, p);
            int macro = p - P.Macro1;
            if (macro >= 0 && macro < P.Macros) _macros[macro] = element as Knob;
        }

        void BindModulator(int m)
        {
            _lfoGroups[m] = _root.Q(WavetablePanelLayout.LfoGroupName(m));
            _stepGroups[m] = _root.Q(WavetablePanelLayout.StepsGroupName(m));
            StepEditor pattern = _patterns[m] = _root.Q<StepEditor>(WavetablePanelLayout.PatternName(m));
            if (pattern != null) pattern.changed += (step, value) => _binder.Send(P.Modulator(m) + WavetableParameters.ModulatorHeader + step, value);
        }

        void OnParameterChanged(int p, float value)
        {
            int slot = P.SlotOf(p);
            if (slot >= 0)
            {
                if (slot == Chosen && _shown == _synth.ModuleIn(slot) && p != P.Of(slot, P.Type) && _slotBinder != null && !_slotBinder.IsSending(p)) _slotBinder.Show(p, value);
                if (slot == Chosen) ShowOn();
                ShowBox(slot);
                return;
            }
            if (p < P.VelocitySensitivity)
            {
                if ((p - P.LevelA) % P.Channels == Chosen && _slotBinder != null && !_slotBinder.IsSending(p)) _slotBinder.Show(p, value);
                return;
            }
            Show(p, value);
            if (p >= P.Route1 || p >= P.Modulator1 && (p - P.Modulator1) % P.ModulatorStride == 5) ShowRoutes();
        }

        void Show(int p, float value)
        {
            if (p >= P.Route1 && (p - P.Route1) % P.RouteStride == 2)
            {
                ShowDestination((p - P.Route1) / P.RouteStride);
                return;
            }
            if (!_binder.IsSending(p)) _binder.Show(p, value);
            if (p < P.Modulator1 || p >= P.Route1) return;
            int m = (p - P.Modulator1) / P.ModulatorStride, field = (p - P.Modulator1) % P.ModulatorStride;
            if (field == 0)
            {
                bool steps = (int)value == (int)ModulatorKind.Steps;
                if (_lfoGroups[m] != null) _lfoGroups[m].style.display = steps ? DisplayStyle.None : DisplayStyle.Flex;
                if (_stepGroups[m] != null) _stepGroups[m].style.display = steps ? DisplayStyle.Flex : DisplayStyle.None;
            }
            else if (field == 6 && _patterns[m] != null) _patterns[m].steps = (int)Math.Round(value);
            else if (field >= WavetableParameters.ModulatorHeader && _patterns[m] != null) _patterns[m].SetWithoutNotify(field - WavetableParameters.ModulatorHeader, value);
        }

        void OnStoredParameterChanged()
        {
            ShowMacroNames();
            ShowReach();
        }

        string[] Sources() => MacroNames.Listed(_synth.ParameterTable[P.Route1].choices, (int)SemiModularSource.Macro1, _synth);

        /// <summary>The macros by the patch's names wherever they are named; one that moves nothing is dimmed.</summary>
        void ShowMacroNames()
        {
            MacroNames.Show(_macros, _synth, MovingMacros());
            string[] sources = Sources();
            if (MacroNames.Same(sources, _sources)) return;
            _sources = sources;
            for (int r = 0; r < P.Routes; r++)
            {
                _binder.SetChoices(P.Route(r), sources);
                _binder.SetChoices(P.Route(r) + 1, sources);
            }
            Envelopes?.ShowPoint();
            ShowRoutes();
        }

        /// <summary>The macros that move something, a bit each: a working route's source or scale, or what a point of an envelope follows.</summary>
        int MovingMacros()
        {
            int moving = 0;
            for (int r = 0; r < P.Routes; r++)
            {
                int source = (int)_synth.GetParameterTarget(P.Route(r)), scale = (int)_synth.GetParameterTarget(P.Route(r) + 1), destination = (int)_synth.GetParameterTarget(P.Route(r) + 2);
                if (source == 0 || _synth.GetParameterTarget(P.Route(r) + 3) == 0f || !Exists(destination) || !Reaches(source, scale, destination)) continue;
                if (source >= (int)SemiModularSource.Macro1) moving |= 1 << source - (int)SemiModularSource.Macro1;
                if (scale >= (int)SemiModularSource.Macro1) moving |= 1 << scale - (int)SemiModularSource.Macro1;
            }
            for (int e = 0; e < P.Envelopes; e++) moving |= _synth.GetEnvelope(e).MovingMacros;
            return moving;
        }

        // ------------------------------------------------------------------ what the macros and the wheel move

        ParamInfo InfoNow(int p) => _synth.ParameterTable[p];

        /// <summary>A source's value for every note, with what pulls on it now.</summary>
        float SharedValue(int source) => _synth.GetSoundingValue(source == (int)SemiModularSource.ModWheel ? P.ModWheel : P.Macro1 + source - (int)SemiModularSource.Macro1);

        /// <summary>Shows on every knob where the macros and the wheel take it. A route that a note's own source scales is left out: it is another for each note.</summary>
        void ShowReach()
        {
            _reach.Begin();
            for (int r = 0; r < P.Routes; r++)
            {
                int source = (int)_synth.GetParameterTarget(P.Route(r)), scale = (int)_synth.GetParameterTarget(P.Route(r) + 1), destination = (int)_synth.GetParameterTarget(P.Route(r) + 2);
                float amount = _synth.GetParameterTarget(P.Route(r) + 3);
                if (amount == 0f || !P.IsShared(source) || scale != 0 && !P.IsShared(scale) || !Exists(destination)) continue;
                DestinationSpec spec = SpecNow(destination);
                if (spec.parameter < 0) continue;
                float value = SharedValue(source) * (scale == 0 ? 1f : P.AsScale(scale, SharedValue(scale)));
                _reach.Add(spec.parameter, amount * spec.unit, spec.octaves, value, source == (int)SemiModularSource.ModWheel ? 0f : -1f);
            }
            _reach.End();
        }

        void ShowReach(int p, float now, float low, float high)
        {
            if (_binder.TryGetKnob(p, out Knob knob) || _slotBinder != null && _slotBinder.TryGetKnob(p, out knob)) knob.SetReach(now, low, high);
        }

        // ------------------------------------------------------------------ routes

        /// <summary>How a destination moves with the module its slot holds now.</summary>
        DestinationSpec SpecNow(int destination) => P.Destination(destination, P.CellOf(destination, out int slot, out _) ? _synth.ModuleIn(slot) : ModuleType.Off);

        /// <summary>Whether there is something at a destination with the modules of now.</summary>
        bool Exists(int destination) => destination > 0 && SpecNow(destination).unit != 0f &&
            (destination < P.VoiceDestinations || _synth.ModuleIn(P.FirstOutputSlot + (destination - P.VoiceDestinations) / P.PerOutput) != ModuleType.Off);

        /// <summary>Whether a route can reach its destination: all notes share an output slot, so a note's own source does not.</summary>
        bool Reaches(int source, int scale, int destination) => destination < P.VoiceDestinations || IsShared(source) && (scale == 0 || IsShared(scale));

        /// <summary>The destinations that exist with these modules, offered by every route.</summary>
        void ShowDestinations()
        {
            string[] names = _synth.ParameterTable[P.Route1 + 2].choices;
            _offered.Clear();
            var offered = new List<string>();
            for (int d = 0; d < names.Length; d++)
            {
                if (d > 0 && !Exists(d)) continue;
                _offered.Add(d);
                offered.Add(names[d]);
            }
            for (int r = 0; r < P.Routes; r++)
            {
                if (_destinations[r] == null) continue;
                _destinations[r].choices = offered;
                ShowDestination(r);
            }
            ShowRoutes();
        }

        void ShowDestination(int route)
        {
            // One that its slot's module does not have is still named: the route is stored.
            _destinations[route]?.SetValueWithoutNotify(_synth.ParameterTable[P.Route1 + 2].choices[(int)_synth.GetParameterTarget(P.Route(route) + 2)]);
        }

        bool IsShared(int source)
        {
            int m = source - (int)SemiModularSource.Modulator1;
            return P.IsShared(source) || m >= 0 && m < P.Modulators && (int)_synth.GetParameterTarget(P.Modulator(m) + 5) == (int)ModulatorTrigger.Free;
        }

        /// <summary>Every box's line of what moves it, the list beside the diagram, and which routes move nothing.</summary>
        void ShowRoutes()
        {
            for (int r = 0; r < P.Routes; r++)
            {
                if (_destinations[r] == null) continue;
                int source = (int)_synth.GetParameterTarget(P.Route(r)), destination = (int)_synth.GetParameterTarget(P.Route(r) + 2), scale = (int)_synth.GetParameterTarget(P.Route(r) + 1);
                bool idle = source != 0 && !Reaches(source, scale, destination);
                _destinations[r].parent.EnableInClassList(IdleRouteUssClassName, idle);
                _destinations[r].tooltip = idle ? "All notes share an output slot: only the wheel, a macro or a free modulator moves it." : "";
            }
            for (int s = 0; s < P.Slots; s++) ShowBox(s);
            ShowSlotRoutes();
        }

        /// <summary>Whether a route moves something of a slot; of a channel's first, its pitch, level, pan and how it is moved too.</summary>
        static bool Reaches(int destination, int slot)
        {
            if (P.CellOf(destination, out int s, out _)) return s == slot;
            var d = (SemiModularDestination)destination;
            if (slot >= P.Channels) return false;
            return d == SemiModularDestination.PitchA + slot || d == SemiModularDestination.LevelA + slot || d == SemiModularDestination.PanA + slot ||
                   slot > 0 && d == SemiModularDestination.CrossB + slot - 1;
        }

        string SourceName(int source)
        {
            int macro = source - (int)SemiModularSource.Macro1;
            return macro >= 0 && macro < P.Macros ? MacroNames.Of(_synth, macro) : _synth.ParameterTable[P.Route1].choices[source];
        }

        void ShowBox(int slot)
        {
            if (_diagram == null) return;
            ModuleType module = _synth.ModuleIn(slot);
            var movers = new List<string>();
            int from = slot < P.Channels ? (int)_synth.GetParameterTarget(P.Of(slot, P.CrossFrom)) : 0;
            if (slot < P.Channels) _diagram.ShowCross(slot, module != ModuleType.Off && _synth.GetParameterTarget(P.Of(slot, P.CrossAmount)) > 0f ? from : 0);
            for (int r = 0; r < P.Routes; r++)
            {
                int source = (int)_synth.GetParameterTarget(P.Route(r));
                if (source == 0 || _synth.GetParameterTarget(P.Route(r) + 3) == 0f || !Reaches((int)_synth.GetParameterTarget(P.Route(r) + 2), slot)) continue;
                string name = SourceName(source);
                if (!movers.Contains(name)) movers.Add(name);
            }
            bool empty = module == ModuleType.Off;
            _diagram.Show(slot, empty ? "Empty" : SemiModularPatches.ModulesOf(slot)[P.IndexOf(P.KindOf(slot), module)], empty ? "" : string.Join(", ", movers), empty,
                !empty && slot >= P.Channels && _synth.GetParameterTarget(P.Of(slot, P.On)) < 0.5f);
        }

        // ------------------------------------------------------------------ the chosen slot

        /// <summary>Shows a slot's controls beside the diagram.</summary>
        public void Choose(int slot)
        {
            Chosen = slot;
            if (_diagram != null) _diagram.Chosen = slot;
            Build();
        }

        void OnModuleChanged(int slot)
        {
            ShowDestinations();
            if (slot == Chosen && !_choosing && _shown != _synth.ModuleIn(slot)) Build();
        }

        static string PlaceOf(int slot) => P.KindOf(slot) switch
        {
            SlotKind.Source => "The start of channel " + SemiModularPatches.SlotName(slot),
            SlotKind.Insert => "In channel " + SemiModularPatches.SlotName((slot - P.FirstInsert) / P.InsertsPerChannel),
            SlotKind.Note => "After the three channels, in every note",
            _ => "After the notes, once for all of them",
        };

        VisualElement Make(int parameter)
        {
            ParamInfo info = Info(parameter);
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
            _slotBinder.Bind(control, parameter);
            _slotBinder.Show(parameter, _synth.GetParameterTarget(parameter));
            return control;
        }

        static VisualElement Row(VisualElement parent, string ussClass)
        {
            var row = new VisualElement();
            row.AddToClassList(ussClass);
            parent.Add(row);
            return row;
        }

        void Build()
        {
            if (_slot == null) return;
            _slotBinder?.Dispose();
            _slotBinder = Binder();
            _slot.Clear();
            int slot = Chosen;
            ModuleType module = _shown = _synth.ModuleIn(slot);
            ModuleInfo info = ModuleInfo.Of(module);
            bool empty = module == ModuleType.Off, source = slot < P.Channels;

            VisualElement head = Row(_slot, "patch-slot__head");
            var name = new Label(SemiModularPatches.SlotName(slot));
            name.AddToClassList("patch-slot__name");
            head.Add(name);
            var choice = new DropdownField { name = "module", tooltip = "What this slot holds", choices = new List<string>(SemiModularPatches.ModulesOf(slot)) };
            choice.AddToClassList("patch-slot__module");
            choice.SetValueWithoutNotify(choice.choices[P.IndexOf(P.KindOf(slot), module)]);
            choice.RegisterValueChangedCallback(e =>
            {
                if (e.target != choice || choice.index < 0) return;
                _beforeChange?.Invoke();
                // Made again from here and not from the event this raises: the drop-down is still telling of its change.
                _choosing = true;
                try { _synth.SetModule(slot, P.ModuleAt(P.KindOf(slot), choice.index)); }
                finally { _choosing = false; }
                _shown = Stale;
                _afterChange?.Invoke();
                _slot.schedule.Execute(() => { if (_shown == Stale) Build(); });
            });
            head.Add(choice);
            if (!empty && !source) head.Add(Make(P.Of(slot, P.On)));
            var place = new Label(PlaceOf(slot));
            place.AddToClassList("patch-slot__place");
            head.Add(place);

            var summary = new Label(!empty ? info.summary : source ? "Empty: this channel is silent." : "Empty: the sound passes untouched.");
            summary.AddToClassList("patch-slot__summary");
            _slot.Add(summary);
            _slotRoutes = null;
            if (empty) return;
            VisualElement cells = Row(_slot, "patch-slot__cells");
            for (int k = 0; k < info.cells.Count; k++) cells.Add(Make(P.Cell(slot, k)));
            VisualElement rest = Row(_slot, "patch-slot__rest");
            if (source)
            {
                rest.Add(Make(P.LevelA + slot));
                rest.Add(Make(P.PanA + slot));
                rest.Add(Make(P.Of(slot, P.Pitch)));
                if (slot > 0)
                {
                    rest.Add(Make(P.Of(slot, P.CrossFrom)));
                    rest.Add(Make(P.Of(slot, P.CrossAmount)));
                }
            }
            else
            {
                rest.Add(Make(P.Of(slot, P.Mix)));
                rest.Add(Make(P.Of(slot, P.LevelDb)));
            }
            _slotRoutes = new Label { name = "slotRoutes" };
            _slotRoutes.AddToClassList("patch-slot__routes");
            _slot.Add(_slotRoutes);
            ShowSlotRoutes();
            ShowOn();
            ShowReach();
        }

        void ShowOn() => _slot?.EnableInClassList(OffSlotUssClassName,
            Chosen >= P.Channels && _synth.ModuleIn(Chosen) != ModuleType.Off && _synth.GetParameterTarget(P.Of(Chosen, P.On)) < 0.5f);

        /// <summary>What moves the chosen slot, a line for each route.</summary>
        void ShowSlotRoutes()
        {
            if (_slotRoutes == null) return;
            var text = new StringBuilder();
            if (Chosen < P.Channels) text.Append("Envelope ").Append(Chosen + 1).Append(" is the level of this channel.");
            string[] destinations = _synth.ParameterTable[P.Route1 + 2].choices;
            for (int r = 0; r < P.Routes; r++)
            {
                int source = (int)_synth.GetParameterTarget(P.Route(r)), scale = (int)_synth.GetParameterTarget(P.Route(r) + 1), destination = (int)_synth.GetParameterTarget(P.Route(r) + 2);
                float amount = _synth.GetParameterTarget(P.Route(r) + 3);
                if (source == 0 || amount == 0f || !Reaches(destination, Chosen)) continue;
                if (text.Length > 0) text.Append('\n');
                string what = destinations[destination];
                text.Append(SourceName(source)).Append(" moves ").Append(what.Substring(what.IndexOf(' ') + 1)).Append(FormattableString.Invariant($" by {amount * 100f:0} %"));
                if (scale != 0) text.Append(", scaled by ").Append(SourceName(scale));
                text.Append(FormattableString.Invariant($" (route {r + 1})"));
            }
            _slotRoutes.text = text.Length > 0 ? text.ToString() : "No route moves it.";
        }

        // ------------------------------------------------------------------ monitors

        /// <summary>Refreshes the monitors; <paramref name="seconds"/> since the last call. Safe without an instance.</summary>
        public void Poll(float seconds)
        {
            ShowReach();
            if (_scope != null) _scope.SetSamples(_scopeSamples, _synth.ReadScope(_scopeSamples, out _));
            if (_meter != null)
            {
                if (_synth.ReadPeaks(ref _peakCursor, out float left, out float right, out long clamped)) _meter.Feed(left, right, clamped, seconds);
                else _meter.Feed(0f, 0f, 0, seconds);
            }
            int voices = _synth.ReadVoices(_voices), newest = -1;
            for (int v = 0; v < voices; v++)
                if (_voices[v].voiceId >= 0 && (newest < 0 || _voices[v].startFrame >= _voices[newest].startFrame)) newest = v;
            // A note reports the levels of its first four envelopes.
            if (Envelopes.Editor != null) Envelopes.Editor.liveLevel = newest >= 0 && Envelopes.Shown < 4 ? _voices[newest].envelopes[Envelopes.Shown] : float.NaN;
            for (int m = 0; m < P.Modulators; m++)
                if (_patterns[m] != null) _patterns[m].playingStep = newest >= 0 ? _voices[newest].steps[m] : -1;
            if (_lamps == null) return;
            for (int v = 0; v < EngineLimits.SlotCount; v++)
            {
                if (v >= voices) _lamps.SetLamp(v, VoiceLampState.Free, 0f);
                else _lamps.SetLamp(v, SubtractiveSynthBinding.LampState(_voices[v].flags), _voices[v].level);
            }
        }
    }
}
