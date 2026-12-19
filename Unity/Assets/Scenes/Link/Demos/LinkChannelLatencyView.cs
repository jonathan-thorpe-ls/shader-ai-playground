using System.Globalization;
using Sonosthesia.Link.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// The delays of a channel through the hub (Link Phase 3 scene <c>7 Channel Latency</c>), one
    /// row each, drawn as <see cref="LinkLatencyView"/> draws Phase 1's: a bar to the median, a
    /// mark at the 99th percentile and one at the worst, on a scale of logarithms from 10 µs to
    /// 100 ms, with the numbers. The rows are the client's round trip to the hub; a stream that
    /// comes back through a route, its age when its frame arrived and when the share began it in
    /// the channel (its last 1024); and the hub's own figure for a contact to its bytes, from the
    /// note output named in <c>hub/state</c> (its last 512). Refreshed twice a second.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Channel Latency View")]
    public sealed class LinkChannelLatencyView : MonoBehaviour
    {
        public const int Rows = 4;
        public static readonly string[] RowNames = { "Round trip", "Route back, at arrival", "Route back, applied", "Contact to bytes (hub)" };

        [SerializeField] private LinkConnection connection;
        [SerializeField] private LinkChannelShares shares;
        [Tooltip("The writable channel a route writes back.")]
        [SerializeField] private string echoChannel = "echo";
        [SerializeField] private LinkHubDirectory directory;
        [Tooltip("The note output of the hub session whose delay the last row shows.")]
        [SerializeField] private string noteOutput = "notes";
        [SerializeField] private Transform[] medians = new Transform[Rows];
        [SerializeField] private Transform[] p99s = new Transform[Rows];
        [SerializeField] private Transform[] worsts = new Transform[Rows];
        [SerializeField] private TextMesh[] values = new TextMesh[Rows];
        [Tooltip("The length of the scale, from 10 µs to 100 ms.")]
        [SerializeField] private float width = 10f;
        [SerializeField] private float interval = 0.5f;

        private readonly LinkDelaySummary[] _shown = new LinkDelaySummary[Rows];
        private float _next;

        public LinkDelaySummary Shown(int row) => _shown[row];
        public string ValueText(int row) => values[row] != null ? values[row].text : string.Empty;

        public void Configure(LinkConnection link, LinkChannelShares channelShares, string echo, LinkHubDirectory hubDirectory, string output,
            Transform[] medianBars, Transform[] p99Marks, Transform[] worstMarks, TextMesh[] valueTexts, float scaleWidth)
        {
            connection = link;
            shares = channelShares;
            echoChannel = echo;
            directory = hubDirectory;
            noteOutput = output;
            medians = medianBars;
            p99s = p99Marks;
            worsts = worstMarks;
            values = valueTexts;
            width = scaleWidth;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            Refresh();
        }

        /// <summary>Shows the last summaries now (tests call it).</summary>
        public void Refresh()
        {
            LinkConnection link = LinkConnection.Find(this, connection);
            LinkClient client = link != null ? link.Client : null;
            LinkChannelShare echo = shares != null ? shares.Find(echoChannel) : null;
            LinkNoteOutputInfo output = null;
            if (directory != null)
                foreach (LinkNoteOutputInfo o in directory.NoteOutputs)
                    if (o.Name == noteOutput) { output = o; break; }

            _shown[0] = client?.LastRoundTrip ?? default;
            _shown[1] = echo != null ? echo.ArrivalAges.Summarise(false) : default;
            _shown[2] = echo != null ? echo.ApplicationAges.Summarise(false) : default;
            _shown[3] = output != null && output.DelayCount > 0
                ? new LinkDelaySummary { Count = (int)output.DelayCount, Median = output.DelayMedian, P99 = output.DelayP99, Worst = output.DelayWorst }
                : default;
            CultureInfo c = CultureInfo.InvariantCulture;
            for (int i = 0; i < Rows; i++)
            {
                LinkDelaySummary s = _shown[i];
                bool any = s.Count > 0;
                Place(i < medians.Length ? medians[i] : null, any, s.Median, true);
                Place(i < p99s.Length ? p99s[i] : null, any, s.P99, false);
                Place(i < worsts.Length ? worsts[i] : null, any, s.Worst, false);
                string text;
                if (any)
                    text = $"{(s.Median / 1000.0).ToString("0.000", c)} ms median, {(s.P99 / 1000.0).ToString("0.000", c)} p99, {(s.Worst / 1000.0).ToString("0.000", c)} worst ({s.Count.ToString(c)})";
                else if (client == null || !client.IsConnected)
                    text = "not connected";
                else if (i == 0)
                    text = "no sample in the last second";
                else if (i < 3)
                    text = echo == null ? $"no channel '{echoChannel}' shared"
                        : "nothing back: load the session beside this scene, whose route writes it";
                else
                    text = output == null ? $"no note output '{noteOutput}': load the session beside this scene" : "no note yet";
                if (i < values.Length && values[i] != null && values[i].text != text) values[i].text = text;
            }
        }

        private void Place(Transform t, bool shown, long microseconds, bool bar)
        {
            if (t == null) return;
            if (t.gameObject.activeSelf != shown) t.gameObject.SetActive(shown);
            if (!shown) return;
            float x = LinkLatencyView.Position(microseconds) * width;
            Vector3 p = t.localPosition;
            if (bar)
            {
                Vector3 s = t.localScale;
                t.localScale = new Vector3(Mathf.Max(0.01f, x), s.y, s.z);
                t.localPosition = new Vector3(x * 0.5f, p.y, p.z);
            }
            else t.localPosition = new Vector3(x, p.y, p.z);
        }
    }
}
