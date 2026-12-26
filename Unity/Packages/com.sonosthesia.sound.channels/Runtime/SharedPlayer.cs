using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Unity;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>
    /// Lets the streams of a shared channel (<see cref="SoundSharedSchema"/>) pull together on what
    /// all voices of a synthesizer share, or on a chain of effects (Virtual Instrument Design §15).
    /// Each step it adds up what every stream gives, each stream fading in at its begin and out after
    /// its end, and streams the sums to the host as contributions on top of the patch's values. Two
    /// streams that pull apart cancel; when all are gone, the host is exactly at its patch.
    /// <para>
    /// One player drives a host. A second one on the same host does not run and says so: bring
    /// several channels together with a <c>Merge</c> operation. Disabled, or without its channel, it
    /// lets go. Allocates nothing per stream or per step.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Sound/Shared Player")]
    public sealed class SharedPlayer : MonoBehaviour, IChannelListener
    {
        // Players register in OnEnable and leave in OnDisable; the first on a host drives it.
        private static readonly List<SharedPlayer> s_enabled = new();

        private struct Entry
        {
            public ChannelFieldHandle Field;
            public int Index; // into _parameters
            public SoundReach Reach;
        }

        [Tooltip("The shared channel whose streams pull: a hub row of schema 'soundShared'.")]
        [SerializeField] private string channelName = "shared";

        [Tooltip("What they pull on: a synthesizer, Sound Effects or a Sound Bus.")]
        [SerializeField] private SynthHostBase host;

        [Tooltip("Seconds in which a stream's pull comes in after its begin.")]
        [Min(0f)] [SerializeField] private float fadeIn = 0.05f;

        [Tooltip("Seconds in which it goes after its end. The stream's tail is made as long.")]
        [Min(0f)] [SerializeField] private float fadeOut = 0.5f;

        private readonly ChannelBinding _binding = new();
        private readonly SoundFieldReport _report = new();
        private readonly List<SoundReach> _found = new();
        private ControlChannel _channel;
        private ISoundTarget _sound;
        private Entry[] _entries = Array.Empty<Entry>();
        [NonSerialized] private int[] _parameters = Array.Empty<int>();
        [NonSerialized] private float[] _sums = Array.Empty<float>();
        [NonSerialized] private int _version;
        [NonSerialized] private bool _resolved, _pulling;

        public string ChannelName => channelName;
        public ControlChannel Channel => _channel;
        public SynthHostBase Host => host;
        public float FadeIn => fadeIn;
        public float FadeOut => fadeOut;

        /// <summary>False when an earlier player drives the same host.</summary>
        public bool Runs => ReferenceEquals(Driver, this);

        private SharedPlayer Driver
        {
            get
            {
                for (int i = 0; i < s_enabled.Count; i++)
                    if (s_enabled[i].host == host) return s_enabled[i];
                return this;
            }
        }

        /// <summary>What keeps it from pulling, and fields of the hub row that name nothing.</summary>
        public IReadOnlyList<string> Problems
        {
            get
            {
                Refresh();
                Resolve();
                return _report.Problems(_binding.Problem, host, _sound,
                    host != null && !Runs ? $"is driven by the Shared Player on '{Driver.name}' already: this one does not run. Merge the channels instead." : null);
            }
        }

        /// <summary>The common fields that the host or its patch of now has nothing for. No error: they do nothing.</summary>
        public IReadOnlyList<string> Lacks
        {
            get
            {
                Refresh();
                Resolve();
                return _report.Lacks;
            }
        }

        /// <summary>Sets the player up; for builders and tests.</summary>
        public void Configure(string channel, SynthHostBase target, float secondsIn = 0.05f, float secondsOut = 0.5f)
        {
            Detach();
            channelName = channel;
            host = target;
            fadeIn = Mathf.Max(0f, secondsIn);
            fadeOut = Mathf.Max(0f, secondsOut);
            _binding.Clear();
            _resolved = false;
            if (isActiveAndEnabled) Refresh();
        }

        /// <summary>Resolves the channel again if a hub changed, and follows it. Called each frame; tests call it.</summary>
        public void Refresh()
        {
            SoundSharedSchema.EnsureRegistered();
            _binding.Refresh(this, channelName);
            if (ReferenceEquals(_binding.Channel, _channel)) return;
            Detach();
            _channel = _binding.Channel;
            _resolved = false;
            _channel?.AddListener(this);
        }

        private void Detach()
        {
            _channel?.RemoveListener(this);
            _channel = null;
            LetGo();
        }

        /// <summary>Everything it pulls on returns to rest. What other scripts pull on is theirs.</summary>
        private void LetGo()
        {
            if (!_pulling) return;
            _pulling = false;
            if (_sound == null || _sound.Host == null) return;
            foreach (int parameter in _parameters) _sound.Host.StreamContribution(parameter, 0f);
        }

        // ------------------------------------------------------------------ names to parameters

        /// <summary>Looks the names up when something changed; it allocates then, and only then.</summary>
        private void Resolve()
        {
            if (host == null || _sound?.Host != host)
            {
                LetGo();
                _sound = SoundTargets.For(host);
                _resolved = false;
            }
            int version = _sound?.RefreshVersion() ?? 0;
            if (_resolved && version == _version) return;
            _resolved = true;
            _version = version;
            int[] before = _parameters;
            List<int> parameters = new();
            List<Entry> entries = new();
            _report.Clear();
            if (_channel != null)
            {
                foreach (ChannelField field in _channel.Schema.Fields)
                {
                    _found.Clear();
                    if (_sound == null || !_report.IsNumber(field)) continue;
                    if (!_sound.TryReachShared(field.Name, _found, out string lack))
                    {
                        _report.Lack(lack, SoundSharedSchema.Schema.HasField(field.Name));
                        // Half of a word is not the word.
                        continue;
                    }
                    foreach (SoundReach reach in _found)
                    {
                        int index = parameters.IndexOf(reach.Target);
                        if (index < 0)
                        {
                            index = parameters.Count;
                            parameters.Add(reach.Target);
                        }
                        entries.Add(new Entry { Field = field.Handle, Index = index, Reach = reach });
                    }
                }
            }
            _parameters = parameters.ToArray();
            _entries = entries.ToArray();
            _sums = new float[_parameters.Length];
            if (!_pulling) return;
            foreach (int parameter in before)
                if (Array.IndexOf(_parameters, parameter) < 0) host.StreamContribution(parameter, 0f);
        }

        // ------------------------------------------------------------------ each step

        /// <summary>How much of a stream counts now: up from its begin, down from its end, from wherever it had come to.</summary>
        private float FadeOf(in StreamView view, double now)
        {
            double until = view.IsLive ? now : view.EndTime;
            float share = fadeIn > 0f ? Mathf.Clamp01((float)((until - view.BeginTime) / fadeIn)) : 1f;
            if (view.IsLive) return share;
            return fadeOut > 0f ? share * Mathf.Clamp01(1f - (float)((now - view.EndTime) / fadeOut)) : 0f;
        }

        void IChannelListener.OnStepped(ControlChannel channel)
        {
            if (channel != _channel || host == null) return;
            if (!Runs)
            {
                LetGo();
                return;
            }
            Resolve();
            Array.Clear(_sums, 0, _sums.Length);
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                StreamView view = channel.View(active[i]);
                float share = FadeOf(view, channel.FrameTime);
                if (share <= 0f) continue;
                for (int e = 0; e < _entries.Length; e++)
                {
                    ref readonly Entry entry = ref _entries[e];
                    float value = view.GetFloat(entry.Field);
                    if (float.IsFinite(value)) _sums[entry.Index] += entry.Reach.Amount(value) * share;
                }
            }
            for (int p = 0; p < _parameters.Length; p++)
            {
                if (_sums[p] == 0f && !_pulling) continue;
                // The host sends only what changed.
                host.StreamContribution(_parameters[p], _sums[p]);
            }
            _pulling = false;
            for (int p = 0; p < _sums.Length; p++) _pulling |= _sums[p] != 0f;
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            if (channel == _channel && fadeOut > 0f) channel.ExtendTail(channel.View(strand).Id, fadeOut);
        }

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
        void IChannelListener.OnBegin(ControlChannel channel, int strand) { }
        void IChannelListener.OnFree(ControlChannel channel, int strand) { }

        // ------------------------------------------------------------------ Unity

        private void OnEnable()
        {
            s_enabled.Add(this);
            Refresh();
        }

        private void OnDisable()
        {
            Detach();
            _binding.Clear();
            s_enabled.Remove(this);
        }

        private void OnValidate() => _resolved = false;

        private void Update() => Refresh();
    }
}
