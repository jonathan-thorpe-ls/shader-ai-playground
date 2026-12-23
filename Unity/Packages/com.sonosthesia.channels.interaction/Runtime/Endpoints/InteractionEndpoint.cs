using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// A scene object that takes part in interaction (Design §10.2, plan §5.2): a touch source,
    /// a touch actor, a pointer pad, a body that collides. It has a domain (a name), layers, and
    /// at run time an identifier that <see cref="InteractionEndpoints"/> issues at its first use
    /// and never issues again in the session. Streams name their two endpoints by these
    /// identifiers in the fields <c>source</c> and <c>actor</c>; a consumer turns one back into the
    /// endpoint with <see cref="InteractionEndpoints.TryGet"/>. Gates on the same object
    /// (<see cref="InteractionGate"/>) are the endpoint's gates.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Channels/Interaction Endpoint")]
    [ExecuteAlways]
    public sealed class InteractionEndpoint : MonoBehaviour
    {
        [Tooltip("Endpoints of two different domains never interact; an empty domain interacts with every domain.")]
        [SerializeField] private string domain = "";

        [Tooltip("Two endpoints interact only when their layers intersect.")]
        [SerializeField] private InteractionLayers layers = InteractionLayers.Everything;

        // Not kept across a domain reload, which empties the registry: the endpoint takes a new identifier.
        [System.NonSerialized] private int _id;
        private readonly List<InteractionGate> _gates = new();

        public string Domain => domain ?? "";
        public InteractionLayers Layers => layers;

        /// <summary>The endpoint's identifier: issued at first use, kept for the object's life, never reused.</summary>
        public int Id
        {
            get
            {
                if (_id == 0)
                    _id = InteractionEndpoints.Issue();
                return _id;
            }
        }

        /// <summary>The gates on this endpoint that are enabled.</summary>
        public IReadOnlyList<InteractionGate> Gates => _gates;

        /// <summary>For builders and tests.</summary>
        public void Configure(string endpointDomain, InteractionLayers endpointLayers)
        {
            domain = endpointDomain ?? "";
            layers = endpointLayers;
        }

        /// <summary>True when the two endpoints may interact (layers intersect, domains agree).</summary>
        public bool CanInteractWith(InteractionEndpoint other) => InteractionEndpoints.CanInteract(this, other);

        /// <summary>
        /// Whether every gate of this endpoint allows the candidate. At the begin every gate is
        /// asked; afterwards (<paramref name="continuousOnly"/>) only the continuous ones. Each gate
        /// is asked once per call.
        /// </summary>
        public bool GatesAllow(in InteractionCandidate candidate, bool continuousOnly)
        {
            for (int i = 0; i < _gates.Count; i++)
            {
                InteractionGate gate = _gates[i];
                if (gate == null || (continuousOnly && !gate.Continuous)) continue;
                if (!gate.Allows(candidate)) return false;
            }
            return true;
        }

        internal void AddGate(InteractionGate gate)
        {
            if (gate != null && !_gates.Contains(gate)) _gates.Add(gate);
        }

        internal void RemoveGate(InteractionGate gate) => _gates.Remove(gate);

        /// <summary>
        /// The identifier of the enabled endpoint on a component's object or above it, or 0 when
        /// there is none: what the pointer, collision and touch sources write in <c>source</c> and
        /// <c>actor</c>.
        /// </summary>
        public static int IdOf(Component component)
        {
            InteractionEndpoint endpoint = Of(component);
            return endpoint != null ? endpoint.Id : 0;
        }

        /// <summary>The nearest enabled endpoint on a component's object or above it, or null. A disabled one is passed over.</summary>
        public static InteractionEndpoint Of(Component component)
        {
            if (component == null) return null;
            for (Transform t = component.transform; t != null; t = t.parent)
                if (t.TryGetComponent(out InteractionEndpoint endpoint) && endpoint.isActiveAndEnabled)
                    return endpoint;
            return null;
        }

        private void OnEnable() => InteractionEndpoints.Register(this);
        private void OnDisable() => InteractionEndpoints.Forget(this);
    }

    /// <summary>
    /// The registry of endpoints (plan §5.2): it issues identifiers, which are never issued
    /// twice in a session, and turns an identifier back into an enabled endpoint. An endpoint is
    /// found while it is enabled and forgotten when it is disabled or destroyed; its identifier
    /// stays its own.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class InteractionEndpoints
    {
        // Index = identifier - 1. Kept for the session: identifiers are not reused.
        private static readonly List<InteractionEndpoint> s_byId = new();
        private static int s_registered;

        /// <summary>The endpoints enabled now.</summary>
        public static int Count => s_registered;

        /// <summary>The last identifier issued (0 before any).</summary>
        public static int LastIssued => s_byId.Count;

        internal static int Issue()
        {
            s_byId.Add(null);
            return s_byId.Count;
        }

        internal static void Register(InteractionEndpoint endpoint)
        {
            int index = endpoint.Id - 1;
            if (!ReferenceEquals(s_byId[index], endpoint))
            {
                s_byId[index] = endpoint;
                s_registered++;
            }
        }

        internal static void Forget(InteractionEndpoint endpoint)
        {
            int index = endpoint.Id - 1;
            if (ReferenceEquals(s_byId[index], endpoint))
            {
                s_byId[index] = null;
                s_registered--;
            }
        }

        /// <summary>The enabled endpoint an identifier names.</summary>
        public static bool TryGet(int id, out InteractionEndpoint endpoint)
        {
            endpoint = id > 0 && id <= s_byId.Count ? s_byId[id - 1] : null;
            if (endpoint == null)
            {
                endpoint = null;
                return false;
            }
            return true;
        }

        /// <summary>The rule of plan §5.2: the layers intersect, and the domains are equal or one is empty.</summary>
        public static bool CanInteract(string domainA, InteractionLayers layersA, string domainB, InteractionLayers layersB)
        {
            if (!layersA.Intersects(layersB)) return false;
            if (string.IsNullOrEmpty(domainA) || string.IsNullOrEmpty(domainB)) return true;
            return string.Equals(domainA, domainB, StringComparison.Ordinal);
        }

        /// <summary>The rule for two endpoints; false when either is missing.</summary>
        public static bool CanInteract(InteractionEndpoint a, InteractionEndpoint b) =>
            a != null && b != null && CanInteract(a.Domain, a.Layers, b.Domain, b.Layers);
    }
}
