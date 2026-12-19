using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Link.UI
{
    /// <summary>
    /// The object of one peer (plan §5.5), on the prefab a scene gives to
    /// <see cref="LinkPeerObjects"/>: a body coloured by the peer's kind, a label, a mark shown
    /// for this client, and a small marker for each of its channels, made from a child prefab
    /// and kept, named by a text under it when the channel prefab has one. It is told what to
    /// show; it reads nothing itself.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Link Peer Marker")]
    public sealed class LinkPeerMarker : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Renderer body;
        [SerializeField] private TextMesh label;
        [SerializeField] private GameObject selfMark;
        [SerializeField] private Transform channelRoot;
        [SerializeField] private Renderer channelPrefab;
        [SerializeField] private float channelSpacing = 0.35f;

        private readonly List<Renderer> _channels = new();
        private readonly List<string> _channelNames = new();
        private MaterialPropertyBlock _block;

        public uint PeerId { get; private set; }
        public string PeerName { get; private set; } = string.Empty;
        public TextMesh Label => label;
        public Renderer Body => body;
        public int ChannelCount => _channelNames.Count;
        public bool IsSelf => selfMark != null && selfMark.activeSelf;

        public void Configure(Renderer bodyRenderer, TextMesh text, GameObject mark, Transform channels, Renderer channelMarker, float spacing = 0.35f)
        {
            body = bodyRenderer;
            label = text;
            selfMark = mark;
            channelRoot = channels;
            channelPrefab = channelMarker;
            channelSpacing = spacing;
        }

        public static Color KindColour(string kind) => kind switch
        {
            "engine" => new Color(0.35f, 0.6f, 1f),
            "workstation" => new Color(1f, 0.63f, 0.27f),
            "tool" => new Color(0.47f, 0.85f, 0.55f),
            "hub" => new Color(0.9f, 0.92f, 0.96f),
            _ => new Color(0.6f, 0.6f, 0.65f)
        };

        public static Color AccessColour(LinkChannelInfo c) =>
            c.Readable && c.Writable ? new Color(0.75f, 0.5f, 1f) : c.Writable ? new Color(0.35f, 0.75f, 1f) : new Color(0.5f, 1f, 0.6f);

        /// <summary>Shows a peer: its name, kind, whether it is this client, and its channels.</summary>
        public void Show(LinkPeerInfo peer)
        {
            PeerId = peer.Id;
            PeerName = peer.Name;
            if (label != null)
            {
                string kind = peer.IsSelf ? $"{peer.Kind}, this scene" : peer.Kind;
                label.text = $"{peer.Name}\n<size=40>{kind}</size>";
            }
            Colour(body, KindColour(peer.Kind), 0.6f);
            if (selfMark != null) selfMark.SetActive(peer.IsSelf);
            ShowChannels(peer.Channels);
        }

        /// <summary>Shows the hub itself, with its own channels.</summary>
        public void ShowHub(string name, IReadOnlyList<LinkChannelInfo> channels)
        {
            PeerId = 0;
            PeerName = "hub";
            if (label != null) label.text = name;
            Colour(body, KindColour("hub"), 0.4f);
            if (selfMark != null) selfMark.SetActive(false);
            ShowChannels(channels);
        }

        private void ShowChannels(IReadOnlyList<LinkChannelInfo> channels)
        {
            _channelNames.Clear();
            if (channelRoot == null || channelPrefab == null) return;
            while (_channels.Count < channels.Count)
            {
                Renderer r = Instantiate(channelPrefab, channelRoot);
                r.gameObject.SetActive(true);
                _channels.Add(r);
            }
            float start = -(channels.Count - 1) * channelSpacing * 0.5f;
            for (int i = 0; i < _channels.Count; i++)
            {
                bool used = i < channels.Count;
                _channels[i].gameObject.SetActive(used);
                if (!used) continue;
                LinkChannelInfo c = channels[i];
                _channelNames.Add(c.Name);
                _channels[i].name = c.Name;
                _channels[i].transform.localPosition = new Vector3(start + i * channelSpacing, 0f, 0f);
                Colour(_channels[i], AccessColour(c), c.Wanted || c.Streams > 0 ? 1.2f : 0.25f);
                // A label under the marker, when the prefab has one.
                TextMesh name = _channels[i].GetComponentInChildren<TextMesh>(true);
                if (name != null) name.text = c.Streams > 0 ? $"{c.Name}\n{c.Access} · {c.Streams}" : $"{c.Name}\n{c.Access}";
            }
        }

        /// <summary>Where a channel's marker is, or the body when it has none of that name.</summary>
        public Vector3 ChannelPosition(string channel)
        {
            int i = _channelNames.IndexOf(channel);
            if (i >= 0 && i < _channels.Count) return _channels[i].transform.position;
            return body != null ? body.transform.position : transform.position;
        }

        private void Colour(Renderer r, Color c, float glow)
        {
            if (r == null) return;
            _block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetColor(BaseColor, c * 0.6f);
            _block.SetColor(EmissionColor, c * glow);
            r.SetPropertyBlock(_block);
        }
    }
}
