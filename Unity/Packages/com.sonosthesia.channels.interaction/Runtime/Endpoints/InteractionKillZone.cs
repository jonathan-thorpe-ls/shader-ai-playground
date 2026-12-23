using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// A volume that ends the streams of the actors that enter it (Design §10.3, plan §5.4): the
    /// 1.x <c>ZoneTouchStreamKiller</c>. Every touch source checks, at each physics step, whether
    /// the actor of each of its contacts is inside an enabled zone: a live stream then ends with
    /// <see cref="StreamEndReason.Killed"/>, and no stream begins while the actor is inside. A
    /// zone acts on the actors whose endpoint layers intersect its own <see cref="Layers"/>.
    /// It holds no state, so the order of the zone and the sources in a step changes nothing.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Channels/Interaction Kill Zone")]
    [ExecuteAlways]
    public sealed class InteractionKillZone : MonoBehaviour
    {
        private static readonly List<InteractionKillZone> s_enabled = new();

        [Tooltip("The zone's volume; the first collider on this object if none.")]
        [SerializeField] private Collider volume;

        [Tooltip("The actors it acts on: those whose endpoint layers intersect these.")]
        [SerializeField] private InteractionLayers layers = InteractionLayers.Everything;

        public Collider Volume => volume != null ? volume : volume = GetComponent<Collider>();
        public InteractionLayers Layers => layers;

        /// <summary>Streams this zone ended since it was enabled.</summary>
        public long Killed { get; private set; }

        public void Configure(Collider zone, InteractionLayers zoneLayers)
        {
            volume = zone;
            layers = zoneLayers;
        }

        public void ResetCounters() => Killed = 0;

        /// <summary>True when the actor is inside this zone and the zone acts on it.</summary>
        public bool Contains(TouchActor actor)
        {
            if (actor == null || !isActiveAndEnabled) return false;
            InteractionEndpoint endpoint = actor.Endpoint;
            if (endpoint != null && !endpoint.Layers.Intersects(layers)) return false;
            return TouchGeometry.Overlaps(Volume, actor.Body);
        }

        /// <summary>The first enabled zone that holds the actor, or null.</summary>
        public static InteractionKillZone Holding(TouchActor actor)
        {
            for (int i = 0; i < s_enabled.Count; i++)
                if (s_enabled[i].Contains(actor))
                    return s_enabled[i];
            return null;
        }

        internal void CountKill() => Killed++;

        private void OnEnable()
        {
            if (!s_enabled.Contains(this)) s_enabled.Add(this);
        }

        private void OnDisable() => s_enabled.Remove(this);
    }
}
