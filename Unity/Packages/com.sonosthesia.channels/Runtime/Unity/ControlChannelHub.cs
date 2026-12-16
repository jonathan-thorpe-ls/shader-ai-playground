using System;
using System.Collections.Generic;
using System.Text;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// Declares the channels of a part of the hierarchy and resolves their names (Design §8). Its
    /// channels are made from its rows when it is enabled or first asked for one, whichever comes
    /// first, so the order in which objects are enabled does not change what a lookup finds. It
    /// steps them once per frame in <c>LateUpdate</c> at execution order 900, or earlier if a
    /// reader asks (<see cref="EnsureStepped"/>). In Edit Mode its channels exist and resolve, and
    /// nothing steps.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(ExecutionOrder)]
    [AddComponentMenu("Sonosthesia/Channels/Control Channel Hub")]
    [NoAutoStaticsCleanup]
    public sealed class ControlChannelHub : MonoBehaviour, IChannelClock
    {
        public const int ExecutionOrder = 900;

        [SerializeField] private List<ChannelDeclaration> channels = new();

        [Tooltip("Game time, unscaled time, or a time set by hand (tests).")]
        [SerializeField] private ChannelClockMode clock = ChannelClockMode.Game;

        [Tooltip("Resolves the names that no hub above a component declares, for the components of this scene. At most one per scene.")]
        [SerializeField] private bool sceneDefault;

        // Hubs register in OnEnable and leave in OnDisable, so the list stays right without a domain reload.
        private static readonly List<ControlChannelHub> s_enabled = new();
        private static readonly List<ControlChannelHub> s_buffer = new();
        private static readonly Func<object, bool> s_isGone = IsGone;

        /// <summary>Raised when a hub is enabled, disabled or changed. Components that resolved a name compare it each frame.</summary>
        public static int Version { get; private set; }

        private readonly List<ControlChannel> _channels = new();
        private readonly List<ChannelDeclaration> _built = new();
        private readonly Dictionary<string, ControlChannel> _byName = new(StringComparer.Ordinal);
        private readonly List<string> _buildProblems = new();
        private readonly List<string> _requestProblems = new();
        private readonly HashSet<string> _requestsReported = new(StringComparer.Ordinal);
        private readonly List<string> _problems = new();
        private bool _problemsDirty = true;
        private bool _dirty = true;

        // The order of the step (Design §6, §9.3): channels and operations, each after what it reads.
        private readonly struct OrderEntry
        {
            public readonly ControlChannel Channel;
            public readonly ChannelOperation Operation;

            public OrderEntry(ControlChannel channel, ChannelOperation operation)
            {
                Channel = channel;
                Operation = operation;
            }
        }

        private readonly List<OrderEntry> _order = new();
        private readonly List<ChannelOperation> _operations = new();
        private readonly Dictionary<ControlChannel, ChannelOperation> _writtenBy = new();
        private readonly List<string> _orderProblems = new();
        private readonly List<string> _writerProblems = new();
        private int[] _writerVersions = Array.Empty<int>();
        private ControlChannel[] _writtenChannels = Array.Empty<ControlChannel>();
        private int _orderVersion = int.MinValue;
        private int _lastSteppedFrame = -1;
        private double _manualTime;

        public IReadOnlyList<ChannelDeclaration> Declarations => channels;

        public ChannelClockMode ClockMode
        {
            get => clock;
            set => clock = value;
        }

        public bool SceneDefault
        {
            get => sceneDefault;
            set
            {
                if (sceneDefault == value) return;
                sceneDefault = value;
                MarkChanged();
            }
        }

        /// <summary>The time commands are stamped with (Design §6).</summary>
        public double Now => clock switch
        {
            ChannelClockMode.Game => Time.timeAsDouble,
            ChannelClockMode.Unscaled => Time.inFixedTimeStep ? Time.fixedUnscaledTimeAsDouble : Time.unscaledTimeAsDouble,
            _ => _manualTime
        };

        /// <summary>The time of a <see cref="ChannelClockMode.Manual"/> clock.</summary>
        public double ManualTime
        {
            get => _manualTime;
            set => _manualTime = value;
        }

        /// <summary>True for an enabled hub on an active object: only those resolve names.</summary>
        public bool IsUsable => this != null && enabled && gameObject.activeInHierarchy;

        /// <summary>Duplicate names, unknown schemas, fields that do not parse, a second scene default, names asked for and not found.</summary>
        public IReadOnlyList<string> Problems
        {
            get
            {
                EnsureOrder();
                if (_problemsDirty)
                {
                    _problems.Clear();
                    _problems.AddRange(_buildProblems);
                    AddSceneDefaultProblem(_problems);
                    _problems.AddRange(_requestProblems);
                    _problems.AddRange(_orderProblems);
                    _problems.AddRange(_writerProblems);
                    _problemsDirty = false;
                }
                return _problems;
            }
        }

        public int ChannelCount
        {
            get
            {
                EnsureBuilt();
                return _channels.Count;
            }
        }

        /// <summary>The channels, in the order the hub steps them.</summary>
        public ControlChannel GetChannel(int index)
        {
            EnsureBuilt();
            return _channels[index];
        }

        /// <summary>A channel this hub declares.</summary>
        public bool TryGetChannel(string channelName, out ControlChannel channel)
        {
            EnsureBuilt();
            if (channelName != null && _byName.TryGetValue(channelName.Trim(), out channel))
                return true;
            channel = null;
            return false;
        }

        /// <summary>Sets the rows, the clock and the scene default; for builders and tests.</summary>
        public void Configure(ChannelClockMode clockMode, bool isSceneDefault, params ChannelDeclaration[] declarations)
        {
            clock = clockMode;
            sceneDefault = isSceneDefault;
            SetDeclarations(declarations);
        }

        /// <summary>Replaces the rows. Channels whose row changed end their streams with <see cref="StreamEndReason.Reset"/>.</summary>
        public void SetDeclarations(IEnumerable<ChannelDeclaration> declarations)
        {
            channels = new List<ChannelDeclaration>();
            if (declarations != null)
                foreach (ChannelDeclaration declaration in declarations)
                    channels.Add(declaration?.Clone());
            MarkChanged();
        }

        /// <summary>An operation was enabled, disabled or changed: hubs order their step again, components resolve again.</summary>
        internal static void NotifyOperationsChanged() => Version++;

        /// <summary>The operations this hub runs, in the order of its step.</summary>
        public IReadOnlyList<ChannelOperation> Operations
        {
            get
            {
                EnsureOrder();
                return _operations;
            }
        }

        /// <summary>The operation that writes a channel of this hub, or null when sources write it.</summary>
        public ChannelOperation WriterOf(ControlChannel channel)
        {
            EnsureOrder();
            return channel != null && _writtenBy.TryGetValue(channel, out ChannelOperation operation) ? operation : null;
        }

        /// <summary>"pad, Map 'to keys', keys": the order of the step, for the Inspector and for tests.</summary>
        public string DescribeOrder()
        {
            EnsureOrder();
            StringBuilder builder = new();
            foreach (OrderEntry entry in _order)
            {
                if (builder.Length > 0) builder.Append(", ");
                if (entry.Channel != null) builder.Append(entry.Channel.Name);
                else builder.Append(entry.Operation.GetType().Name.Replace("Channel", "")).Append(" '").Append(entry.Operation.name).Append('\'');
            }
            return builder.ToString();
        }

        /// <summary>Call after changing <see cref="Declarations"/> in place.</summary>
        public void MarkChanged()
        {
            _dirty = true;
            _problemsDirty = true;
            Version++;
        }

        // ---------------------------------------------------------------- resolution

        /// <summary>
        /// Resolves a name from a transform (Design §8): the nearest usable hub on the transform
        /// or above it that declares the name; failing that, the scene default of the
        /// transform's scene. On failure <paramref name="hub"/> is the hub that was reached, if
        /// any, so that the caller can report there.
        /// </summary>
        public static bool TryFind(Transform from, string channelName, out ControlChannel channel, out ControlChannelHub hub)
        {
            channel = null;
            hub = null;
            if (from == null || string.IsNullOrWhiteSpace(channelName))
                return false;
            ControlChannelHub reached = null;
            try
            {
                for (Transform t = from; t != null; t = t.parent)
                {
                    t.GetComponents(s_buffer);
                    foreach (ControlChannelHub candidate in s_buffer)
                    {
                        if (!candidate.IsUsable) continue;
                        reached ??= candidate;
                        if (candidate.TryGetChannel(channelName, out channel))
                        {
                            hub = candidate;
                            return true;
                        }
                    }
                }
            }
            finally
            {
                s_buffer.Clear();
            }

            ControlChannelHub fallback = SceneDefaultOf(from.gameObject.scene);
            if (fallback != null)
            {
                reached ??= fallback;
                if (fallback.TryGetChannel(channelName, out channel))
                {
                    hub = fallback;
                    return true;
                }
            }
            hub = reached;
            return false;
        }

        /// <summary>The hub marked <i>Scene default</i> in a scene: the first enabled, if there are several.</summary>
        public static ControlChannelHub SceneDefaultOf(Scene scene)
        {
            foreach (ControlChannelHub candidate in s_enabled)
                if (candidate.sceneDefault && candidate.IsUsable && candidate.gameObject.scene == scene)
                    return candidate;
            return null;
        }

        /// <summary>Records, once per name, that a component asked this hub for a name it does not declare.</summary>
        public void ReportMissing(string channelName, Component requester)
        {
            if (!_requestsReported.Add(channelName ?? "")) return;
            string problem = $"Channel '{channelName}' asked for by '{PathOf(requester)}' is not declared here " +
                             $"(declared: {DeclaredNames()}).";
            _requestProblems.Add(problem);
            _problemsDirty = true;
            if (Application.isPlaying)
                Debug.LogWarning($"[Control Channels] {name}: {problem}", this);
        }

        /// <summary>"pad, keys", or "none".</summary>
        public string DeclaredNames()
        {
            EnsureBuilt();
            if (_channels.Count == 0) return "none";
            StringBuilder builder = new();
            foreach (ControlChannel channel in _channels)
            {
                if (builder.Length > 0) builder.Append(", ");
                builder.Append(channel.Name);
            }
            return builder.ToString();
        }

        // ---------------------------------------------------------------- stepping

        /// <summary>
        /// Steps every channel once in this frame, in Play Mode with a game or unscaled clock. A
        /// reader that needs the table before <c>LateUpdate</c> calls it; the step never runs
        /// twice in a frame.
        /// </summary>
        public void EnsureStepped()
        {
            if (!Application.isPlaying || clock == ChannelClockMode.Manual || !IsUsable)
                return;
            int frame = Time.frameCount;
            if (frame == _lastSteppedFrame)
                return;
            _lastSteppedFrame = frame;
            StepAll(Now);
        }

        /// <summary>Sets the manual time and steps every channel at it; for tests, in either mode.</summary>
        public void StepManual(double time)
        {
            _manualTime = time;
            StepAll(time);
        }

        private void StepAll(double time)
        {
            EnsureOrder();
            CheckWriters();
            for (int i = 0; i < _order.Count; i++)
            {
                OrderEntry entry = _order[i];
                if (entry.Channel != null)
                {
                    entry.Channel.EndStreamsOfGoneOwners(s_isGone);
                    entry.Channel.Step(time);
                }
                else if (entry.Operation != null)
                {
                    entry.Operation.RunInStep(time);
                }
            }
        }

        // ---------------------------------------------------------------- the order of the step

        private void EnsureOrder()
        {
            EnsureBuilt();
            if (_orderVersion == Version)
                return;
            _orderVersion = Version;
            _problemsDirty = true;
            _order.Clear();
            _operations.Clear();
            _writtenBy.Clear();
            _orderProblems.Clear();

            // Every enabled operation resolves; those whose channels are this hub's run here.
            List<ChannelOperation> enabled = new(ChannelOperation.Enabled);
            foreach (ChannelOperation operation in enabled)
                if (operation != null) operation.Refresh();
            foreach (ChannelOperation operation in enabled)
            {
                if (operation == null || operation.Hub != this || !operation.IsBound) continue;
                operation.OrderProblems.Clear();
                operation.ClosesCycle = false;
                operation.Runs = true;
                for (int o = 0; o < operation.OutputCount; o++)
                {
                    ControlChannel output = operation.GetOutput(o);
                    if (_writtenBy.TryGetValue(output, out ChannelOperation first))
                    {
                        string problem = $"Channel '{output.Name}' is written by '{first.name}' ({first.GetType().Name}) and by " +
                                         $"'{operation.name}' ({operation.GetType().Name}); a channel has one operation writing it. " +
                                         $"'{operation.name}' does not run.";
                        _orderProblems.Add(problem);
                        operation.OrderProblems.Add(problem);
                        operation.Runs = false;
                    }
                }
                if (!operation.Runs) continue;
                for (int o = 0; o < operation.OutputCount; o++)
                    _writtenBy[operation.GetOutput(o)] = operation;
                _operations.Add(operation);
            }

            // Channels and operations, each after what it depends on; a cycle is broken at the
            // first operation found on it, which then reads its inputs as they were in the last frame.
            int channelCount = _channels.Count;
            int count = channelCount + _operations.Count;
            bool[] placed = new bool[count];
            int done = 0;
            while (done < count)
            {
                bool progress = false;
                for (int c = 0; c < channelCount; c++)
                {
                    if (placed[c]) continue;
                    if (_writtenBy.TryGetValue(_channels[c], out ChannelOperation writer) &&
                        !placed[channelCount + _operations.IndexOf(writer)])
                        continue;
                    placed[c] = true;
                    done++;
                    progress = true;
                    _order.Add(new OrderEntry(_channels[c], null));
                }
                for (int k = 0; k < _operations.Count; k++)
                {
                    if (placed[channelCount + k]) continue;
                    ChannelOperation operation = _operations[k];
                    if (!operation.ClosesCycle && !InputsPlaced(operation, placed)) continue;
                    placed[channelCount + k] = true;
                    done++;
                    progress = true;
                    _order.Add(new OrderEntry(null, operation));
                }
                if (progress) continue;
                // Stuck: the first operation not placed that lies on a cycle closes it.
                for (int k = 0; k < _operations.Count; k++)
                {
                    if (placed[channelCount + k] || !OnCycle(_operations[k], placed)) continue;
                    ChannelOperation closing = _operations[k];
                    closing.ClosesCycle = true;
                    string problem = $"The operations form a cycle: '{closing.name}' ({closing.GetType().Name}) runs before " +
                                     "the channels it reads have stepped, and reads them as they were in the last frame.";
                    _orderProblems.Add(problem);
                    closing.OrderProblems.Add(problem);
                    break;
                }
            }

            // Who else writes the channels the operations write (D2) is checked each step, cheaply.
            _writtenChannels = new ControlChannel[_writtenBy.Count];
            _writtenBy.Keys.CopyTo(_writtenChannels, 0);
            _writerVersions = new int[_writtenChannels.Length];
            for (int i = 0; i < _writerVersions.Length; i++)
                _writerVersions[i] = int.MinValue;
            _writerProblems.Clear();
            CheckWriters();
        }

        private bool InputsPlaced(ChannelOperation operation, bool[] placed)
        {
            for (int i = 0; i < operation.InputCount; i++)
            {
                int c = _channels.IndexOf(operation.GetInput(i));
                if (c >= 0 && !placed[c]) return false;
            }
            return true;
        }

        // True when the operation can reach itself through channels and operations not placed yet.
        private bool OnCycle(ChannelOperation start, bool[] placed)
        {
            List<ChannelOperation> stack = new() { start };
            HashSet<ChannelOperation> seen = new();
            while (stack.Count > 0)
            {
                ChannelOperation current = stack[^1];
                stack.RemoveAt(stack.Count - 1);
                for (int o = 0; o < current.OutputCount; o++)
                {
                    ControlChannel output = current.GetOutput(o);
                    foreach (ChannelOperation reader in _operations)
                    {
                        if (placed[_channels.Count + _operations.IndexOf(reader)] || !Reads(reader, output)) continue;
                        if (reader == start) return true;
                        if (seen.Add(reader)) stack.Add(reader);
                    }
                }
            }
            return false;
        }

        private static bool Reads(ChannelOperation operation, ControlChannel channel)
        {
            for (int i = 0; i < operation.InputCount; i++)
                if (ReferenceEquals(operation.GetInput(i), channel))
                    return true;
            return false;
        }

        // D2: a channel an operation writes, for which some other owner asked a writer.
        private void CheckWriters()
        {
            bool changed = false;
            for (int i = 0; i < _writtenChannels.Length; i++)
            {
                if (_writtenChannels[i].WriterVersion == _writerVersions[i]) continue;
                _writerVersions[i] = _writtenChannels[i].WriterVersion;
                changed = true;
            }
            if (!changed) return;
            _writerProblems.Clear();
            _problemsDirty = true;
            foreach (ChannelOperation operation in _operations)
                operation.OrderProblems.RemoveAll(p => p.Contains(WriterProblemMark));
            foreach (ControlChannel channel in _writtenChannels)
            {
                ChannelOperation operation = _writtenBy[channel];
                for (int i = 0; i < channel.WriterOwnerCount; i++)
                {
                    object owner = channel.GetWriterOwner(i);
                    if (owner == null || ReferenceEquals(owner, operation) || IsGone(owner)) continue;
                    string who = owner is Component component ? PathOf(component) : owner.ToString();
                    string problem = $"Channel '{channel.Name}' is written by the operation '{operation.name}' " +
                                     $"({operation.GetType().Name}) and {WriterProblemMark} '{who}': a channel has one " +
                                     "operation writing it, or any number of sources, not both.";
                    _writerProblems.Add(problem);
                    operation.OrderProblems.Add(problem);
                }
            }
        }

        private const string WriterProblemMark = "a writer was also asked for by";

        /// <summary>Ends every stream of every channel with <paramref name="reason"/> now.</summary>
        public void ClearChannels(StreamEndReason reason = StreamEndReason.Reset)
        {
            foreach (ControlChannel channel in _channels)
                channel.Clear(reason);
        }

        private static bool IsGone(object owner) => owner is UnityEngine.Object unityObject && unityObject == null;

        // ---------------------------------------------------------------- building

        private void EnsureBuilt()
        {
            if (!_dirty) return;
            _dirty = false;
            _problemsDirty = true;
            _buildProblems.Clear();
            _requestProblems.Clear();
            _requestsReported.Clear();

            List<ControlChannel> previous = new(_channels);
            List<ChannelDeclaration> previousRows = new(_built);
            _channels.Clear();
            _built.Clear();
            _byName.Clear();

            for (int i = 0; i < channels.Count; i++)
            {
                ChannelDeclaration row = channels[i];
                if (row == null) continue;
                string channelName = row.name?.Trim();
                string label = $"Row {i + 1}";
                if (!ChannelSchema.IsValidChannelName(channelName))
                {
                    _buildProblems.Add($"{label}: '{row.name}' is not a valid channel name (letters, digits, '_' and '-', no dot).");
                    continue;
                }
                label = $"Channel '{channelName}'";
                if (_byName.ContainsKey(channelName))
                {
                    _buildProblems.Add($"{label} is declared twice; the second row is ignored.");
                    continue;
                }
                if (!ChannelSchemas.TryGet(row.schema, out ChannelSchema schema))
                {
                    _buildProblems.Add($"{label}: unknown schema '{row.schema}' (registered: {string.Join(", ", ChannelSchemas.Names())}).");
                    continue;
                }
                if (!ChannelSchema.TryExtend(schema, row.addedFields, out ChannelSchema extended, out string error))
                {
                    _buildProblems.Add($"{label}: added fields: {error}");
                    continue;
                }
                if (row.whenFull == ChannelFullPolicy.StealLowest &&
                    !extended.TryGetHandle(row.rankingField?.Trim(), ChannelFieldType.Float, out _))
                {
                    _buildProblems.Add($"{label}: Steal Lowest needs a float ranking field, and '{row.rankingField}' is not one; it steals the oldest.");
                }
                if (row.initialStrands > row.maximumStrands)
                    _buildProblems.Add($"{label}: {row.initialStrands} initial strands is more than the maximum, {row.maximumStrands}.");
                if (row.maximumStrands > ChannelSettings.StrandLimit)
                    _buildProblems.Add($"{label}: the maximum is limited to {ChannelSettings.StrandLimit} strands.");

                ControlChannel channel = null;
                for (int j = 0; j < previous.Count; j++)
                {
                    if (previous[j] != null && previousRows[j].SameAs(row))
                    {
                        channel = previous[j];
                        previous[j] = null;
                        break;
                    }
                }
                if (channel == null)
                {
                    ChannelSettings settings = row.ToSettings();
                    settings.RankingField = row.rankingField?.Trim();
                    channel = new ControlChannel(channelName, extended, settings, this);
                }
                _channels.Add(channel);
                _built.Add(row.Clone());
                _byName.Add(channelName, channel);
            }

            // Channels whose row changed or went away end their streams.
            foreach (ControlChannel old in previous)
                old?.Clear(StreamEndReason.Reset);
        }

        private void AddSceneDefaultProblem(List<string> problems)
        {
            if (!sceneDefault) return;
            foreach (ControlChannelHub other in s_enabled)
            {
                if (other == this || !other.sceneDefault || !other.IsUsable || other.gameObject.scene != gameObject.scene)
                    continue;
                ControlChannelHub used = SceneDefaultOf(gameObject.scene);
                problems.Add($"Scene '{gameObject.scene.name}' has more than one scene default hub ('{name}' and '{other.name}'); '{(used != null ? used.name : "?")}' is used.");
                return;
            }
        }

        private static string PathOf(Component component)
        {
            if (component == null) return "?";
            StringBuilder builder = new(component.name);
            for (Transform t = component.transform.parent; t != null; t = t.parent)
                builder.Insert(0, '/').Insert(0, t.name);
            return $"{builder} ({component.GetType().Name})";
        }

        // ---------------------------------------------------------------- Unity

        private void OnEnable()
        {
            if (!s_enabled.Contains(this))
                s_enabled.Add(this);
            foreach (ControlChannelHub other in s_enabled)
                other._problemsDirty = true;
            Version++;
            EnsureBuilt();
        }

        private void OnDisable()
        {
            s_enabled.Remove(this);
            foreach (ControlChannelHub other in s_enabled)
                other._problemsDirty = true;
            Version++;
            ClearChannels(StreamEndReason.Reset);
        }

        private void OnDestroy()
        {
            ClearChannels(StreamEndReason.Reset);
        }

        private void OnValidate()
        {
            MarkChanged();
        }

        private void LateUpdate()
        {
            EnsureStepped();
        }
    }
}
