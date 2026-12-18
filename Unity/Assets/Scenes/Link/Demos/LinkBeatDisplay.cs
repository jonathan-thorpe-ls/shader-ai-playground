using System.Globalization;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Musical time shown (scene 5): one lamp per beat of the bar in the signature's units, the
    /// current one lit, a hand that goes round once a bar, the bar and beat, the tempo and the
    /// signature, and the next change already announced with the seconds left before it. Reads a
    /// <see cref="LinkClock"/>, which runs earlier in the frame.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Beat Display")]
    public sealed class LinkBeatDisplay : MonoBehaviour
    {
        [SerializeField] private LinkClock clock;
        [SerializeField] private Renderer[] lamps = System.Array.Empty<Renderer>();
        [SerializeField] private Transform hand;
        [SerializeField] private TextMesh position;
        [SerializeField] private TextMesh tempo;
        [SerializeField] private TextMesh next;
        [SerializeField] private Color dark = new(0.08f, 0.08f, 0.1f);
        [SerializeField] private Color lit = new(0.4f, 1f, 0.5f);
        [SerializeField] private Color downbeat = new(1f, 0.8f, 0.3f);
        [Tooltip("Seconds a beat's flash takes to fade.")]
        [SerializeField] private float flash = 0.3f;

        private MaterialPropertyBlock _block;
        private float _flash;
        private long _bar = long.MinValue;
        private int _beat = -1;

        /// <summary>The lamps in use (the signature's numerator), and the one lit: for tests.</summary>
        public int ShownLamps { get; private set; }
        public int LitLamp { get; private set; } = -1;
        public string PositionText => position != null ? position.text : string.Empty;
        public string TempoText => tempo != null ? tempo.text : string.Empty;
        public string NextText => next != null ? next.text : string.Empty;
        /// <summary>The hand's angle, clockwise from the top, in degrees: 360 a bar.</summary>
        public float HandAngle { get; private set; }

        public void Configure(LinkClock source, Renderer[] beatLamps, Transform barHand, TextMesh positionText, TextMesh tempoText, TextMesh nextText)
        {
            clock = source;
            lamps = beatLamps;
            hand = barHand;
            position = positionText;
            tempo = tempoText;
            next = nextText;
        }

        private void Update() => Refresh(Time.deltaTime);

        /// <summary>Shows the clock as it was last evaluated (tests evaluate it, then call this).</summary>
        public void Refresh(float deltaTime)
        {
            _block ??= new MaterialPropertyBlock();
            CultureInfo c = CultureInfo.InvariantCulture;
            if (clock == null || !clock.HasTime)
            {
                ShownLamps = 0;
                LitLamp = -1;
                foreach (Renderer r in lamps) LinkDemoGlow.Set(r, _block, dark, lit, 0f);
                Set(position, "Waiting for the time of " + (clock != null ? clock.Feed : "a time feed"));
                Set(tempo, "");
                Set(next, "");
                return;
            }
            ShownLamps = Mathf.Clamp(clock.Numerator, 1, lamps.Length);
            int beat = Mathf.Clamp(clock.BeatInBar, 0, ShownLamps - 1);
            if (clock.Playing && (beat != _beat || clock.Bar != _bar)) _flash = 1f;
            _beat = beat;
            _bar = clock.Bar;
            _flash = Mathf.Max(0f, _flash - (flash > 0f ? deltaTime / flash : 1f));
            LitLamp = clock.Playing ? beat : -1;
            for (int i = 0; i < lamps.Length; i++)
            {
                if (lamps[i] == null) continue;
                bool shown = i < ShownLamps;
                lamps[i].enabled = shown;
                if (!shown) continue;
                float level = i == LitLamp ? 0.5f + 0.5f * _flash : 0.08f;
                LinkDemoGlow.Set(lamps[i], _block, dark, i == 0 ? downbeat : lit, level);
            }
            double length = clock.Segment.BarLength;
            HandAngle = length > 0 ? (float)(360.0 * clock.PositionInBar / length) : 0f;
            if (hand != null) hand.localRotation = Quaternion.Euler(0f, 0f, -HandAngle);
            Set(position, $"Bar {(clock.Bar + 1).ToString(c)}   beat {(beat + 1).ToString(c)}" + (clock.Playing ? "" : "   (stopped)"));
            Set(tempo, $"{clock.Tempo.ToString("0.0", c)} quarter notes a minute, {clock.Numerator.ToString(c)}/{clock.Denominator.ToString(c)}");
            if (!clock.HasNext) Set(next, "No change announced");
            else
            {
                LinkSegment n = clock.Next;
                double seconds = (n.Time - clock.HubTime) / 1e6;
                string bar = (n.BarAt(n.Beat) + 1).ToString(c);
                Set(next, n.Jump
                    ? $"In {seconds.ToString("0.0", c)} s: back to bar {bar} (a jump)"
                    : $"In {seconds.ToString("0.0", c)} s, at bar {bar}: {n.Tempo.ToString("0.0", c)}, {n.Numerator.ToString(c)}/{n.Denominator.ToString(c)}");
            }
        }

        private static void Set(TextMesh mesh, string text)
        {
            if (mesh != null && mesh.text != text) mesh.text = text;
        }
    }
}
