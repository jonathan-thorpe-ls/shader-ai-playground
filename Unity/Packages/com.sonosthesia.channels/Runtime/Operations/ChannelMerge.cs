using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// Writes the streams of several inputs into one output (Design §9.2, plan §5.5). Output
    /// fields are matched to each input's fields by name and type; a field an input lacks keeps
    /// its default. With <see cref="Origin"/> on, the index of the input (from 0, in the order of
    /// <see cref="Inputs"/>) is written to an id field. Each stream keeps its times and has its
    /// input stream as parent. The output admits by its own rules: into a channel with a lower
    /// maximum, the merge is a shared limit.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Channel Merge")]
    public sealed class ChannelMerge : FollowOperation
    {
        [Tooltip("The channels read, in order: the origin of a stream is its input's index here.")]
        [SerializeField] private List<string> inputs = new() { "a", "b" };

        [Tooltip("The channel written: a row of the same hub, written by this operation only.")]
        [SerializeField] private string output = "output";

        [Tooltip("Write the index of each stream's input into an id field of the output.")]
        [SerializeField] private bool origin;

        [Tooltip("The id field of the output that takes the origin.")]
        [SerializeField] private string originField = "origin";

        private ChannelFieldHandle _origin;

        public IReadOnlyList<string> Inputs => inputs;
        public string Output => output;
        public bool Origin => origin;
        public string OriginField => originField;

        /// <summary>Sets the merge; for builders and tests. A null origin field writes no origin.</summary>
        public void Configure(string outputChannel, string originIdField, params string[] inputChannels)
        {
            output = outputChannel;
            origin = originIdField != null;
            if (originIdField != null) originField = originIdField;
            inputs = new List<string>(inputChannels ?? Array.Empty<string>());
            MarkChanged();
        }

        protected override void DeclareChannels(List<string> inputNames, List<string> outputNames)
        {
            inputNames.AddRange(inputs);
            outputNames.Add(output);
        }

        protected override void OnConfigureFollow(List<string> problems)
        {
            _origin = default;
            if (!origin) return;
            ChannelSchema destination = GetOutput(0).Schema;
            if (!destination.TryGetHandle(originField, out ChannelFieldHandle handle))
                problems.Add($"The origin field '{originField}' is not in the output schema '{destination.Name}': add it with Added Fields (for example '{originField}:id:fixed').");
            else if (handle.Type != ChannelFieldType.Id)
                problems.Add($"The origin field '{originField}' is a {handle.Type.TextName()}; the origin needs an id field.");
            else if (handle.Mode == ChannelFieldMode.Final)
                problems.Add($"The origin field '{originField}' is final; the origin is written at the begin.");
            else
            {
                _origin = handle;
                ExcludeFromCopy(0, handle);
            }
        }

        protected override void OnFollowBegin(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            base.OnFollowBegin(slot, stream, writer, id);
            if (_origin.IsValid)
                writer.Set(id, _origin, InputOf(slot));
        }
    }
}
