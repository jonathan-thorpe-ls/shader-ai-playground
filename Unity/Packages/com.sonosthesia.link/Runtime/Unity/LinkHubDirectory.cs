using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Link
{
    /// <summary>
    /// The hub seen from a scene (plan §5.5): the hub, its peers with their descriptions and
    /// channels, the routes and the note outputs, read from <c>hub/state</c> through the
    /// connection found in its parents. A model with no visuals; the panel and the objects read
    /// it. It changes nothing on the hub.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Link/Link Hub Directory")]
    public sealed class LinkHubDirectory : MonoBehaviour
    {
        [Tooltip("The connection; the first above this object when empty.")]
        [SerializeField] private LinkConnection connection;

        private LinkHubView _view;
        private LinkClient _client;

        /// <summary>The model; null while the component is disabled or has no connection.</summary>
        public LinkHubView View => _view;

        public LinkConnection Connection => LinkConnection.Find(this, connection);

        public bool IsCurrent => _view != null && _view.IsCurrent;
        public int Revision => _view?.Revision ?? 0;
        public IReadOnlyList<LinkPeerInfo> Peers => _view != null ? _view.Peers : Array.Empty<LinkPeerInfo>();
        public IReadOnlyList<LinkRouteInfo> Routes => _view != null ? _view.Routes : Array.Empty<LinkRouteInfo>();
        public IReadOnlyList<LinkNoteOutputInfo> NoteOutputs => _view != null ? _view.NoteOutputs : Array.Empty<LinkNoteOutputInfo>();

        /// <summary>Raised on the main thread when the lists were made again.</summary>
        public event Action<LinkHubDirectory> Changed;

        /// <summary>Sets the connection; for builders and tests.</summary>
        public void Configure(LinkConnection link)
        {
            connection = link;
            if (isActiveAndEnabled) Subscribe();
        }

        private void OnEnable() => Subscribe();

        private void OnDisable() => Unsubscribe();

        private void Update()
        {
            // A connection whose client was made after this component was enabled.
            LinkConnection c = Connection;
            if (_view == null && c != null) Subscribe();
        }

        private void Subscribe()
        {
            Unsubscribe();
            LinkConnection c = Connection;
            if (c == null) return;
            _client = c.Client;
            _view = new LinkHubView(_client);
            _view.Changed += OnChanged;
        }

        private void Unsubscribe()
        {
            if (_view == null) return;
            _view.Changed -= OnChanged;
            _view.Dispose();
            _view = null;
            _client = null;
        }

        private void OnChanged(LinkHubView view) => Changed?.Invoke(this);
    }
}
