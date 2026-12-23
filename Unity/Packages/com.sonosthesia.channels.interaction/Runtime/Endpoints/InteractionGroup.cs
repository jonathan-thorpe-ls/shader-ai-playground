using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>What an <see cref="InteractionGroup"/> does with a begin when it is full.</summary>
    public enum InteractionGroupFullPolicy
    {
        /// <summary>The begin is refused; the actor waits until it leaves before it may begin again.</summary>
        Refuse,
        /// <summary>The oldest stream among the group's sources ends with <see cref="StreamEndReason.Stolen"/>, on whichever channel it is.</summary>
        StealOldest,
    }

    /// <summary>Something that began streams a group counts, and can end one of them.</summary>
    public interface IInteractionStreamOwner
    {
        /// <summary>Ends one of its streams, as a group asks (a steal).</summary>
        void EndStream(StreamId id, StreamEndReason reason);
    }

    /// <summary>
    /// A limit on the streams of the sources below it in the hierarchy, across channels (Design
    /// §10.3, plan §5.4): the 1.x parent chain of <c>TouchNode</c>. A begin asks every enabled
    /// group on its source's object and above it, nearest first, and each applies its own limit
    /// and its own rule (1.x defect 11: a child's rule was applied to its ancestors). If any full
    /// group refuses, nothing begins and nothing is stolen; otherwise each full group that steals
    /// ends its oldest stream. A channel's own maximum (Design §4.3) still limits that channel.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Channels/Interaction Group")]
    [ExecuteAlways]
    public sealed class InteractionGroup : MonoBehaviour
    {
        private struct Entry
        {
            public IInteractionStreamOwner Owner;
            public ControlChannel Channel;
            public StreamId Id;
            public long Order;
        }

        [Tooltip("The most streams the sources below this object may hold at once.")]
        [Min(1)] [SerializeField] private int maximumConcurrent = 4;

        [Tooltip("When full: refuse the new stream, or end the oldest stream of the group (Stolen).")]
        [SerializeField] private InteractionGroupFullPolicy whenFull = InteractionGroupFullPolicy.Refuse;

        private Entry[] _entries = new Entry[8];
        [System.NonSerialized] private int _count;

        public int MaximumConcurrent => maximumConcurrent;
        public InteractionGroupFullPolicy WhenFull => whenFull;

        /// <summary>Streams of the group that are pending or live.</summary>
        public int Count
        {
            get
            {
                Prune();
                return _count;
            }
        }

        /// <summary>Begins this group refused since it was enabled.</summary>
        public long Refused { get; private set; }
        /// <summary>Streams this group stole since it was enabled.</summary>
        public long Stolen { get; private set; }
        /// <summary>Streams this group admitted since it was enabled.</summary>
        public long Admitted { get; private set; }
        /// <summary>The most streams it held at once.</summary>
        public int Peak { get; private set; }

        public void Configure(int maximum, InteractionGroupFullPolicy policy)
        {
            maximumConcurrent = Mathf.Max(1, maximum);
            whenFull = policy;
        }

        /// <summary>Zeroes the counters; for scenes and tests.</summary>
        public void ResetCounters()
        {
            Refused = Stolen = Admitted = 0;
            Peak = _count;
        }

        internal bool IsFull => Count >= maximumConcurrent;

        internal void CountRefusal() => Refused++;

        internal void Add(IInteractionStreamOwner owner, ControlChannel channel, StreamId id, long order)
        {
            if (_count == _entries.Length)
                System.Array.Resize(ref _entries, _entries.Length * 2);
            _entries[_count++] = new Entry { Owner = owner, Channel = channel, Id = id, Order = order };
            Admitted++;
            if (_count > Peak) Peak = _count;
        }

        /// <summary>Ends the oldest stream of the group with <see cref="StreamEndReason.Stolen"/>.</summary>
        internal void StealOldest()
        {
            Prune();
            if (_count == 0) return;
            int oldest = 0;
            for (int i = 1; i < _count; i++)
                if (_entries[i].Order < _entries[oldest].Order)
                    oldest = i;
            Entry entry = _entries[oldest];
            Stolen++;
            InteractionGroups.Forget(entry.Id);
            entry.Owner?.EndStream(entry.Id, StreamEndReason.Stolen);
        }

        internal void Remove(StreamId id)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_entries[i].Id != id) continue;
                _entries[i] = _entries[--_count];
                _entries[_count] = default;
                return;
            }
        }

        /// <summary>Forgets streams that ended without the group being told: refused or stolen by their channel.</summary>
        private void Prune()
        {
            for (int i = 0; i < _count;)
            {
                ref Entry entry = ref _entries[i];
                if (entry.Channel != null && entry.Channel.IsLive(entry.Id))
                {
                    i++;
                    continue;
                }
                _entries[i] = _entries[--_count];
                _entries[_count] = default;
            }
        }

        private void OnEnable() => InteractionGroups.Add(this);

        private void OnDisable()
        {
            InteractionGroups.Remove(this);
            System.Array.Clear(_entries, 0, _count);
            _count = 0;
        }
    }

    /// <summary>
    /// Admission through the groups above a source (plan §5.4), for the touch source and any
    /// other owner of streams. Main thread only; allocates nothing once its lists have grown.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class InteractionGroups
    {
        private static readonly List<InteractionGroup> s_enabled = new();
        private static readonly List<InteractionGroup> s_above = new();
        private static long s_order;

        internal static void Add(InteractionGroup group)
        {
            if (!s_enabled.Contains(group)) s_enabled.Add(group);
        }

        internal static void Remove(InteractionGroup group) => s_enabled.Remove(group);

        /// <summary>
        /// Asks the enabled groups on <paramref name="source"/> and above it, nearest first,
        /// whether a stream may begin. Returns false, with the group that refused, when a full
        /// group refuses; then nothing is stolen. Otherwise each group that is still full and
        /// steals ends its oldest stream, nearest group first.
        /// </summary>
        public static bool TryAdmit(Transform source, out InteractionGroup refusedBy)
        {
            refusedBy = null;
            Collect(source);
            for (int i = 0; i < s_above.Count; i++)
            {
                InteractionGroup group = s_above[i];
                if (group.WhenFull == InteractionGroupFullPolicy.Refuse && group.IsFull)
                {
                    group.CountRefusal();
                    refusedBy = group;
                    return false;
                }
            }
            for (int i = 0; i < s_above.Count; i++)
            {
                InteractionGroup group = s_above[i];
                if (group.WhenFull == InteractionGroupFullPolicy.StealOldest && group.IsFull)
                    group.StealOldest();
            }
            return true;
        }

        /// <summary>Counts a stream that began in every enabled group on <paramref name="source"/> and above it.</summary>
        public static void Register(Transform source, IInteractionStreamOwner owner, ControlChannel channel, StreamId id)
        {
            Collect(source);
            long order = ++s_order;
            for (int i = 0; i < s_above.Count; i++)
                s_above[i].Add(owner, channel, id, order);
        }

        /// <summary>Removes a stream that ended from every group, so that it no longer counts.</summary>
        public static void Forget(StreamId id)
        {
            if (!id.IsValid) return;
            for (int i = 0; i < s_enabled.Count; i++)
                s_enabled[i].Remove(id);
        }

        private static void Collect(Transform from)
        {
            s_above.Clear();
            for (Transform t = from; t != null; t = t.parent)
                if (t.TryGetComponent(out InteractionGroup group) && group.isActiveAndEnabled)
                    s_above.Add(group);
        }
    }
}
