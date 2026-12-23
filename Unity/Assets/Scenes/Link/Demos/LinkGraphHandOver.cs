using Sonosthesia.Link.Channels;
using Sonosthesia.Link.Graph;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Gives a scene's graph to the hub when the hub asks for it (Link Phase 4 scenes): while no route
    /// of the hub reads the map's source channel, the scene works the graph itself with its
    /// <see cref="LinkGraphMap"/>; once one does (the scene's hub session loaded, so the hub works
    /// the same graph file and writes the destination channel, shared writable), the map is
    /// switched off, so that only one of the two writes. The scene plays by itself when opened,
    /// and the same when its session is loaded.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Graph Hand Over")]
    public sealed class LinkGraphHandOver : MonoBehaviour
    {
        [SerializeField] private LinkGraphMap map;
        [SerializeField] private LinkChannelShares shares;
        [Tooltip("The shared channel the map reads; when a route of the hub reads it, the hub works the graph.")]
        [SerializeField] private string source = "";
        [Tooltip("Optional: a label that says who works the graph.")]
        [SerializeField] private TextMesh label;

        private bool _shown, _shownHub;

        public LinkGraphMap Map => map;
        public string Source => source;

        /// <summary>True while a route of the hub reads the source, and the map is off.</summary>
        public bool HubWorks { get; private set; }

        public void Configure(LinkGraphMap graphMap, LinkChannelShares channelShares, string sourceChannel, TextMesh text = null)
        {
            map = graphMap;
            shares = channelShares;
            source = sourceChannel;
            label = text;
            _shown = false;
        }

        private void Update() => Refresh();

        public void Refresh()
        {
            if (map == null) return;
            LinkChannelShare share = shares != null ? shares.Find(source) : null;
            HubWorks = share != null && share.Wanted;
            if (map.enabled == HubWorks) map.enabled = !HubWorks;
            if (label != null && (!_shown || _shownHub != HubWorks))
            {
                label.text = Line();
                _shown = true;
                _shownHub = HubWorks;
            }
        }

        /// <summary>A line for a scene's caption: who works the graph now.</summary>
        public string Line() =>
            HubWorks ? $"the hub works the graph of {source} (a route reads it), the scene's map is off"
                     : $"the scene works the graph of {source} (no route of the hub reads it)";
    }
}
