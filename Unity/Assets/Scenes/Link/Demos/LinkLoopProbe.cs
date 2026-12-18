using Sonosthesia.Midi;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// The loop delay of Design §7 (scene 7): a note sent to a hub's MIDI output that a loopback
    /// port carries back to one of its inputs. Every <see cref="Interval"/> seconds it sends a
    /// short note on its channel, a different key each time, stamped with the hub clock; when the
    /// note comes back, its stamp at the hub's input minus the time it was sent is one sample.
    /// That covers the way to the hub, the output port, the loopback driver and the input port,
    /// and not the way back to the client. Allocates nothing once made.
    /// </summary>
    [DefaultExecutionOrder(50)]
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Loop Probe")]
    public sealed class LinkLoopProbe : MonoBehaviour
    {
        [Tooltip("The output to the loopback port: midi/out/<port>.")]
        [SerializeField] private LinkMidiOutput output;
        [Tooltip("The input from the loopback port: midi/in/<port>.")]
        [SerializeField] private LinkMidiInput input;
        [SerializeField] private float interval = 0.25f;
        [Tooltip("The MIDI channel of the probe's notes, 0 to 15.")]
        [SerializeField] private int channel = 15;

        private readonly long[] _sentAt = new long[128];
        private readonly LinkDelaySamples _samples = new(1024);
        private int _key;
        private float _wait;

        public float Interval => interval;
        public long Sent { get; private set; }
        public long Returned { get; private set; }
        public LinkMidiOutput Output => output;
        public LinkMidiInput Input => input;

        /// <summary>True when the probe's output has a feed that is on.</summary>
        public bool HasLoop => output != null && output.Output != null && output.Output.IsOpen;

        /// <summary>The median, 99th percentile and worst of the last samples (up to 1024).</summary>
        public LinkDelaySummary Summary() => _samples.Summarise(false);

        public void Configure(LinkMidiOutput to, LinkMidiInput from, float seconds = 0.25f)
        {
            output = to;
            input = from;
            interval = seconds;
        }

        private void Update() => Tick(Time.unscaledDeltaTime);

        /// <summary>Reads what came back this frame, then sends a probe when one is due (tests call it).</summary>
        public void Tick(float deltaTime)
        {
            if (input != null)
            {
                foreach (TimedMidiMessage m in input.Messages)
                {
                    MidiMessage message = m.Message;
                    if (message.Kind != MidiMessageKind.NoteOn || message.Channel != channel || message.Velocity == 0) continue;
                    long sent = _sentAt[message.Key];
                    if (sent == 0) continue;
                    _sentAt[message.Key] = 0;
                    _samples.Add(m.Time - sent);
                    Returned++;
                }
            }
            _wait -= deltaTime;
            if (_wait > 0f || output == null || output.Output == null) return;
            _wait = interval;
            LinkEventsOutput o = output.Output;
            if (!o.IsOpen) return;
            int key = _key;
            _key = (_key + 1) % 128;
            long now = o.Clock.Now;
            o.Send(new TimedMidiMessage(now, MidiMessage.NoteOn(channel, key, 1)));
            o.Send(new TimedMidiMessage(now, MidiMessage.NoteOff(channel, key)));
            _sentAt[key] = now == 0 ? 1 : now;
            Sent++;
        }
    }
}
