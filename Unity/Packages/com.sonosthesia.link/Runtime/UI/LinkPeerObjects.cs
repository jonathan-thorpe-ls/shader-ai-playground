using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Link.UI
{
    /// <summary>
    /// The hub and its peers as objects in the scene (plan §5.5): the hub's marker at this
    /// object, one marker for each peer from the prefab the scene gives, laid out in a row or an
    /// arc, this client marked, a small marker for each channel, and a line for each bound route
    /// between the channels it joins. Plain game objects in world space, so a headset sees them
    /// as anything else. Markers and lines are pooled; they change when the directory does.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Link/Link Peer Objects")]
    public sealed class LinkPeerObjects : MonoBehaviour
    {
        public enum Layout
        {
            Row,
            Arc
        }

        [Tooltip("The directory it shows; the first on this object or above it when empty.")]
        [SerializeField] private LinkHubDirectory directory;

        [Tooltip("The object of a peer: a LinkPeerMarker.")]
        [SerializeField] private LinkPeerMarker peerPrefab;

        [Tooltip("The hub's own marker, at this object; none when empty.")]
        [SerializeField] private LinkPeerMarker hubMarker;

        [SerializeField] private Layout layout = Layout.Arc;

        [Tooltip("Between two peers in a row; the radius of the arc.")]
        [SerializeField] private float spacing = 1.6f;

        [Tooltip("The arc's opening, in degrees.")]
        [SerializeField] private float arc = 150f;

        [Tooltip("The material of the lines of routes.")]
        [SerializeField] private Material lineMaterial;

        [SerializeField] private float lineWidth = 0.03f;

        private readonly Dictionary<uint, LinkPeerMarker> _markers = new();
        private readonly List<LinkPeerMarker> _spare = new();
        private readonly List<LineRenderer> _lines = new();
        private readonly List<uint> _gone = new();
        private LinkHubDirectory _bound;
        private int _shownRevision = -1;

        public LinkHubDirectory Directory => directory != null ? directory : GetComponentInParent<LinkHubDirectory>();
        public int MarkerCount => _markers.Count;
        public IEnumerable<LinkPeerMarker> Markers => _markers.Values;
        public int LineCount { get; private set; }
        public int Rebuilds { get; private set; }

        public LinkPeerMarker MarkerOf(uint peer) => _markers.TryGetValue(peer, out LinkPeerMarker m) ? m : null;

        public void Configure(LinkHubDirectory hubDirectory, LinkPeerMarker prefab, LinkPeerMarker hub, Material lines, Layout shape = Layout.Arc, float space = 1.6f)
        {
            directory = hubDirectory;
            peerPrefab = prefab;
            hubMarker = hub;
            lineMaterial = lines;
            layout = shape;
            spacing = space;
            _shownRevision = -1;
        }

        private void Update() => Refresh();

        /// <summary>Follows the directory; nothing when it has not changed.</summary>
        public void Refresh()
        {
            LinkHubDirectory d = Directory;
            if (d != _bound)
            {
                _bound = d;
                _shownRevision = -1;
            }
            int revision = d != null && d.View != null && d.View.IsCurrent ? d.Revision : -2;
            if (revision == _shownRevision) return;
            _shownRevision = revision;
            Rebuild(revision >= 0 ? d.View : null);
        }

        private void Rebuild(LinkHubView view)
        {
            Rebuilds++;
            IReadOnlyList<LinkPeerInfo> peers = view != null ? view.Peers : System.Array.Empty<LinkPeerInfo>();
            if (hubMarker != null)
            {
                hubMarker.gameObject.SetActive(view != null);
                if (view != null) hubMarker.ShowHub(string.IsNullOrEmpty(view.HubName) ? "Hub" : view.HubName, view.HubChannels);
            }
            _gone.Clear();
            foreach (uint id in _markers.Keys) _gone.Add(id);
            for (int i = 0; i < peers.Count; i++)
            {
                LinkPeerInfo p = peers[i];
                _gone.Remove(p.Id);
                if (!_markers.TryGetValue(p.Id, out LinkPeerMarker m))
                {
                    m = Take();
                    if (m == null) continue;
                    _markers[p.Id] = m;
                }
                m.name = $"Peer {p.Id} {p.Name}";
                m.transform.localPosition = Place(i, peers.Count);
                // Every marker faces the way this object does, so that its label reads from the front.
                m.transform.localRotation = Quaternion.identity;
                m.Show(p);
            }
            foreach (uint id in _gone)
            {
                LinkPeerMarker m = _markers[id];
                _markers.Remove(id);
                m.gameObject.SetActive(false);
                _spare.Add(m);
            }
            Lines(view);
        }

        private Vector3 Place(int i, int count)
        {
            if (layout == Layout.Row) return new Vector3((i - (count - 1) * 0.5f) * spacing, 0f, 0f);
            float angle = count <= 1 ? 0f : Mathf.Lerp(-arc * 0.5f, arc * 0.5f, i / (float)(count - 1));
            float rad = angle * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * spacing;
        }

        private LinkPeerMarker Take()
        {
            if (_spare.Count > 0)
            {
                LinkPeerMarker m = _spare[^1];
                _spare.RemoveAt(_spare.Count - 1);
                m.gameObject.SetActive(true);
                return m;
            }
            if (peerPrefab == null) return null;
            LinkPeerMarker made = Instantiate(peerPrefab, transform);
            made.gameObject.hideFlags = HideFlags.DontSave;
            return made;
        }

        /// <summary>A line for each bound route, from the source's channel to the destination's; an owner <c>*</c> joins every peer with that channel.</summary>
        private void Lines(LinkHubView view)
        {
            int used = 0;
            if (view != null)
                foreach (LinkRouteInfo r in view.Routes)
                {
                    if (!r.Bound || !r.On) continue;
                    foreach (LinkPeerMarker from in Ends(view, r.FromOwner, r.FromChannel))
                    foreach (LinkPeerMarker to in Ends(view, r.ToOwner, r.ToChannel))
                    {
                        if (r.FromOwner == "*" && r.ToOwner == "*" && from != to) continue;
                        LineRenderer line = Line(used++);
                        Curve(line, from.ChannelPosition(r.FromChannel), to.ChannelPosition(r.ToChannel), from == to);
                        line.name = $"Route {r.Name}";
                    }
                }
            for (int i = used; i < _lines.Count; i++) _lines[i].gameObject.SetActive(false);
            LineCount = used;
        }

        private const int CurvePoints = 17;

        /// <summary>
        /// A curve from one channel to another, bowed up; a route from a channel back to itself is
        /// a ring above it, and between two channels of one peer a lower arch.
        /// </summary>
        private void Curve(LineRenderer line, Vector3 a, Vector3 b, bool samePeer)
        {
            line.positionCount = CurvePoints;
            Vector3 up = transform.up, side = transform.right;
            if ((a - b).sqrMagnitude < 1e-6f)
            {
                const float radius = 0.12f;
                for (int i = 0; i < CurvePoints; i++)
                {
                    float t = i / (float)(CurvePoints - 1) * Mathf.PI * 2f;
                    line.SetPosition(i, a + side * (Mathf.Sin(t) * radius) + up * ((1f - Mathf.Cos(t)) * radius));
                }
                return;
            }
            Vector3 control = (a + b) * 0.5f + up * (samePeer ? 0.25f : 0.35f + 0.15f * Vector3.Distance(a, b));
            for (int i = 0; i < CurvePoints; i++)
            {
                float t = i / (float)(CurvePoints - 1);
                line.SetPosition(i, (1 - t) * (1 - t) * a + 2 * (1 - t) * t * control + t * t * b);
            }
        }

        private IEnumerable<LinkPeerMarker> Ends(LinkHubView view, string owner, string channel)
        {
            if (owner == "hub")
            {
                if (hubMarker != null) yield return hubMarker;
                yield break;
            }
            foreach (LinkPeerInfo p in view.Peers)
            {
                if (owner != "*" && p.Name != owner) continue;
                if (owner == "*" && !p.Channels.Exists(c => c.Name == channel)) continue;
                if (_markers.TryGetValue(p.Id, out LinkPeerMarker m)) yield return m;
            }
        }

        private LineRenderer Line(int i)
        {
            while (_lines.Count <= i)
            {
                GameObject o = new("Route") { hideFlags = HideFlags.DontSave };
                o.transform.SetParent(transform, false);
                LineRenderer l = o.AddComponent<LineRenderer>();
                l.useWorldSpace = true;
                l.widthMultiplier = lineWidth;
                l.numCapVertices = 4;
                l.sharedMaterial = lineMaterial;
                l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _lines.Add(l);
            }
            _lines[i].gameObject.SetActive(true);
            return _lines[i];
        }

        private void OnDestroy()
        {
            foreach (LinkPeerMarker m in _markers.Values)
                if (m != null) DestroyImmediate(m.gameObject);
            foreach (LinkPeerMarker m in _spare)
                if (m != null) DestroyImmediate(m.gameObject);
            foreach (LineRenderer l in _lines)
                if (l != null) DestroyImmediate(l.gameObject);
        }
    }
}
