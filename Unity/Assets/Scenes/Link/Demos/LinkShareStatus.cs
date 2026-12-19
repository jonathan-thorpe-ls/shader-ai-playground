using System.Globalization;
using System.Text;
using Sonosthesia.Link.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Phase 3 scene 2: what the hub asks of each shared channel and what went each way: shared
    /// or not and why, wanted or not, the rate, the fields asked, streams and sets sent, streams
    /// the hub wrote. Twice a second; allocates when its text changes.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Share Status")]
    public sealed class LinkShareStatus : MonoBehaviour
    {
        [SerializeField] private LinkChannelShares shares;
        [SerializeField] private TextMesh text;
        [SerializeField] private float interval = 0.5f;

        private readonly StringBuilder _builder = new();
        private float _next;

        public string Text => text != null ? text.text : string.Empty;

        public void Configure(LinkChannelShares channelShares, TextMesh label)
        {
            shares = channelShares;
            text = label;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            Refresh();
        }

        /// <summary>Writes the text now (tests call it).</summary>
        public void Refresh()
        {
            if (shares == null || text == null) return;
            CultureInfo c = CultureInfo.InvariantCulture;
            _builder.Clear();
            for (int i = 0; i < shares.Count; i++)
            {
                LinkChannelShares.Row row = shares.Rows[i];
                LinkChannelShare s = shares.ShareAt(i);
                _builder.Append(row.channel).Append(" (").Append(row.access.ToString().ToLowerInvariant()).Append("): ");
                string problem = shares.ProblemAt(i);
                if (!string.IsNullOrEmpty(problem)) _builder.Append(problem);
                else if (s == null || !s.Feed.IsShared) _builder.Append("not shared yet");
                else
                {
                    _builder.Append(s.Feed.FeedName);
                    if (s.IsReadable)
                    {
                        if (!s.Wanted) _builder.Append(", not wanted: nothing is sent until a route reads it");
                        else
                        {
                            _builder.Append(", wanted at ").Append(s.Feed.Rate.ToString(c)).Append("/s, ");
                            int asked = 0, fields = s.Description.Fields.Count;
                            for (int f = 0; f < fields; f++)
                                if (s.Feed.Asks(f)) asked++;
                            if (asked > 8) _builder.Append(asked.ToString(c)).Append(" fields of ").Append(fields.ToString(c));
                            else
                            {
                                _builder.Append("fields");
                                for (int f = 0; f < fields; f++)
                                    if (s.Feed.Asks(f)) _builder.Append(' ').Append(s.Description.Fields[f].Name);
                            }
                            _builder.Append("; sent ").Append(s.BegunOut.ToString(c)).Append(" streams, ").Append(s.SetsOut.ToString(c)).Append(" sets");
                        }
                    }
                    if (s.IsWritable)
                        _builder.Append("; the hub wrote ").Append(s.BegunIn.ToString(c)).Append(" streams, ").Append(s.StreamsIn.ToString(c)).Append(" now");
                }
                _builder.Append('\n');
            }
            string next = _builder.ToString();
            if (next != text.text) text.text = next;
        }
    }
}
