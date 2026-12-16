using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// A text in the corner of the Game view with the state of some channels: capacity, strands in
    /// use, live streams and the counters. The text is made again only when a number changed.
    /// </summary>
    public sealed class ChannelStatusOverlay : MonoBehaviour
    {
        private struct Shown
        {
            public int Capacity, InUse, Live;
            public ChannelCounters Counters;

            public bool Same(in Shown other) =>
                Capacity == other.Capacity && InUse == other.InUse && Live == other.Live &&
                Counters.Begun == other.Counters.Begun && Counters.Ended == other.Counters.Ended &&
                Counters.Refused == other.Counters.Refused && Counters.Stolen == other.Counters.Stolen &&
                Counters.Dropped == other.Counters.Dropped && Counters.TailsCut == other.Counters.TailsCut &&
                Counters.PeakInUse == other.Counters.PeakInUse;
        }

        [SerializeField] private string title = "";
        [SerializeField] private string[] channelNames = { "channel" };
        [SerializeField] private bool showCounters = true;
        [SerializeField] private float width = 640f;

        private ChannelBinding[] _bindings;
        private Shown[] _shown;
        private string[] _lines;
        private GUIStyle _style;

        public void Configure(string heading, bool counters, params string[] names)
        {
            title = heading;
            showCounters = counters;
            channelNames = names;
            _bindings = null;
        }

        /// <summary>The line shown for a channel.</summary>
        public static string LineOf(ControlChannel channel, bool counters)
        {
            if (channel == null) return "(not found)";
            ChannelCounters c = channel.Counters;
            string line = $"{channel.Name}: capacity {channel.Capacity} of {channel.MaximumCapacity}, {channel.InUse} in use, {channel.LiveCount} live";
            if (counters)
                line += $"  |  begun {c.Begun}, ended {c.Ended}, refused {c.Refused}, stolen {c.Stolen}, dropped {c.Dropped}, tails cut {c.TailsCut}, peak {c.PeakInUse}";
            return line;
        }

        private void LateUpdate()
        {
            if (_bindings == null || _bindings.Length != channelNames.Length)
            {
                _bindings = new ChannelBinding[channelNames.Length];
                for (int i = 0; i < _bindings.Length; i++) _bindings[i] = new ChannelBinding();
                _shown = new Shown[channelNames.Length];
                _lines = new string[channelNames.Length];
            }
            for (int i = 0; i < _bindings.Length; i++)
            {
                _bindings[i].Refresh(this, channelNames[i]);
                ControlChannel channel = _bindings[i].Channel;
                Shown now = channel == null
                    ? new Shown { Capacity = -1 }
                    : new Shown { Capacity = channel.Capacity, InUse = channel.InUse, Live = channel.LiveCount, Counters = channel.Counters };
                if (_lines[i] != null && now.Same(_shown[i])) continue;
                _shown[i] = now;
                _lines[i] = channel == null ? $"{channelNames[i]}: {_bindings[i].Problem}" : LineOf(channel, showCounters);
            }
        }

        private void OnGUI()
        {
            if (_lines == null) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = Color.white } };
            float y = 10f;
            if (!string.IsNullOrEmpty(title))
            {
                GUI.Label(new Rect(12f, y, width, 24f), title, _style);
                y += 26f;
            }
            for (int i = 0; i < _lines.Length; i++)
            {
                if (_lines[i] == null) continue;
                GUI.Label(new Rect(12f, y, width * 2f, 24f), _lines[i], _style);
                y += 24f;
            }
        }
    }
}
