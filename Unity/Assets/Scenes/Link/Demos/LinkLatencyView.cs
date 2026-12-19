using System.Globalization;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// The delays of Design §7 as the client measures them (scene 7), one row each: a bar to the
    /// median, a mark at the 99th percentile and one at the worst, on a scale of logarithms from
    /// 10 µs to 100 ms, with the numbers. The rows are the round trip, the age at arrival and
    /// when read (the client's last second), the command (its last second), the loop of a
    /// <see cref="LinkLoopProbe"/>, and a command to its effect told back, from a
    /// <see cref="LinkEffectProbe"/> (Phase 2 scene 4). Refreshed twice a second.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Latency View")]
    public sealed class LinkLatencyView : MonoBehaviour
    {
        public const int Rows = 6;
        public static readonly string[] RowNames = { "Round trip", "Age at arrival", "Age when read", "Command", "Loop", "Command to effect" };

        [SerializeField] private LinkConnection connection;
        [SerializeField] private LinkLoopProbe probe;
        [SerializeField] private LinkEffectProbe effect;
        [Tooltip("Per row: the bar to the median, scaled along x from its left end.")]
        [SerializeField] private Transform[] medians = new Transform[Rows];
        [SerializeField] private Transform[] p99s = new Transform[Rows];
        [SerializeField] private Transform[] worsts = new Transform[Rows];
        [SerializeField] private TextMesh[] values = new TextMesh[Rows];
        [Tooltip("The length of the scale, from 10 µs to 100 ms.")]
        [SerializeField] private float width = 10f;
        [SerializeField] private float interval = 0.5f;

        private readonly LinkDelaySummary[] _shown = new LinkDelaySummary[Rows];
        private float _next;

        /// <summary>Where a delay falls on the scale, from 0 (10 µs or less) to 1 (100 ms or more).</summary>
        public static float Position(double microseconds) => Mathf.Clamp01((float)((System.Math.Log10(System.Math.Max(microseconds, 10.0)) - 1.0) / 4.0));

        public LinkDelaySummary Shown(int row) => _shown[row];
        public string ValueText(int row) => values[row] != null ? values[row].text : string.Empty;

        public void Configure(LinkConnection link, LinkLoopProbe loop, Transform[] medianBars, Transform[] p99Marks, Transform[] worstMarks, TextMesh[] valueTexts, float scaleWidth,
            LinkEffectProbe effectProbe = null)
        {
            effect = effectProbe;
            connection = link;
            probe = loop;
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
            _shown[0] = client?.LastRoundTrip ?? default;
            _shown[1] = client?.LastArrival ?? default;
            _shown[2] = client?.LastApplication ?? default;
            _shown[3] = client?.LastCommand ?? default;
            _shown[4] = probe != null ? probe.Summary() : default;
            _shown[5] = effect != null ? effect.Summary() : default;
            CultureInfo c = CultureInfo.InvariantCulture;
            for (int i = 0; i < Rows; i++)
            {
                LinkDelaySummary s = _shown[i];
                bool any = s.Count > 0;
                Place(medians[i], any, s.Median, true);
                Place(p99s[i], any, s.P99, false);
                Place(worsts[i], any, s.Worst, false);
                string text;
                if (any)
                    text = $"{(s.Median / 1000.0).ToString("0.000", c)} ms median, {(s.P99 / 1000.0).ToString("0.000", c)} p99, {(s.Worst / 1000.0).ToString("0.000", c)} worst ({s.Count.ToString(c)})";
                else if (i == 4)
                    text = probe != null && probe.HasLoop ? "sending, nothing back yet: is the loopback port carrying it?" : "no loop: no output feed for the loopback port";
                else if (i == 5)
                    text = effect == null ? "no command to its effect in this scene"
                        : !effect.HasNode ? $"no node {effect.Path} in the state"
                        : effect.Probing ? "setting it, nothing told back yet" : "off";
                else if (i == 3)
                    text = "no command in the last second";
                else
                    text = client != null && client.IsConnected ? "no sample in the last second" : "not connected";
                if (values[i] != null && values[i].text != text) values[i].text = text;
            }
        }

        private void Place(Transform t, bool shown, long microseconds, bool bar)
        {
            if (t == null) return;
            if (t.gameObject.activeSelf != shown) t.gameObject.SetActive(shown);
            if (!shown) return;
            float x = Position(microseconds) * width;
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
