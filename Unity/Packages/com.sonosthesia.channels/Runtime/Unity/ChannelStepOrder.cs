using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// The order of a hub's step (Design §6, §9.3): its channels and the operations that run on
    /// it, each after what it reads, a cycle broken at the first operation found on it; and what
    /// is wrong with it: a channel two operations write, a cycle, a channel that an operation and
    /// a source both write (D2). <see cref="ControlChannelHub"/> builds it again when anything changed.
    /// </summary>
    internal sealed class ChannelStepOrder
    {
        /// <summary>A channel or an operation, the other null.</summary>
        public readonly struct Entry
        {
            public readonly ControlChannel Channel;
            public readonly ChannelOperation Operation;

            public Entry(ControlChannel channel, ChannelOperation operation)
            {
                Channel = channel;
                Operation = operation;
            }
        }

        private const string WriterProblemMark = "a writer was also asked for by";

        private readonly List<Entry> _order = new();
        private readonly List<ControlChannel> _channels = new();
        private readonly List<ChannelOperation> _operations = new();
        private readonly Dictionary<ControlChannel, ChannelOperation> _writtenBy = new();
        private readonly List<string> _orderProblems = new();
        private readonly List<string> _writerProblems = new();
        private int[] _writerVersions = Array.Empty<int>();
        private ControlChannel[] _writtenChannels = Array.Empty<ControlChannel>();

        public int Count => _order.Count;
        public Entry this[int index] => _order[index];
        /// <summary>The operations that run, in the order they were given.</summary>
        public IReadOnlyList<ChannelOperation> Operations => _operations;
        public IReadOnlyList<string> OrderProblems => _orderProblems;
        public IReadOnlyList<string> WriterProblems => _writerProblems;

        /// <summary>The operation that writes a channel, or null.</summary>
        public ChannelOperation WriterOf(ControlChannel channel) =>
            channel != null && _writtenBy.TryGetValue(channel, out ChannelOperation operation) ? operation : null;

        /// <summary>"pad, Map 'to keys', keys".</summary>
        public string Describe()
        {
            StringBuilder builder = new();
            foreach (Entry entry in _order)
            {
                if (builder.Length > 0) builder.Append(", ");
                if (entry.Channel != null) builder.Append(entry.Channel.Name);
                else builder.Append(entry.Operation.GetType().Name.Replace("Channel", "")).Append(" '").Append(entry.Operation.name).Append('\'');
            }
            return builder.ToString();
        }

        /// <summary>Orders a hub's channels and the bound operations whose channels are the hub's; says on each operation whether it runs.</summary>
        public void Build(IReadOnlyList<ControlChannel> channels, IReadOnlyList<ChannelOperation> operations)
        {
            _channels.Clear();
            _channels.AddRange(channels);
            _order.Clear();
            _operations.Clear();
            _writtenBy.Clear();
            _orderProblems.Clear();

            foreach (ChannelOperation operation in operations)
            {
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
                    _order.Add(new Entry(_channels[c], null));
                }
                for (int k = 0; k < _operations.Count; k++)
                {
                    if (placed[channelCount + k]) continue;
                    ChannelOperation operation = _operations[k];
                    if (!operation.ClosesCycle && !InputsPlaced(operation, placed)) continue;
                    placed[channelCount + k] = true;
                    done++;
                    progress = true;
                    _order.Add(new Entry(null, operation));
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

        /// <summary>D2: finds the channels an operation writes for which some other owner asked a writer. True when the problems may have changed.</summary>
        public bool CheckWriters()
        {
            bool changed = false;
            for (int i = 0; i < _writtenChannels.Length; i++)
            {
                if (_writtenChannels[i].WriterVersion == _writerVersions[i]) continue;
                _writerVersions[i] = _writtenChannels[i].WriterVersion;
                changed = true;
            }
            if (!changed) return false;
            _writerProblems.Clear();
            foreach (ChannelOperation operation in _operations)
                operation.OrderProblems.RemoveAll(p => p.Contains(WriterProblemMark));
            foreach (ControlChannel channel in _writtenChannels)
            {
                ChannelOperation operation = _writtenBy[channel];
                for (int i = 0; i < channel.WriterOwnerCount; i++)
                {
                    object owner = channel.GetWriterOwner(i);
                    if (owner == null || ReferenceEquals(owner, operation) || (owner is UnityEngine.Object gone && gone == null)) continue;
                    string who = owner is Component component ? ControlChannelHub.PathOf(component) : owner.ToString();
                    string problem = $"Channel '{channel.Name}' is written by the operation '{operation.name}' " +
                                     $"({operation.GetType().Name}) and {WriterProblemMark} '{who}': a channel has one " +
                                     "operation writing it, or any number of sources, not both.";
                    _writerProblems.Add(problem);
                    operation.OrderProblems.Add(problem);
                }
            }
            return true;
        }
    }
}
