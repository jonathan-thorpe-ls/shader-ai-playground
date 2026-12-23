using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// A component's hold on a channel name (Design §8): resolved through the hubs once, and
    /// again only when <see cref="ControlChannelHub.Version"/> or the name changes, so a frame
    /// costs one integer comparison (invariant 4). A name that does not resolve is reported on
    /// the component (<see cref="Problem"/>) and on the hub it reached, once.
    /// </summary>
    public sealed class ChannelBinding
    {
        private int _version = int.MinValue;
        private string _name;

        public ControlChannel Channel { get; private set; }
        /// <summary>The hub that declares the channel; on failure, the hub that was reached, if any.</summary>
        public ControlChannelHub Hub { get; private set; }
        /// <summary>Why the name does not resolve; null when it does.</summary>
        public string Problem { get; private set; }
        public bool IsBound => Channel != null;

        /// <summary>Resolves again if anything changed; returns true when <see cref="Channel"/> changed.</summary>
        public bool Refresh(Component owner, string channelName)
        {
            if (_version == ControlChannelHub.Version && string.Equals(_name, channelName))
                return false;
            _version = ControlChannelHub.Version;
            _name = channelName;
            ControlChannel previous = Channel;
            ControlChannel channel = null;
            ControlChannelHub hub = null;
            if (owner != null && ControlChannelHub.TryFind(owner.transform, channelName, out channel, out hub))
            {
                Channel = channel;
                Hub = hub;
                Problem = null;
            }
            else
            {
                Channel = null;
                Hub = hub;
                Problem = string.IsNullOrWhiteSpace(channelName)
                    ? "No channel name."
                    : hub == null
                        ? $"Channel '{channelName}': no hub on this object or above it, and no scene default hub."
                        : $"Channel '{channelName}' is not declared by '{hub.name}' (declared: {hub.DeclaredNames()}).";
                if (hub != null && !string.IsNullOrWhiteSpace(channelName))
                    hub.ReportMissing(channelName, owner);
            }
            return !ReferenceEquals(previous, Channel);
        }

        /// <summary>Forgets the channel; the next <see cref="Refresh"/> resolves again.</summary>
        public void Clear()
        {
            Channel = null;
            Hub = null;
            Problem = null;
            _version = int.MinValue;
        }
    }
}
