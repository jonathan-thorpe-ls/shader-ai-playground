using System;
using UnityEngine;

namespace Sonosthesia.Link
{
    /// <summary>
    /// The part of a state feed that the scene subscribed to (Design §13.5): read a value by path,
    /// be told of changes, send commands. The mirror changes only when the hub sends the change.
    /// The frames are applied when the connection moves the client on, early in the frame.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Link/Link State Mirror")]
    public sealed class LinkStateMirror : MonoBehaviour
    {
        [Tooltip("The connection; the first above this object when empty.")]
        [SerializeField] private LinkConnection connection;

        [Tooltip("The state feed's name: live/state")]
        [SerializeField] private string feed = "live/state";

        [Tooltip("Path patterns of the part wanted (tracks/*/name, tracks/**); everything when empty.")]
        [SerializeField] private string[] paths = Array.Empty<string>();

        private LinkStateFeed _state;

        public string Feed
        {
            get => feed;
            set
            {
                if (feed == value) return;
                feed = value;
                if (isActiveAndEnabled) Resubscribe();
            }
        }

        public string[] Paths
        {
            get => paths;
            set
            {
                paths = value ?? Array.Empty<string>();
                if (isActiveAndEnabled) Resubscribe();
            }
        }

        /// <summary>The mirror itself; null while the component is disabled.</summary>
        public LinkStateFeed State => _state;

        public bool IsCurrent => _state != null && _state.IsCurrent;

        /// <summary>Raised when the mirror is made again (a change of feed or paths): listeners of the old one should move.</summary>
        public event Action<LinkStateMirror> Resubscribed;

        private void OnEnable() => Resubscribe();

        private void OnDisable()
        {
            _state?.Dispose();
            _state = null;
        }

        private void Resubscribe()
        {
            _state?.Dispose();
            _state = null;
            LinkConnection c = LinkConnection.Find(this, connection);
            if (c == null || string.IsNullOrEmpty(feed)) return;
            _state = c.Client.SubscribeState(feed, paths);
            Resubscribed?.Invoke(this);
        }

        public LinkStateNode Find(string path) => _state?.Find(path);

        public bool Set(string path, LinkValue value, Action<LinkCommandResult> done = null) => _state != null && _state.Set(path, value, done);

        public bool Call(string path, string action, Action<LinkCommandResult> done = null, params LinkValue[] arguments) =>
            _state != null && _state.Call(path, action, done, arguments);
    }
}
