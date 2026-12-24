using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Visuals.Channels
{
    /// <summary>
    /// What the two channel targets share: the channel followed by its name, streams in flight taken up
    /// when the target is enabled, and the fields found in the schema when the channel changes.
    /// </summary>
    public abstract class ChannelVisualTarget : MonoBehaviour, IChannelListener
    {
        [SerializeField, Tooltip("The channel whose streams reach the effect.")]
        private string channelName = "channel";

        [NonSerialized] private ChannelBinding _binding;
        [NonSerialized] private ControlChannel _channel;
        private readonly List<string> _problems = new();

        public string ChannelName => channelName;
        /// <summary>The channel followed, once its name resolved.</summary>
        public ControlChannel Channel => _channel;

        /// <summary>What is wrong: the channel's name, a field the schema has not, no target.</summary>
        public IReadOnlyList<string> Problems
        {
            get
            {
                _problems.Clear();
                if (_channel != null) Resolve(_channel.Schema, _problems);
                else if (isActiveAndEnabled) _problems.Add(_binding?.Problem ?? "Not bound.");
                return _problems;
            }
        }

        protected void SetChannel(string channel)
        {
            Detach();
            channelName = channel;
            _binding?.Clear();
            if (isActiveAndEnabled) Refresh();
        }

        /// <summary>Resolves the channel again if a hub changed, and follows it. Called each frame; tests call it.</summary>
        public void Refresh()
        {
            _binding ??= new ChannelBinding();
            _binding.Refresh(this, channelName);
            if (ReferenceEquals(_binding.Channel, _channel)) return;
            Detach();
            Attach(_binding.Channel);
        }

        /// <summary>Finds the fields in a schema, and adds what is wrong.</summary>
        protected abstract void Resolve(ChannelSchema schema, List<string> problems);
        protected abstract void EnsureStrands(int capacity);
        protected abstract void Begin(in StreamView view);
        protected abstract void Step(in StreamView view);
        protected abstract void End(in StreamView view);
        /// <summary>The channel is gone or the target disabled: lets go of what a strand still holds.</summary>
        protected abstract void Drop(int strand);

        private void Attach(ControlChannel channel)
        {
            if (channel == null) return;
            _channel = channel;
            _problems.Clear();
            Resolve(channel.Schema, _problems);
            EnsureStrands(channel.Capacity);
            channel.AddListener(this);
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                StreamView view = new(channel, active[i]);
                if (view.IsLive) Begin(in view);
            }
        }

        private void Detach()
        {
            if (_channel == null) return;
            _channel.RemoveListener(this);
            for (int strand = 0; strand < _channel.Capacity; strand++) Drop(strand);
            _channel = null;
        }

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity)
        {
            if (channel == _channel) EnsureStrands(capacity);
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            if (channel != _channel) return;
            StreamView view = new(channel, strand);
            Begin(in view);
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            if (channel != _channel) return;
            StreamView view = new(channel, strand);
            End(in view);
        }

        void IChannelListener.OnFree(ControlChannel channel, int strand)
        {
            if (channel == _channel) Drop(strand);
        }

        void IChannelListener.OnStepped(ControlChannel channel)
        {
            if (channel != _channel) return;
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                StreamView view = new(channel, active[i]);
                if (view.IsLive) Step(in view);
            }
        }

        protected virtual void OnEnable() => Refresh();

        protected virtual void OnDisable()
        {
            Detach();
            _binding?.Clear();
        }

        private void Update() => Refresh();

        private void OnValidate()
        {
            if (_channel == null) return;
            _problems.Clear();
            Resolve(_channel.Schema, _problems);
        }
    }
}
