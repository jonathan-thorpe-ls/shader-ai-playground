// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.7, M7), on the controls of ParamControlBinder and BreakpointEditor.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.UI
{
    /// <summary>
    /// What a graph exposes, as controls: it fills <c>#graphGroups</c> with a section for each group
    /// of parameters the graph names, <c>#graphEnvelopes</c> with an editor for each envelope that has a
    /// name, and <c>#graphOutput</c> with the master gain and the tempo, and keeps them in step with a
    /// <see cref="GraphHost"/>. All of it is made again when the graph is another.
    /// <see cref="Poll"/> refreshes the lamps, the scope and the meter. Main thread only.
    /// </summary>
    public sealed class SoundGraphBinding : IDisposable
    {
        public const string GroupsName = "graphGroups", EnvelopesName = "graphEnvelopes", OutputName = "graphOutput", TitleName = "graphTitle", NothingName = "graphNothing";
        public const string EnvelopeUssClassName = "graph-envelope";
        /// <summary>A section of so few parameters that they are kept in one row where there is room.</summary>
        public const string ShortUssClassName = "graph-group--short";
        const int ShortGroup = 8;
        /// <summary>The section of the parameters that name no group.</summary>
        public const string OtherGroup = "Parameters";

        readonly GraphHost _host;
        readonly SynthHostBase _component;
        readonly NoteSynthGeneratorBase _notes;
        readonly Action _beforeChange, _afterChange;
        readonly VisualElement _groups, _envelopes, _output;
        readonly Label _title;
        readonly Scope _scope;
        readonly Meter _meter;
        readonly VoiceLamps _lamps;
        readonly List<BreakpointEditor> _editors = new List<BreakpointEditor>();
        readonly VoiceState[] _voices = new VoiceState[EngineLimits.SlotCount];
        readonly float[] _scopeSamples = new float[2048];
        ParamControlBinder _binder;
        long _peakCursor;
        int _sendingEnvelope = -1;

        /// <summary>The controls were made again, for another graph.</summary>
        public event Action Rebuilt;

        /// <param name="component">The <see cref="GraphSynthGenerator"/> or <see cref="SoundGraphEffect"/> that has the host, for its monitors.</param>
        /// <param name="beforeChange">Called before a control changes something (an Inspector records an undo).</param>
        public SoundGraphBinding(VisualElement root, GraphHost host, SynthHostBase component, Action beforeChange = null, Action afterChange = null)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _component = component;
            _notes = component as NoteSynthGeneratorBase;
            _beforeChange = beforeChange;
            _afterChange = afterChange;
            _groups = root.Q(GroupsName);
            _envelopes = root.Q(EnvelopesName);
            _output = root.Q(OutputName);
            _title = root.Q<Label>(TitleName);
            _scope = root.Q<Scope>("scope");
            _meter = root.Q<Meter>("meter");
            _lamps = root.Q<VoiceLamps>("voices");
            _host.ProgramChanged += Build;
            _host.ParameterChanged += OnParameterChanged;
            _host.EnvelopeChanged += OnEnvelopeChanged;
            Build();
        }

        public void Dispose()
        {
            _host.ProgramChanged -= Build;
            _host.ParameterChanged -= OnParameterChanged;
            _host.EnvelopeChanged -= OnEnvelopeChanged;
            _binder?.Dispose();
        }

        void Build()
        {
            _binder?.Dispose();
            // Another graph, another table of parameters.
            ParamTable table = _host.Table;
            _binder = new ParamControlBinder(p => table[p], _host.Target, (p, v) => _host.Set(p, v),
                _beforeChange != null ? _ => _beforeChange() : (Action<int>)null, _afterChange != null ? _ => _afterChange() : (Action<int>)null);
            if (_title != null) _title.text = _host.Program.name;
            if (_output != null)
            {
                _output.Clear();
                _output.Add(Make(GraphLayout.MasterGainDb, "Gain"));
                _output.Add(Make(GraphLayout.Tempo, "Tempo"));
            }
            if (_groups != null) BuildGroups();
            BuildEnvelopes();
            Rebuilt?.Invoke();
        }

        void BuildGroups()
        {
            _groups.Clear();
            var sections = new Dictionary<string, VisualElement>(StringComparer.Ordinal);
            foreach (SoundParameter p in _host.Program.parameters)
            {
                string group = string.IsNullOrEmpty(p.group) ? OtherGroup : p.group;
                if (!sections.TryGetValue(group, out VisualElement body)) sections[group] = body = Section(_groups, group);
                body.Add(Make(p.cell, p.name));
            }
            foreach (VisualElement body in sections.Values) body.parent.EnableInClassList(ShortUssClassName, body.childCount <= ShortGroup);
            if (sections.Count > 0) return;
            var nothing = new Label("This graph exposes no parameter. A Parameter node with a name puts one here.") { name = NothingName };
            nothing.AddToClassList("graph-panel__nothing");
            _groups.Add(nothing);
        }

        static VisualElement Section(VisualElement parent, string title)
        {
            var section = new VisualElement { name = title };
            section.AddToClassList("synth-section");
            section.AddToClassList("param-section");
            var heading = new Label(title);
            heading.AddToClassList("synth-section__title");
            section.Add(heading);
            var body = new VisualElement();
            body.AddToClassList("param-section__body");
            section.Add(body);
            parent.Add(section);
            return body;
        }

        VisualElement Make(int cell, string label)
        {
            var knob = new Knob { label = label, name = _host.Table[cell].id };
            knob.AddToClassList(ParamControlBinder.ParameterUssClassName);
            _binder.Bind(knob, cell);
            _binder.Show(cell, _host.Target(cell));
            return knob;
        }

        void OnParameterChanged(int cell, float value)
        {
            if (cell < _host.Table.Count && !_binder.IsSending(cell)) _binder.Show(cell, value);
        }

        // ------------------------------------------------------------------ envelopes

        void BuildEnvelopes()
        {
            _editors.Clear();
            _envelopes?.Clear();
            SoundEnvelope[] all = _host.Program.envelopes;
            for (int k = 0; k < all.Length; k++)
            {
                _editors.Add(null);
                if (_envelopes == null || all[k].name.Length == 0) continue;
                int envelope = k;
                VisualElement body = Section(_envelopes, all[k].name);
                body.parent.AddToClassList(EnvelopeUssClassName);
                BreakpointEditor editor = EnvelopeShapes.NewEditor(all[k].name);
                editor.AddToClassList("graph-envelope__editor");
                editor.edited += () => OnEdited(envelope);
                body.Add(editor);
                _editors[k] = editor;
                ShowEnvelope(k);
                editor.ShowAll();
            }
        }

        void OnEdited(int envelope)
        {
            _beforeChange?.Invoke();
            _sendingEnvelope = envelope;
            try { _host.SetEnvelope(envelope, _editors[envelope].Read(_host.Envelope(envelope))); }
            finally { _sendingEnvelope = -1; }
            _afterChange?.Invoke();
        }

        void OnEnvelopeChanged(int envelope)
        {
            if (envelope != _sendingEnvelope) ShowEnvelope(envelope);
        }

        void ShowEnvelope(int envelope)
        {
            _editors[envelope]?.Show(_host.Envelope(envelope));
        }

        // ------------------------------------------------------------------ monitors

        /// <summary>Refreshes the monitors; <paramref name="seconds"/> since the last call. Safe without an instance.</summary>
        public void Poll(float seconds)
        {
            if (_scope != null) _scope.SetSamples(_scopeSamples, _component.ReadScope(_scopeSamples, out _));
            if (_meter != null)
            {
                if (_component.ReadPeaks(ref _peakCursor, out float left, out float right, out long clamped)) _meter.Feed(left, right, clamped, seconds);
                else _meter.Feed(0f, 0f, 0, seconds);
            }
            if (_lamps == null || _notes == null) return;
            int voices = _notes.ReadVoices(_voices);
            for (int v = 0; v < EngineLimits.SlotCount; v++)
            {
                if (v >= voices) _lamps.SetLamp(v, VoiceLampState.Free, 0f);
                else _lamps.SetLamp(v, SubtractiveSynthBinding.LampState(_voices[v].flags), _voices[v].level);
            }
        }
    }
}
