// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.6 and §5.7, M6 and M7).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Graph.Unity
{
    /// <summary>What a graph's host asks of its component.</summary>
    interface IGraphOwner
    {
        bool Send(SynthEvent e);
        /// <summary>The frame an event sent now is for.</summary>
        long Now { get; }
        /// <summary>The frame of this rendered frame's streams; -1 without an instance.</summary>
        long StreamNow { get; }
        int StreamRate { get; }
        WavetableSet Tables { get; }
        SampleSet Samples { get; }
    }

    /// <summary>
    /// What a component that runs a graph does beside being a component: the program, its values and
    /// envelopes, the patch they come from, and the change to another program while it sounds. A
    /// value's number is its cell: the instrument's own (<see cref="GraphLayout"/>), then the graph's
    /// parameters, which are what a panel shows and a patch stores, then the inputs nothing feeds.
    /// </summary>
    /// <remarks>
    /// The patch holds only what was set; the rest is the graph's own. That is how a value keeps its
    /// place by its name when the graph changes, and follows the graph when it was never touched.
    /// </remarks>
    [NoAutoStaticsCleanup]
    public sealed class GraphHost
    {
        /// <summary>What the instrument of a graph's patches is called, before the name of its file.</summary>
        public const string InstrumentPrefix = "Graph:";
        public const string MasterGainId = "Master.GainDb", TempoId = "Master.Tempo", BendId = "Master.Bend";
        /// <summary>Updates without the audio thread taking a shape, after which the events are taken for lost.</summary>
        const int LostAfterUpdates = 120;
        const float FirstRampSeconds = 0.01f, MaxStreamRampSeconds = 0.05f;

        static SoundProgram _silence, _through;

        readonly Object _owner;
        readonly IGraphOwner _with;
        readonly bool _isEffect;

        SoundProgram _program;
        ParamTable _table;
        float[] _targets;
        EnvelopeShape[] _shapes;
        long[] _streamed;
        GraphInstance _instance;
        int _serial;
        bool _changeWaits, _changeUnsent, _warned;
        readonly HashSet<int> _shapesWaiting = new HashSet<int>();
        readonly List<int> _shapesNow = new List<int>();
        int _waited;

        /// <summary>A value (its cell) was set, to this.</summary>
        public event Action<int, float> ParameterChanged;
        /// <summary>An envelope (its place in <see cref="SoundProgram.envelopes"/>) was given another shape.</summary>
        public event Action<int> EnvelopeChanged;
        /// <summary>Another program: every number and the <see cref="Table"/> are others.</summary>
        public event Action ProgramChanged;

        internal GraphHost(IGraphOwner owner, bool isEffect)
        {
            _with = owner;
            _owner = (Object)owner;
            _isEffect = isEffect;
        }

        // ------------------------------------------------------------------ what is set now

        public SoundProgram Program => _program;
        public ParamTable Table => _table;
        /// <summary>The patch that holds what was set.</summary>
        public SynthPatch Patch { get; private set; }
        public bool IsLoaded => _program != null;
        /// <summary>Whether the graph given is played, and not the silence or the plain passage that stands in for one that cannot be.</summary>
        public bool PlaysTheGraph { get; private set; }
        /// <summary>Why it is not played; null when it is, or when there is no graph.</summary>
        public string Problem { get; private set; }
        public float Target(int cell) => (uint)cell < (uint)_targets.Length ? _targets[cell] : -1f;
        public EnvelopeShape Envelope(int envelope) => _shapes[envelope];
        /// <summary>How many times the program was changed while it sounded, on this instance.</summary>
        public long Swaps => _instance?.Swaps ?? 0;
        public bool IsChanging => _changeWaits || (_instance?.IsChanging ?? false);
        internal GraphInstance Instance => _instance;

        /// <summary>Where the four performance controls go; another object with every program, since other threads read it.</summary>
        sealed class Performance
        {
            public readonly int[] cells = { -1, -1, -1, -1 };
            public readonly ParamInfo[] infos = new ParamInfo[4];
        }

        volatile Performance _performance;

        /// <summary>Whether a control is on this value.</summary>
        internal bool IsPerformance(int cell, out PerformanceControl control)
        {
            int at = Array.IndexOf(_performance.cells, cell);
            control = (PerformanceControl)at;
            return at >= 0;
        }

        /// <summary>
        /// A performance control's value and what it is set to. The bend is the parameter <c>Bend</c>, all
        /// of its range for a full bend, else the instrument's own, in semitones; the wheel is all of
        /// the range of <c>ModWheel</c>; the gain is <c>Gain</c> in decibels, else the master gain; the
        /// brightness is <c>Brightness</c>, else <c>Cutoff</c>. Any thread.
        /// </summary>
        internal bool MapPerformance(PerformanceControl control, float value, float bendRange, out int cell, out float target)
        {
            Performance p = _performance;
            cell = p.cells[(int)control];
            target = 0f;
            if (cell < 0) return false;
            ParamSpec spec = p.infos[(int)control].spec;
            target = control switch
            {
                PerformanceControl.Bend => cell == GraphLayout.Bend ? value * bendRange : value >= 0f ? value * spec.max : -value * spec.min,
                PerformanceControl.ModWheel => spec.min + value * (spec.max - spec.min),
                _ => value
            };
            target = spec.Clamp(target);
            return true;
        }

        internal float GetPerformance(PerformanceControl control, float bendRange)
        {
            int cell = _performance.cells[(int)control];
            if (cell < 0) return 0f;
            ParamSpec spec = _performance.infos[(int)control].spec;
            float v = _targets[cell];
            float Of(float all) => all != 0f ? v / all : 0f;
            return control switch
            {
                PerformanceControl.Bend => cell == GraphLayout.Bend ? Of(bendRange) : v >= 0f ? Of(spec.max) : -Of(spec.min),
                PerformanceControl.ModWheel => spec.max > spec.min ? (v - spec.min) / (spec.max - spec.min) : 0f,
                _ => v
            };
        }

        void FindPerformance()
        {
            var p = new Performance();
            void Give(PerformanceControl control, params string[] ids)
            {
                foreach (string id in ids)
                {
                    if (!_table.TryFind(id, out int c)) continue;
                    if (control == PerformanceControl.GainDb && _table[c].unit != ParamUnit.Decibels) continue;
                    p.cells[(int)control] = c;
                    p.infos[(int)control] = _table[c];
                    return;
                }
            }
            Give(PerformanceControl.Bend, "Bend", BendId);
            Give(PerformanceControl.ModWheel, "ModWheel");
            Give(PerformanceControl.GainDb, "Gain", MasterGainId);
            Give(PerformanceControl.Brightness, "Brightness", "Cutoff");
            _performance = p;
        }

        static SoundProgram Silence => _silence ??= SoundGraphBuilder.Build(Empty(false)).program;
        static SoundProgram Through => _through ??= SoundGraphBuilder.Build(Empty(true)).program;

        static SoundGraphModel Empty(bool effect)
        {
            var g = new SoundGraphModel { name = effect ? "Through" : "Silence" };
            SoundGraphNode output = g.Add("Output"), source = g.Add(effect ? "AudioIn" : "ToAudio");
            return effect ? g.Connect(source["Left"], output["Left"]).Connect(source["Right"], output["Right"]) : g.Connect(source["Out"], output["Left"]);
        }

        /// <summary>The program that stands for a graph here: its own, or nothing when there is none, or none of this kind.</summary>
        SoundProgram Playable(SoundGraphAsset graph)
        {
            SoundProgram p = graph != null ? graph.Program : null;
            string problem = null;
            if (p == null)
            {
                if (graph != null) problem = "has an error and cannot be played:\n" + graph.Messages;
            }
            else if (p.version != SoundProgram.CurrentVersion) problem = "was compiled by another version: import it again";
            else if (_isEffect != (p.kind == SoundGraphKind.Effect))
                problem = _isEffect ? "is no effect: it has no Audio In. A Graph Synth Generator plays it" : "is an effect: a Sound Graph Effect beside a source runs it";
            PlaysTheGraph = p != null && problem == null;
            Problem = problem == null ? null : "The graph \"" + graph.name + "\" " + problem;
            if (PlaysTheGraph)
            {
                _warned = false;
                return p;
            }
            if (problem != null && !_warned) UnityEngine.Debug.LogWarning(_owner.name + ": " + Problem, _owner);
            _warned = problem != null;
            return _isEffect ? Through : Silence;
        }

        /// <summary>Takes a graph and a patch, with nothing sent.</summary>
        internal void Load(SoundGraphAsset graph, SynthPatch patch)
        {
            SoundProgram to = Playable(graph);
            ParamTable tableBefore = _table;
            float[] before = _targets;
            Patch = patch;
            _program = to;
            _table = new ParamTable(GraphLayout.ReservedCells + to.parameters.Length, Describe);
            _targets = new float[to.cells.Length];
            _streamed = new long[to.cells.Length];
            for (int c = 0; c < _targets.Length; c++)
            {
                _streamed[c] = -1;
                _targets[c] = to.cells[c].value;
            }
            foreach (PatchEntry e in patch.entries)
                if (_table.TryFind(e.id, out int cell) && _table[cell].persist && math.isfinite(e.value)) _targets[cell] = _table[cell].spec.Clamp(e.value);
            // What no patch stores (the bend, the wheel) stays where it is.
            for (int c = 0; before != null && c < tableBefore.Count; c++)
                if (!tableBefore[c].persist && _table.TryFind(tableBefore[c].id, out int cell)) _targets[cell] = _table[cell].spec.Clamp(before[c]);
            _shapes = new EnvelopeShape[to.envelopes.Length];
            for (int k = 0; k < _shapes.Length; k++)
            {
                string name = to.envelopes[k].name;
                if (!(name.Length > 0 && patch.TryGetText(name, out string text) && EnvelopeText.TryParse(text, out _shapes[k], out _))) EnvelopeText.TryParse(to.envelopes[k].text, out _shapes[k], out _);
            }
            _shapesWaiting.Clear();
            FindPerformance();
        }

        ParamInfo Describe(int cell)
        {
            ParamSpec spec = _program.cells[cell].Spec;
            switch (cell)
            {
                case GraphLayout.MasterGainDb: return new ParamInfo { id = MasterGainId, label = "Master Gain", group = ParamGroup.Output, unit = ParamUnit.Decibels, persist = true, spec = spec };
                case GraphLayout.Tempo: return new ParamInfo { id = TempoId, label = "Tempo", group = ParamGroup.Performance, persist = !_isEffect, spec = spec };
                case GraphLayout.Bend: return new ParamInfo { id = BendId, label = "Bend", group = ParamGroup.Performance, unit = ParamUnit.Semitones, spec = spec };
            }
            SoundParameter p = _program.parameters[cell - GraphLayout.ReservedCells];
            return new ParamInfo { id = p.name, label = p.name, group = ParamGroup.Macros, unit = p.unit, taper = p.taper, persist = p.name != "Bend" && p.name != "ModWheel", spec = spec };
        }

        // ------------------------------------------------------------------ an instance, and another program

        GraphSetting Setting()
        {
            WavetableSet tables = _with.Tables;
            SampleSet samples = _with.Samples;
            var s = new GraphSetting { program = _program, values = (float[])_targets.Clone(), shapes = (EnvelopeShape[])_shapes.Clone(), tables = tables, samples = samples, serial = ++_serial };
            foreach (string name in _program.tables) Missing(name, tables == null || tables.Find(name) == null, "wavetables");
            foreach (string name in _program.samples) Missing(name, samples == null || samples.IndexOf(name) < 0, "samples");
            return s;
        }

        void Missing(string name, bool missing, string kind)
        {
            if (!missing || name.Length == 0) return;
            UnityEngine.Debug.LogWarning($"{_owner.name}: the graph \"{_program.name}\" names \"{name}\", which the {kind} given here do not hold; the first is used.", _owner);
        }

        internal GraphInstance Begin(uint seed, bool poison)
        {
            _changeWaits = _changeUnsent = false;
            _shapesWaiting.Clear();
            for (int c = 0; c < _streamed.Length; c++) _streamed[c] = -1;
            return _instance = new GraphInstance(Setting(), seed, poison);
        }

        /// <summary>
        /// Plays another graph, or the same one changed, from the next block or once the change under way
        /// is over. Where only numbers changed, the engine that plays is sent them, and nothing is exchanged.
        /// </summary>
        internal void ChangeTo(SoundGraphAsset graph, SynthPatch patch)
        {
            SoundProgram from = _program;
            float[] before = _targets;
            EnvelopeShape[] shapesBefore = _shapes;
            string problem = Problem;
            var waiting = new List<int>(_shapesWaiting);
            Load(graph, patch);
            bool plays = _instance != null && !_instance.IsDisposed, same = _program.SameShape(from);
            if (!same || plays && _changeWaits)
            {
                _changeWaits = plays;
                ProgramChanged?.Invoke();
                return;
            }
            long frame = plays ? _with.Now : -1;
            bool rebuild = _program.name != from.name || Problem != problem;
            for (int c = 0; c < _targets.Length; c++)
            {
                if (plays && _targets[c] != before[c]) _with.Send(Event(SynthEventKind.SetParameter, c, _targets[c], frame));
                // A panel's controls know what they go back to.
                rebuild |= c < _table.Count && _program.cells[c].value != from.cells[c].value;
            }
            for (int k = 0; k < _shapes.Length; k++)
                if (plays && (waiting.Contains(k) || !Same(shapesBefore[k], _shapes[k]))) SendShape(k);
            if (rebuild)
            {
                ProgramChanged?.Invoke();
                return;
            }
            for (int k = 0; k < _shapes.Length; k++)
                if (!Same(shapesBefore[k], _shapes[k])) EnvelopeChanged?.Invoke(k);
        }

        // ------------------------------------------------------------------ for a window that shows them

        /// <summary>Whether the engine notes how loud each operation is, which costs a little. False when there is no engine. An engine that takes over is asked again.</summary>
        internal unsafe bool Watch(bool on)
        {
            GraphBank bank = Playing;
            if (bank == null) return false;
            bank.engine->Watch(on);
            return true;
        }

        /// <summary>The slot whose values <see cref="TryRead"/> gives: the newest note's; -1 for none.</summary>
        internal unsafe int NewestNote()
        {
            GraphBank bank = Playing;
            return bank != null ? bank.engine->NewestVoice() : -1;
        }

        internal unsafe bool TryRead(GraphReading reading, int note, out float value)
        {
            value = 0f;
            GraphBank bank = Playing;
            return bank != null && bank.engine->TryRead(reading, note, out value);
        }

        GraphBank Playing => _instance != null && !_instance.IsDisposed ? _instance.Bank : null;

        /// <summary>Once a frame: the change that waits, the engine that is done, the shapes that found no place.</summary>
        internal void Update()
        {
            if (_instance == null) return;
            if (_instance.IsDisposed)
            {
                _instance = null;
                return;
            }
            if (_changeUnsent) _changeUnsent = !_with.Send(GraphPlayer.Change);
            _instance.Collect();
            if (_changeWaits && !_instance.IsChanging)
            {
                _instance.TryChange(Setting());
                _changeWaits = false;
                _shapesWaiting.Clear();
                _changeUnsent = !_with.Send(GraphPlayer.Change);
            }
            if (_shapesWaiting.Count > 0) SendWaiting();
        }

        // ------------------------------------------------------------------ values

        internal float Store(int cell, float value)
        {
            float v = math.isfinite(value) ? _program.cells[cell].Spec.Clamp(value) : _targets[cell];
            _targets[cell] = v;
            if (cell < _table.Count && _table[cell].persist) Patch.SetEntry(_table[cell].id, v);
            return v;
        }

        internal void Raise(int cell, float value) => ParameterChanged?.Invoke(cell, value);

        internal bool Persists(int cell) => cell < _table.Count && _table[cell].persist;

        SynthEvent Event(SynthEventKind kind, int cell, float value, long frame, float ramp = 0f) =>
            new SynthEvent { time = frame, kind = kind, parameter = cell, value0 = value, value1 = ramp, voiceId = _serial };

        /// <summary>Sets a value by its cell, clamped, at an engine frame, or now for a negative one. It moves there over its smoothing time.</summary>
        public bool Set(int cell, float value, long frame = -1)
        {
            if ((uint)cell >= (uint)_targets.Length) return false;
            float v = Store(cell, value);
            // While another program waits, what is set is what it starts with.
            if (_instance != null && !_changeWaits) _with.Send(Event(SynthEventKind.SetParameter, cell, v, frame < 0 ? _with.Now : frame));
            Raise(cell, v);
            return true;
        }

        /// <summary>For a value set every rendered frame: it ramps over the time since its last stream.</summary>
        public bool Stream(int cell, float value)
        {
            if ((uint)cell >= (uint)_targets.Length) return false;
            long frame = _with.StreamNow;
            if (frame < 0 || _instance == null || _changeWaits) return Set(cell, value);
            float v = Store(cell, value);
            int rate = _with.StreamRate > 0 ? _with.StreamRate : 48000;
            float ramp = _streamed[cell] < 0 ? FirstRampSeconds * rate : math.clamp(frame - _streamed[cell], EngineLimits.ControlBlockFrames, (long)(MaxStreamRampSeconds * rate));
            _streamed[cell] = frame;
            _with.Send(Event(SynthEventKind.RampParameter, cell, v, frame, (int)ramp));
            Raise(cell, v);
            return true;
        }

        /// <summary>The cell of a parameter by its name, of the instrument's own by its id, or of an input nothing feeds as <c>node.port</c>; -1 for none.</summary>
        public int Find(string id)
        {
            if (_table.TryFind(id, out int cell)) return cell;
            return string.IsNullOrEmpty(id) ? -1 : Array.FindIndex(_program.cells, c => c.input == id);
        }

        // ------------------------------------------------------------------ envelopes

        public int FindEnvelope(string name) => string.IsNullOrEmpty(name) ? -1 : Array.FindIndex(_program.envelopes, e => e.name == name);

        /// <summary>Gives an envelope another shape. Notes that sound follow it from where they are.</summary>
        public void SetEnvelope(int envelope, EnvelopeShape shape)
        {
            if ((uint)envelope >= (uint)_shapes.Length) throw new ArgumentOutOfRangeException(nameof(envelope));
            shape.Clamp();
            string text = EnvelopeText.Write(shape);
            // As it will come back from the patch.
            if (!EnvelopeText.TryParse(text, out _shapes[envelope], out string problem)) throw new ArgumentException("this is not an envelope: " + problem, nameof(shape));
            string name = _program.envelopes[envelope].name;
            if (name.Length > 0) Patch.SetText(name, text);
            if (_instance != null && !_changeWaits) SendShape(envelope);
            EnvelopeChanged?.Invoke(envelope);
        }

        void SendShape(int envelope)
        {
            int cell = _instance?.Bank?.Write(_shapes[envelope]) ?? -1;
            if (cell < 0)
            {
                _shapesWaiting.Add(envelope);
                return;
            }
            _shapesWaiting.Remove(envelope);
            _with.Send(Event(SynthEventKind.EnvelopeShape, envelope, cell, _with.Now));
        }

        void SendWaiting()
        {
            int before = _shapesWaiting.Count;
            _shapesNow.Clear();
            _shapesNow.AddRange(_shapesWaiting);
            foreach (int k in _shapesNow) SendShape(k);
            _waited = _shapesWaiting.Count == before ? _waited + 1 : 0;
            if (_waited < LostAfterUpdates) return;
            _instance.Bank?.GiveUpWaiting();
            _waited = 0;
        }

        // ------------------------------------------------------------------ patches

        /// <summary>Takes a patch of the same graph while it sounds: every value it has, the graph's own for the others.</summary>
        internal void Apply(SynthPatch patch)
        {
            float[] before = _targets;
            EnvelopeShape[] shapesBefore = _shapes;
            Patch = patch;
            _targets = (float[])before.Clone();
            for (int c = 0; c < _table.Count; c++)
            {
                if (!_table[c].persist) continue;
                _targets[c] = _program.cells[c].value;
            }
            foreach (PatchEntry e in patch.entries)
                if (_table.TryFind(e.id, out int cell) && _table[cell].persist && math.isfinite(e.value)) _targets[cell] = _table[cell].spec.Clamp(e.value);
            _shapes = (EnvelopeShape[])shapesBefore.Clone();
            for (int k = 0; k < _shapes.Length; k++)
            {
                string name = _program.envelopes[k].name;
                if (name.Length == 0) continue;
                if (!(patch.TryGetText(name, out string text) && EnvelopeText.TryParse(text, out _shapes[k], out _))) EnvelopeText.TryParse(_program.envelopes[k].text, out _shapes[k], out _);
            }
            bool live = _instance != null && !_changeWaits;
            long frame = live ? _with.Now : -1;
            for (int c = 0; c < _table.Count; c++)
            {
                if (live && _targets[c] != before[c]) _with.Send(Event(SynthEventKind.SetParameter, c, _targets[c], frame));
                Raise(c, _targets[c]);
            }
            for (int k = 0; k < _shapes.Length; k++)
            {
                if (live && !Same(shapesBefore[k], _shapes[k])) SendShape(k);
                EnvelopeChanged?.Invoke(k);
            }
        }

        static unsafe bool Same(EnvelopeShape a, EnvelopeShape b) => global::Unity.Collections.LowLevel.Unsafe.UnsafeUtility.MemCmp(&a, &b, sizeof(EnvelopeShape)) == 0;

        /// <summary>Whether a patch would leave everything as it is.</summary>
        internal bool Holds(SynthPatch patch)
        {
            for (int c = 0; c < _table.Count; c++)
            {
                if (!_table[c].persist) continue;
                int at = patch.entries.FindIndex(e => e.id == _table[c].id);
                if (_targets[c] != (at >= 0 ? _table[c].spec.Clamp(patch.entries[at].value) : _program.cells[c].value)) return false;
            }
            for (int k = 0; k < _shapes.Length; k++)
            {
                string name = _program.envelopes[k].name;
                if (name.Length == 0) continue;
                if (!(patch.TryGetText(name, out string text) && EnvelopeText.TryParse(text, out EnvelopeShape shape, out _))) EnvelopeText.TryParse(_program.envelopes[k].text, out shape, out _);
                if (!Same(shape, _shapes[k])) return false;
            }
            return true;
        }

        /// <summary>Everything a patch can hold, as it is set now.</summary>
        internal SynthPatch Capture(string name)
        {
            var patch = new SynthPatch { name = name, instrument = Patch.instrument };
            if (Patch.tags != null) patch.tags.AddRange(Patch.tags);
            for (int c = 0; c < _table.Count; c++) if (_table[c].persist) patch.SetEntry(_table[c].id, _targets[c]);
            for (int k = 0; k < _shapes.Length; k++) if (_program.envelopes[k].name.Length > 0) patch.SetText(_program.envelopes[k].name, EnvelopeText.Write(_shapes[k]));
            return patch;
        }

        /// <summary>The instrument's name in the patches of a graph.</summary>
        internal static string InstrumentOf(SoundGraphAsset graph) => InstrumentPrefix + (graph != null ? graph.name : "");

        /// <summary>A patch to start with: the one given when it is of this graph or of none yet, else an empty one.</summary>
        internal static SynthPatch PatchFor(SoundGraphAsset graph, SynthPatch patch)
        {
            string instrument = InstrumentOf(graph);
            if (patch == null || patch.instrument != instrument && (patch.entries.Count > 0 || patch.texts.Count > 0)) return new SynthPatch { instrument = instrument };
            patch.instrument = instrument;
            return patch;
        }

        internal bool Accepts(SynthPatch patch, SoundGraphAsset graph)
        {
            if (patch == null) return false;
            if (patch.instrument == InstrumentOf(graph)) return true;
            UnityEngine.Debug.LogWarning($"{_owner.name}: \"{patch.name}\" is a patch for \"{patch.instrument}\", not for \"{InstrumentOf(graph)}\"; it was not applied.", _owner);
            return false;
        }

        // ------------------------------------------------------------------ one note's own values

        /// <summary>The destination that moves a parameter for one note; 0 when it is not per note, or there is none of that name.</summary>
        public int FindDestination(string parameter)
        {
            int at = _program.FindParameter(parameter);
            return at < 0 ? 0 : _program.parameters[at].destination;
        }

        internal DestinationSpec Destination(int destination)
        {
            if (destination > 0 && destination < GraphLayout.ReservedDestinations) return GraphEngine.ReservedDestination(destination);
            foreach (SoundParameter p in _program.parameters)
                if (p.PerNote && p.destination == destination) return GraphEngine.DestinationOf(p);
            return default;
        }
    }
}
