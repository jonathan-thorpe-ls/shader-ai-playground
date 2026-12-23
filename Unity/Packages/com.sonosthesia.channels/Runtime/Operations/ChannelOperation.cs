using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// A component that reads channels and writes other channels of the same hub, run by that hub
    /// inside its step (Design §9). It names its channels; it holds no serialized reference. It
    /// resolves the names from its own transform, and runs on the hub that declares them: an
    /// operation after every channel it reads has stepped, the channels it writes after it.
    /// <para>
    /// A channel is written by one operation or by any number of sources, never both (D2): the
    /// hub reports a channel an operation writes and a source also asks a writer for, on itself and
    /// on the operation. Disabled, an operation ends every stream it began with
    /// <see cref="StreamEndReason.SourceLost"/>.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [NoAutoStaticsCleanup]
    public abstract class ChannelOperation : MonoBehaviour
    {
        // Operations register in OnEnable and leave in OnDisable, as hubs do.
        private static readonly List<ChannelOperation> s_enabled = new();

        /// <summary>The enabled operations, in the order they were enabled.</summary>
        internal static List<ChannelOperation> Enabled => s_enabled;

        private readonly List<string> _inputNames = new();
        private readonly List<string> _outputNames = new();
        private ChannelBinding[] _inputBindings = Array.Empty<ChannelBinding>();
        private ChannelBinding[] _outputBindings = Array.Empty<ChannelBinding>();
        private ControlChannel[] _inputs = Array.Empty<ControlChannel>();
        private ControlChannel[] _outputs = Array.Empty<ControlChannel>();
        private ChannelWriter[] _writers = Array.Empty<ChannelWriter>();
        private readonly List<string> _resolveProblems = new();
        private readonly List<string> _configProblems = new();
        private readonly List<string> _problems = new();
        [NonSerialized] private int _version = int.MinValue;
        [NonSerialized] private bool _configDirty = true;
        [NonSerialized] private bool _bound;

        /// <summary>Problems the hub found in its order: a cycle, a second writer (set by the hub).</summary>
        internal readonly List<string> OrderProblems = new();

        /// <summary>The hub that declares this operation's channels and runs it; null while they do not resolve to one hub.</summary>
        public ControlChannelHub Hub { get; private set; }

        /// <summary>True while every channel resolved on one hub and the operation follows them.</summary>
        public bool IsBound => _bound;

        /// <summary>True when the hub broke a cycle at this operation: it reads its inputs as they were in the last frame.</summary>
        public bool ClosesCycle { get; internal set; }

        /// <summary>False when the hub does not run this operation (a channel it writes has another operation writing it).</summary>
        public bool Runs { get; internal set; } = true;

        public int InputCount => _inputs.Length;
        public int OutputCount => _outputs.Length;
        public ControlChannel GetInput(int index) => _inputs[index];
        public ControlChannel GetOutput(int index) => _outputs[index];

        /// <summary>The names this operation reads and writes, as set.</summary>
        public IReadOnlyList<string> InputNames
        {
            get
            {
                CollectNames();
                return _inputNames;
            }
        }

        public IReadOnlyList<string> OutputNames
        {
            get
            {
                CollectNames();
                return _outputNames;
            }
        }

        protected ChannelWriter Writer(int output) => _writers[output];

        /// <summary>Names that do not resolve, channels on different hubs, settings that do not fit the schemas, a cycle, a second writer.</summary>
        public IReadOnlyList<string> Problems
        {
            get
            {
                Refresh();
                _problems.Clear();
                _problems.AddRange(_resolveProblems);
                _problems.AddRange(_configProblems);
                _problems.AddRange(OrderProblems);
                return _problems;
            }
        }

        /// <summary>The input and output channel names. Called at setup only.</summary>
        protected abstract void DeclareChannels(List<string> inputs, List<string> outputs);

        /// <summary>
        /// Resolves the settings against the channels' schemas (field names to handles). Called
        /// when the operation binds and when its settings change; may allocate. Problems go in
        /// <paramref name="problems"/>.
        /// </summary>
        protected virtual void OnConfigure(List<string> problems) { }

        /// <summary>The channels are bound: start following them (listeners, streams in flight).</summary>
        protected virtual void OnBind() { }

        /// <summary>The channels are about to be let go: stop following them. The base then ends the streams this operation began.</summary>
        protected virtual void OnUnbind() { }

        /// <summary>Once per step, at the operation's place in the hub's order.</summary>
        protected virtual void OnRun(double time) { }

        /// <summary>Call when a setting changed in code; the operation configures again before its next run.</summary>
        public void MarkChanged()
        {
            _configDirty = true;
            ControlChannelHub.NotifyOperationsChanged();
        }

        // ---------------------------------------------------------------- resolution

        private void CollectNames()
        {
            _inputNames.Clear();
            _outputNames.Clear();
            DeclareChannels(_inputNames, _outputNames);
        }

        /// <summary>
        /// Resolves the names again if a hub or a setting changed, binds or rebinds, and
        /// configures. One integer comparison when nothing changed. The hub calls it before it
        /// orders its operations; tests may call it.
        /// </summary>
        public void Refresh()
        {
            if (_version == ControlChannelHub.Version && !_configDirty)
                return;
            _version = ControlChannelHub.Version;
            if (!isActiveAndEnabled)
            {
                if (_bound) Unbind();
                return;
            }

            CollectNames();
            bool changed = false;
            if (_inputBindings.Length != _inputNames.Count || _outputBindings.Length != _outputNames.Count)
            {
                if (_bound) Unbind();
                _inputBindings = MakeBindings(_inputNames.Count);
                _outputBindings = MakeBindings(_outputNames.Count);
                changed = true;
            }
            for (int i = 0; i < _inputBindings.Length; i++)
                changed |= _inputBindings[i].Refresh(this, _inputNames[i]);
            for (int i = 0; i < _outputBindings.Length; i++)
                changed |= _outputBindings[i].Refresh(this, _outputNames[i]);

            _resolveProblems.Clear();
            ControlChannelHub hub = ResolveHub(_resolveProblems);
            if (changed || hub != Hub || (hub == null && _bound) || (hub != null && !_bound))
            {
                if (_bound) Unbind();
                if (hub != Hub)
                    OrderProblems.Clear();
                Hub = hub;
                if (hub != null)
                {
                    Bind();
                    return;
                }
            }
            if (_configDirty && _bound)
                Configure();
            _configDirty = false;
        }

        private static ChannelBinding[] MakeBindings(int count)
        {
            ChannelBinding[] bindings = new ChannelBinding[count];
            for (int i = 0; i < count; i++)
                bindings[i] = new ChannelBinding();
            return bindings;
        }

        private ControlChannelHub ResolveHub(List<string> problems)
        {
            if (_outputBindings.Length == 0)
                problems.Add("No output channel.");
            ControlChannelHub hub = null;
            bool ok = _outputBindings.Length > 0;
            void Check(ChannelBinding binding)
            {
                if (binding.Channel == null)
                {
                    ok = false;
                    if (binding.Problem != null) problems.Add(binding.Problem);
                    return;
                }
                if (hub == null)
                {
                    hub = binding.Hub;
                }
                else if (binding.Hub != hub)
                {
                    ok = false;
                    problems.Add($"Channel '{binding.Channel.Name}' is declared by '{binding.Hub.name}', and this " +
                                 $"operation's other channels by '{hub.name}': an operation's channels are declared on one hub.");
                }
            }
            foreach (ChannelBinding binding in _outputBindings) Check(binding);
            foreach (ChannelBinding binding in _inputBindings) Check(binding);
            for (int i = 0; i < _outputNames.Count; i++)
            {
                for (int j = 0; j < _inputNames.Count; j++)
                {
                    if (!string.Equals(_outputNames[i]?.Trim(), _inputNames[j]?.Trim(), StringComparison.Ordinal)) continue;
                    ok = false;
                    problems.Add($"Channel '{_outputNames[i]}' is both an input and an output of this operation.");
                }
                for (int j = 0; j < i; j++)
                {
                    if (!string.Equals(_outputNames[i]?.Trim(), _outputNames[j]?.Trim(), StringComparison.Ordinal)) continue;
                    ok = false;
                    problems.Add($"Channel '{_outputNames[i]}' is named twice as an output.");
                }
            }
            for (int i = 0; i < _inputNames.Count; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    if (!string.Equals(_inputNames[i]?.Trim(), _inputNames[j]?.Trim(), StringComparison.Ordinal)) continue;
                    ok = false;
                    problems.Add($"Channel '{_inputNames[i]}' is named twice as an input.");
                }
            }
            return ok ? hub : null;
        }

        private void Bind()
        {
            _inputs = new ControlChannel[_inputBindings.Length];
            for (int i = 0; i < _inputs.Length; i++)
                _inputs[i] = _inputBindings[i].Channel;
            _outputs = new ControlChannel[_outputBindings.Length];
            _writers = new ChannelWriter[_outputBindings.Length];
            for (int i = 0; i < _outputs.Length; i++)
            {
                _outputs[i] = _outputBindings[i].Channel;
                _writers[i] = _outputs[i].CreateWriter(this);
            }
            _bound = true;
            Configure();
            _configDirty = false;
            OnBind();
        }

        private void Configure()
        {
            _configProblems.Clear();
            OnConfigure(_configProblems);
        }

        private void Unbind()
        {
            if (!_bound) return;
            try
            {
                OnUnbind();
            }
            finally
            {
                foreach (ChannelWriter writer in _writers)
                    writer.Release(StreamEndReason.SourceLost);
                _bound = false;
                _inputs = Array.Empty<ControlChannel>();
                _outputs = Array.Empty<ControlChannel>();
                _writers = Array.Empty<ChannelWriter>();
                _configProblems.Clear();
            }
        }

        /// <summary>Called by the hub at the operation's place in the step.</summary>
        internal void RunInStep(double time)
        {
            if (_bound && Runs)
                OnRun(time);
        }

        // ---------------------------------------------------------------- Unity

        protected virtual void OnEnable()
        {
            if (!s_enabled.Contains(this))
                s_enabled.Add(this);
            _configDirty = true;
            _version = int.MinValue;
            ControlChannelHub.NotifyOperationsChanged();
            Refresh();
        }

        protected virtual void OnDisable()
        {
            s_enabled.Remove(this);
            Unbind();
            Hub = null;
            foreach (ChannelBinding binding in _inputBindings) binding.Clear();
            foreach (ChannelBinding binding in _outputBindings) binding.Clear();
            _version = int.MinValue;
            OrderProblems.Clear();
            ControlChannelHub.NotifyOperationsChanged();
        }

        protected virtual void OnValidate()
        {
            _configDirty = true;
            ControlChannelHub.NotifyOperationsChanged();
        }

        public override string ToString() => $"{name} ({GetType().Name})";
    }
}
