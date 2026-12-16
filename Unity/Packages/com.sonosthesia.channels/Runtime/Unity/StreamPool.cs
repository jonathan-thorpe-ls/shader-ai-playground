using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// Gives each stream of a channel an object of its own, from its begin to the end of its tail
    /// (Design §11.1). At a begin it takes the instance freed longest ago, or makes one from the
    /// prefab, and calls the instance's <see cref="IStreamHandler"/>s; at the free it puts the
    /// instance back. Instances are kept for reuse, as strands are. Enabled while streams are in
    /// flight, it takes them up with their current values (invariant 6); disabled, it frees every
    /// instance. Only the pool holds an instance: a handler cannot keep one.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Channels/Stream Pool")]
    public sealed class StreamPool : MonoBehaviour, IChannelListener
    {
        private sealed class Instance
        {
            public GameObject GameObject;
            public IStreamHandler[] Handlers;
            public int Strand = -1;
        }

        [Tooltip("The channel whose streams get an object each.")]
        [SerializeField] private string channelName = "channel";

        [Tooltip("The object made for a stream. Its components that implement IStreamHandler are given the stream.")]
        [SerializeField] private GameObject prefab;

        [Tooltip("Where instances are placed; this object if empty.")]
        [SerializeField] private Transform parent;

        [Tooltip("Instances made when the pool is enabled in Play Mode, so that none is made while the scene plays.")]
        [Min(0)] [SerializeField] private int prewarm;

        [Tooltip("Deactivate an instance while it holds no stream.")]
        [SerializeField] private bool deactivateWhenFree = true;

        private readonly ChannelBinding _binding = new();
        private readonly Queue<Instance> _free = new();
        private readonly List<Instance> _all = new();
        private Instance[] _byStrand = Array.Empty<Instance>();
        private ControlChannel _channel;

        public string ChannelName => channelName;
        public GameObject Prefab => prefab;
        /// <summary>The channel the pool listens to, once its name resolved.</summary>
        public ControlChannel Channel => _channel;
        /// <summary>Instances made since the pool was enabled.</summary>
        public int Made { get; private set; }
        /// <summary>Instances holding a stream.</summary>
        public int InUse { get; private set; }
        /// <summary>Instances waiting for a stream.</summary>
        public int FreeCount => _free.Count;

        public string Problem => prefab == null ? "No prefab." : _binding.Problem;

        /// <summary>Sets the pool up; for builders and tests.</summary>
        public void Configure(string channel, GameObject instancePrefab, Transform instanceParent = null,
            int prewarmCount = 0, bool deactivate = true)
        {
            Detach();
            channelName = channel;
            prefab = instancePrefab;
            parent = instanceParent;
            prewarm = prewarmCount;
            deactivateWhenFree = deactivate;
            _binding.Clear();
            if (isActiveAndEnabled)
                Refresh();
        }

        /// <summary>The instance that holds a strand, or null.</summary>
        public GameObject InstanceOf(int strand) =>
            strand >= 0 && strand < _byStrand.Length ? _byStrand[strand]?.GameObject : null;

        /// <summary>Resolves the channel again if a hub changed, and follows it. Called each frame; tests call it.</summary>
        public void Refresh()
        {
            _binding.Refresh(this, channelName);
            if (!ReferenceEquals(_binding.Channel, _channel))
            {
                Detach();
                Attach(_binding.Channel);
            }
        }

        /// <summary>Makes instances until <paramref name="count"/> exist.</summary>
        public void Prewarm(int count)
        {
            while (_all.Count < count && prefab != null)
                _free.Enqueue(Make());
        }

        private void Attach(ControlChannel channel)
        {
            if (channel == null) return;
            _channel = channel;
            EnsureStrands(channel.Capacity);
            channel.AddListener(this);
            // Take up the streams in flight (invariant 6).
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                int strand = active[i];
                Begin(strand);
                StreamView view = new(channel, strand);
                if (view.IsReleased)
                    End(strand, view.EndReason);
            }
        }

        private void Detach()
        {
            if (_channel == null) return;
            _channel.RemoveListener(this);
            for (int strand = 0; strand < _byStrand.Length; strand++)
                if (_byStrand[strand] != null)
                    Free(strand);
            _channel = null;
        }

        private void EnsureStrands(int capacity)
        {
            if (_byStrand.Length < capacity)
                Array.Resize(ref _byStrand, capacity);
        }

        private Instance Make()
        {
            Transform target = parent != null ? parent : transform;
            GameObject made = Instantiate(prefab, target, false);
            made.name = $"{prefab.name} {_all.Count}";
            if (deactivateWhenFree)
                made.SetActive(false);
            Instance instance = new()
            {
                GameObject = made,
                Handlers = made.GetComponentsInChildren<IStreamHandler>(true),
            };
            _all.Add(instance);
            Made++;
            return instance;
        }

        private Instance Take()
        {
            while (_free.Count > 0)
            {
                Instance instance = _free.Dequeue();
                if (instance.GameObject != null)
                    return instance;
                _all.Remove(instance);
            }
            return prefab != null ? Make() : null;
        }

        private void Begin(int strand)
        {
            Instance instance = Take();
            if (instance == null) return;
            EnsureStrands(strand + 1);
            _byStrand[strand] = instance;
            instance.Strand = strand;
            InUse++;
            if (!instance.GameObject.activeSelf)
                instance.GameObject.SetActive(true);
            StreamView view = new(_channel, strand);
            foreach (IStreamHandler handler in instance.Handlers)
            {
                try { handler.OnStreamBegin(in view); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }

        private void End(int strand, StreamEndReason reason)
        {
            Instance instance = strand < _byStrand.Length ? _byStrand[strand] : null;
            if (instance == null) return;
            StreamView view = new(_channel, strand);
            foreach (IStreamHandler handler in instance.Handlers)
            {
                try { handler.OnStreamEnd(in view, reason); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }

        private void Free(int strand)
        {
            Instance instance = strand < _byStrand.Length ? _byStrand[strand] : null;
            if (instance == null) return;
            _byStrand[strand] = null;
            instance.Strand = -1;
            InUse--;
            if (instance.GameObject == null)
            {
                _all.Remove(instance);
                return;
            }
            foreach (IStreamHandler handler in instance.Handlers)
            {
                try { handler.OnStreamFree(); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
            if (deactivateWhenFree)
                instance.GameObject.SetActive(false);
            _free.Enqueue(instance);
        }

        // ---------------------------------------------------------------- IChannelListener

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity)
        {
            if (channel == _channel) EnsureStrands(capacity);
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            if (channel == _channel) Begin(strand);
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            if (channel == _channel) End(strand, reason);
        }

        void IChannelListener.OnFree(ControlChannel channel, int strand)
        {
            if (channel == _channel) Free(strand);
        }

        void IChannelListener.OnStepped(ControlChannel channel)
        {
            if (channel != _channel) return;
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                int strand = active[i];
                Instance instance = strand < _byStrand.Length ? _byStrand[strand] : null;
                if (instance == null) continue;
                StreamView view = new(channel, strand);
                foreach (IStreamHandler handler in instance.Handlers)
                {
                    try { handler.OnStreamUpdate(in view); }
                    catch (Exception e) { Debug.LogException(e, this); }
                }
            }
        }

        // ---------------------------------------------------------------- Unity

        private void OnEnable()
        {
            Refresh();
            if (Application.isPlaying && prewarm > 0)
                Prewarm(prewarm);
        }

        private void OnDisable()
        {
            Detach();
            _binding.Clear();
        }

        private void Update()
        {
            Refresh();
        }

        private void OnDestroy()
        {
            Detach();
            foreach (Instance instance in _all)
            {
                if (instance.GameObject == null || instance.GameObject.transform.IsChildOf(transform)) continue;
                if (Application.isPlaying) Destroy(instance.GameObject);
                else DestroyImmediate(instance.GameObject);
            }
            _all.Clear();
            _free.Clear();
        }
    }
}
