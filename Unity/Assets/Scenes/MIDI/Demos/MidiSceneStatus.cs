using System.Text;
using UnityEngine;

namespace Sonosthesia.Midi.Demos
{
    /// <summary>
    /// The caption of a scene and, twice a second in Play Mode, where its MIDI comes from and goes
    /// to: the input chosen, the port's state, what was sent. Makes its text again only when a
    /// number changed.
    /// </summary>
    [AddComponentMenu("Sonosthesia/MIDI/Demos/MIDI Scene Status")]
    public sealed class MidiSceneStatus : MonoBehaviour
    {
        [TextArea] [SerializeField] private string caption = "";
        [SerializeField] private TextMesh text;
        [SerializeField] private MidiInputComponent input;
        [SerializeField] private Ports.MidiPortInput portInput;
        [SerializeField] private MidiOutputMonitor monitor;
        [SerializeField] private Ports.MidiPortOutput portOutput;
        [SerializeField] private float interval = 0.5f;

        private readonly StringBuilder _builder = new();
        private float _next;
        private long _signature = long.MinValue;

        public string Caption => caption;

        public void Configure(string sceneCaption, TextMesh label, MidiInputComponent source, Ports.MidiPortInput port,
            MidiOutputMonitor sent, Ports.MidiPortOutput portOut)
        {
            caption = sceneCaption;
            text = label;
            input = source;
            portInput = port;
            monitor = sent;
            portOutput = portOut;
            if (text != null) text.text = caption;
        }

        private void Update()
        {
            if (text == null || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            long signature = 17;
            if (input != null) signature = signature * 31 + input.Gathered + (input.IsAvailable ? 1 : 0) * 7919 + input.InputName.Length;
            if (portInput != null) signature = signature * 31 + (portInput.OpenPort?.Length ?? -1) + (portInput.Problem?.Length ?? 0) * 13;
            if (monitor != null) signature = signature * 31 + monitor.Total;
            if (portOutput != null) signature = signature * 31 + (portOutput.OpenPort?.Length ?? -1) + portOutput.Sent;
            if (signature == _signature) return;
            _signature = signature;

            _builder.Clear();
            _builder.Append(caption);
            if (input != null)
                _builder.Append("\nIn: ").Append(input.InputName).Append(" (").Append(input.Gathered).Append(" messages)");
            if (portInput != null)
                _builder.Append("\nPort in: ").Append(portInput.OpenPort ?? portInput.Problem ?? "none chosen (set Port Name, * for the first)");
            if (monitor != null)
                _builder.Append("\nSent: ").Append(monitor.Total).Append(" messages, ").Append(monitor.Sounding).Append(" notes sounding");
            if (portOutput != null)
                _builder.Append("\nPort out: ").Append(portOutput.OpenPort ?? portOutput.Problem ?? "none chosen (set Port Name, * for the first)");
            text.text = _builder.ToString();
        }
    }
}
