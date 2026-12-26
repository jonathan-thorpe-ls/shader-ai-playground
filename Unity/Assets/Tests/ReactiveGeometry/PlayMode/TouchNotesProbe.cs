using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.ProcGeo.Channels;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.PlayModeTests
{
    /// <summary>
    /// What a Phase 9 scene that sounds must do when played (plan §5.9): touches begun are at
    /// least the strikes less those lost; streams begun are the touches begun less those filtered
    /// (and those still waiting for their time); notes were sent, each at a pitch of the scene's
    /// scales; in <c>04_ProbePad</c> nothing was lost and each touch gave one note. The pitches are
    /// read off the gesture channels, as the Virtual Instrument's tests read them.
    /// </summary>
    internal sealed class TouchNotesProbe : IChannelListener
    {
        private readonly List<(ControlChannel Channel, int Offset)> _channels = new();
        private readonly List<float> _pitches = new();
        /// <summary>Energy, hardness and brightness of each gesture, by its pitch.</summary>
        private readonly Dictionary<float, List<Vector3>> _shapes = new();
        private readonly SurfaceTouchSource[] _sources;
        private readonly ImpulseRecorder _impulses = new();

        /// <summary>The impulse of every touch the surfaces deliver, filtered or not.</summary>
        private sealed class ImpulseRecorder : IContactTouchListener
        {
            public readonly List<float> Values = new();
            public void TouchBegan(in ContactTouch touch) => Values.Add(Mathf.Abs(touch.Impulse));
            public void TouchChanged(in ContactTouch touch) { }
            public void TouchEnded(in ContactTouch touch, ContactTouchEnd reason) { }
        }
        private readonly VoicePlayer[] _voices;

        public TouchNotesProbe()
        {
            _sources = Object.FindObjectsByType<SurfaceTouchSource>();
            _voices = Object.FindObjectsByType<VoicePlayer>();
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            Assert.That(hub, Is.Not.Null, "the hub");
            Assert.That(_sources, Is.Not.Empty, "touch sources");
            Assert.That(_voices, Has.Length.EqualTo(_sources.Length), "voices per source");
            foreach (SurfaceTouchSource source in _sources)
                source.Surface.AddTouchListener(_impulses);
            foreach (GestureMap map in Object.FindObjectsByType<GestureMap>())
            {
                Assert.That(hub.TryGetChannel(map.Output, out ControlChannel gestures), Is.True, map.Output);
                gestures.AddListener(this);
                _channels.Add((gestures, (int)GestureField.Pitch));
            }
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            foreach ((ControlChannel c, int offset) in _channels)
                if (c == channel)
                {
                    System.ReadOnlySpan<float> values = channel.Values(strand);
                    float pitch = values[offset];
                    _pitches.Add(pitch);
                    float key = Mathf.Round(pitch);
                    if (!_shapes.TryGetValue(key, out List<Vector3> list)) _shapes[key] = list = new List<Vector3>();
                    list.Add(new Vector3(values[(int)GestureField.Energy], values[(int)GestureField.Hardness], values[(int)GestureField.Brightness]));
                }
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
        void IChannelListener.OnFree(ControlChannel channel, int strand) { }
        void IChannelListener.OnStepped(ControlChannel channel) { }

        /// <summary>Checks the counters and the pitches, and returns them as a line for the report.</summary>
        /// <summary>
        /// Writes the readings with <paramref name="write"/> (so that a failure leaves them), then
        /// checks the counters and the pitches.
        /// </summary>
        public void Check(string scene, IReadOnlyDictionary<string, uint> strikesByHost, System.Action<string> write)
        {
            foreach ((ControlChannel c, _) in _channels) c.RemoveListener(this);
            foreach (SurfaceTouchSource source in _sources)
                if (source.Surface != null) source.Surface.RemoveTouchListener(_impulses);
            HashSet<float> scale = new();
            List<string> parts = new();
            long notes = _voices.Sum(v => v.VoicesBegun);
            long notPlayed = _voices.Sum(v => v.VoicesNotPlayed);
            long sourceBegun = _sources.Sum(source => source.Begun);
            foreach (SurfaceTouchSource source in _sources)
            {
                foreach (float note in source.Pitch.Scale) scale.Add(Mathf.Round(note * 1000f) / 1000f);
                ContactTouchCounters touches = source.Surface.TouchCounters;
                string host = source.Surface.name;
                uint strikes = strikesByHost.TryGetValue(host, out uint s) ? s : 0;
                parts.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0}: strikes {1}, touches {2} begun {3} lost, streams {4} begun {5} filtered {6} late {7} pending, last age {8:0.0} ms ({9} frames)",
                    host, strikes, touches.Begun, touches.Lost, source.Begun, source.Filtered, source.Late, source.PendingCount,
                    touches.LastAgeMilliseconds, touches.LastAgeFrames));
            }
            if (_impulses.Values.Count > 0)
            {
                float[] sorted = _impulses.Values.OrderBy(v => v).ToArray();
                float At(double q) => sorted[Mathf.Clamp((int)(q * sorted.Length), 0, sorted.Length - 1)];
                parts.Add(string.Format(CultureInfo.InvariantCulture, "impulses of {0} touches: median {1:0.###}, 90% {2:0.###}, 99% {3:0.###}, largest {4:0.###}",
                    sorted.Length, At(0.5), At(0.9), At(0.99), sorted[^1]));
            }
            ProbePadBeat beat = Object.FindAnyObjectByType<ProbePadBeat>();
            if (beat != null) parts.Add($"beats {beat.Beats}");
            parts.Add($"notes {notes}, not played {notPlayed}, pitches heard {string.Join(" ", _pitches.Distinct().OrderBy(p => p).Select(p => p.ToString("0.##", CultureInfo.InvariantCulture)))}");
            foreach (KeyValuePair<float, List<Vector3>> shape in _shapes.OrderByDescending(p => p.Key))
            {
                Vector3 mean = shape.Value.Aggregate(Vector3.zero, (a, b) => a + b) / shape.Value.Count;
                parts.Add(string.Format(CultureInfo.InvariantCulture, "at {0}: {1} gestures, energy {2:0.###}, hardness {3:0.###}, brightness {4:0.###}",
                    shape.Key, shape.Value.Count, mean.x, mean.y, mean.z));
            }
            write(string.Join("; ", parts));

            foreach (SurfaceTouchSource source in _sources)
            {
                Assert.That(source.Problem, Is.Null, $"{source.name}: problem");
                ContactTouchCounters touches = source.Surface.TouchCounters;
                string host = source.Surface.name;
                uint strikes = strikesByHost.TryGetValue(host, out uint s) ? s : 0;
                Assert.That(touches.Begun, Is.GreaterThan(0), $"{host}: touches");
                // The strike counter is read at once at the end; the touches of the last frame or two
                // are still on their way back (their age, two frames): allow a twentieth, at least two.
                long inFlight = System.Math.Max(2, strikes / 20);
                Assert.That(touches.Begun + touches.Lost, Is.GreaterThanOrEqualTo(strikes - inFlight), $"{host}: touches begun and lost against strikes");
                long expected = touches.Begun - source.Filtered;
                Assert.That(source.Begun, Is.InRange(expected - source.PendingCount - 1, expected), $"{host}: streams begun against touches less those filtered");
                Assert.That(source.Dropped + source.Refused, Is.Zero, $"{host}: streams dropped or refused");
                if (scene.EndsWith("04_ProbePad"))
                    Assert.That(touches.Lost, Is.Zero, $"{host}: nothing lost under the probe");
            }
            Assert.That(notes, Is.GreaterThan(0), "notes sent");
            Assert.That(_pitches, Is.Not.Empty, "gestures heard");
            foreach (float pitch in _pitches)
                Assert.That(scale.Contains(Mathf.Round(pitch * 1000f) / 1000f), Is.True, $"pitch {pitch} is in the scene's scales ({string.Join(" ", scale.OrderBy(p => p))})");
            if (scene.EndsWith("04_ProbePad"))
                Assert.That(notes, Is.InRange(sourceBegun - 1, sourceBegun), "each touch of the probe gave one note");
        }

        /// <summary>
        /// In <c>03_TouchPropertiesHeard</c>, a note per kind of sphere (By set): the small hard light
        /// one the highest, the large soft heavy one the lowest. They must differ as §5.7 says, in
        /// the gestures. Called after the report is written, so a failure leaves the readings.
        /// </summary>
        public void CheckKinds()
        {
            Vector3 Mean(float key)
            {
                Assert.That(_shapes.ContainsKey(key), Is.True, $"gestures at {key}");
                return _shapes[key].Aggregate(Vector3.zero, (a, b) => a + b) / _shapes[key].Count;
                }
                Vector3 small = Mean(76f), large = Mean(64f);
                Assert.That(small.y, Is.GreaterThan(large.y + 0.2f), "the small hard sphere is the harder");
                Assert.That(small.z, Is.GreaterThan(large.z + 0.2f), "the small sphere is the brighter");
                Assert.That(large.x, Is.GreaterThan(small.x + 0.1f), "the heavy sphere is the louder");
        }
    }
}
