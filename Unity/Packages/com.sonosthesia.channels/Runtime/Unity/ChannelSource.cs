using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// The base of a component that writes streams to a named channel (Design §10.1): it resolves
    /// the name, holds the writer, and releases it when the channel changes or the component is
    /// disabled, so that its streams end and the hub no longer counts it as a writer. A source
    /// calls <see cref="Bind"/> before it writes, resolves its fields in
    /// <see cref="OnChannelChanged"/> with <see cref="Field"/>, and forgets the streams it follows
    /// in <see cref="OnStreamsReleased"/>. What keeps it from writing is in <see cref="Problems"/>,
    /// shown by its Inspector and logged once in Play Mode.
    /// </summary>
    public abstract class ChannelSource : MonoBehaviour
    {
        [Tooltip("The channel written to. A field that the channel's schema lacks is not written.")]
        [SerializeField] private string channelName;

        private readonly ChannelBinding _binding = new();
        private readonly List<string> _problems = new();
        private ChannelWriter _writer;
        [NonSerialized] private ChannelSchema _schema;
        [NonSerialized] private string _problem;
        [NonSerialized] private string _schemaProblem;
        [NonSerialized] private string _logged;
        [NonSerialized] private int _fieldsAsked;
        [NonSerialized] private int _fieldsFound;

        /// <param name="defaultChannel">The channel name of a component just added.</param>
        protected ChannelSource(string defaultChannel) => channelName = defaultChannel;

        public string ChannelName => channelName;

        /// <summary>The channel the name resolves to, or null.</summary>
        public ControlChannel Channel => _binding.Channel;

        /// <summary>Why the source writes nothing, the first reason; null when it works.</summary>
        public virtual string Problem => _binding.Problem ?? _schemaProblem ?? _problem;

        /// <summary>Everything that keeps the source from writing; empty when it works.</summary>
        public IReadOnlyList<string> Problems
        {
            get
            {
                _problems.Clear();
                CollectProblems(_problems);
                return _problems;
            }
        }

        /// <summary>The source's counters in one line, for its Inspector; null for none.</summary>
        public virtual string Status => null;

        /// <summary>Writes to the channel; does nothing while there is none.</summary>
        protected ChannelWriter Writer => _writer;

        /// <summary>Adds what <see cref="Problems"/> lists. An override calls the base.</summary>
        protected virtual void CollectProblems(List<string> problems)
        {
            if (_binding.Problem != null) problems.Add(_binding.Problem);
            if (_schemaProblem != null) problems.Add(_schemaProblem);
            if (_problem != null) problems.Add(_problem);
        }

        /// <summary>
        /// Resolves the channel if anything changed, at the cost of one comparison when nothing
        /// did. False while there is no channel to write to.
        /// </summary>
        protected bool Bind()
        {
            if (_binding.Refresh(this, channelName))
            {
                // A new channel: the streams on the old one end.
                Release(StreamEndReason.SourceLost);
                ControlChannel channel = _binding.Channel;
                _schema = channel?.Schema;
                _schemaProblem = _schema != null ? SchemaProblem(_schema) : null;
                if (channel != null && _schemaProblem == null)
                    _writer = channel.CreateWriter(this);
                _fieldsAsked = _fieldsFound = 0;
                OnChannelChanged(_schema);
                if (_schema != null && _schemaProblem == null && _fieldsAsked > 0 && _fieldsFound == 0)
                    _schemaProblem = $"Channel '{channelName}' has the schema '{_schema.Name}', which has none of the fields this source writes.";
                LogProblem();
            }
            return _writer.IsValid;
        }

        /// <summary>Why the source must not write to a channel of this schema, or null; by default it writes the fields it finds.</summary>
        protected virtual string SchemaProblem(ChannelSchema schema) => null;

        /// <summary>Resolves the source's fields. <paramref name="schema"/> is null when there is no channel, and every field then invalid.</summary>
        protected virtual void OnChannelChanged(ChannelSchema schema) { }

        /// <summary>The source's streams have just ended (another channel, another setting, disabled): forget them.</summary>
        protected virtual void OnStreamsReleased(StreamEndReason reason) { }

        /// <summary>A field of the present channel, or an invalid handle, on which a set does nothing.</summary>
        protected ChannelFieldHandle Field(string field, ChannelFieldType type = ChannelFieldType.Float) =>
            Count(_schema?.GetHandle(field, type) ?? default);

        /// <summary>A field of one number, float or identifier.</summary>
        protected ChannelFieldHandle NumberField(string field) => Count(_schema?.GetNumberHandle(field) ?? default);

        private ChannelFieldHandle Count(ChannelFieldHandle handle)
        {
            _fieldsAsked++;
            if (handle.IsValid) _fieldsFound++;
            return handle;
        }

        /// <summary>Says what keeps the source from writing, or null; logged once in Play Mode when it changes.</summary>
        protected void SetProblem(string problem)
        {
            if (_problem == problem) return;
            _problem = problem;
            LogProblem();
        }

        /// <summary>Whether a problem is logged now: in Play Mode, unless a source says otherwise. The Inspector shows it in both modes.</summary>
        protected virtual bool LogsProblems => Application.isPlaying;

        // The hub that was reached logs a name it does not declare; the rest is logged here.
        private void LogProblem()
        {
            string problem = _binding.Hub != null && _binding.Problem != null ? null : Problem;
            if (problem == _logged) return;
            _logged = problem;
            if (problem != null && LogsProblems)
                Debug.LogWarning($"[Control Channels] {name}: {problem}", this);
        }

        /// <summary>Ends the streams written so far and writes to another name; the channel resolves at the next <see cref="Bind"/>.</summary>
        protected void SetChannel(string channel, StreamEndReason reason = StreamEndReason.Released)
        {
            Unbind(reason);
            channelName = channel;
        }

        /// <summary>Ends the streams and forgets the channel; the next <see cref="Bind"/> resolves it again.</summary>
        protected void Unbind(StreamEndReason reason)
        {
            Release(reason);
            _binding.Clear();
            _schema = null;
            _schemaProblem = null;
        }

        private void Release(StreamEndReason reason)
        {
            _writer.Release(reason);
            _writer = default;
            OnStreamsReleased(reason);
        }

        /// <summary>An override calls the base.</summary>
        protected virtual void OnDisable() => Unbind(StreamEndReason.SourceLost);
    }
}
