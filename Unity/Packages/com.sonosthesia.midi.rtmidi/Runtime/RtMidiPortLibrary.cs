using System;
using System.Collections.Generic;
using RtMidi;

namespace Sonosthesia.Midi.Ports
{
    /// <summary>
    /// RtMidi's ports (Design §7). On Windows the classic MIDI interface gives a port to one
    /// handle at a time: opening a port that another program, or the synthesizer's
    /// <c>MidiSynthInput</c>, holds fails, and the component reports it (spike S2).
    /// </summary>
    public sealed class RtMidiPortLibrary : IMidiPortLibrary, IDisposable
    {
        private MidiIn _inputProbe;
        private MidiOut _outputProbe;

        /// <summary>Throws when the native plug-in is missing.</summary>
        public RtMidiPortLibrary()
        {
            _inputProbe = MidiIn.Create();
            _outputProbe = MidiOut.Create();
        }

        public int InputCount => _inputProbe?.PortCount ?? 0;

        public int OutputCount => _outputProbe?.PortCount ?? 0;

        public void ListInputs(List<string> names) => List(_inputProbe, names);

        public void ListOutputs(List<string> names) => List(_outputProbe, names);

        private static void List(MidiBase probe, List<string> names)
        {
            names.Clear();
            if (probe == null) return;
            int count = probe.PortCount;
            for (int i = 0; i < count; i++) names.Add(probe.GetPortName(i));
        }

        private static int IndexOf(MidiBase probe, string name)
        {
            int count = probe.PortCount;
            for (int i = 0; i < count; i++)
                if (probe.GetPortName(i) == name) return i;
            return -1;
        }

        private sealed class InputPort : IMidiInputPort
        {
            public string Name { get; set; }
            public MidiIn Input;

            public void Dispose()
            {
                if (Input == null) return;
                // Closing first stops the driver's callbacks before the callback bridge is freed.
                Input.ClosePort();
                Input.Dispose();
                Input = null;
            }
        }

        private sealed class OutputPort : IMidiOutputPort
        {
            public string Name { get; set; }
            public MidiOut Output;

            public bool Send(ReadOnlySpan<byte> bytes) => Output != null && Output.SendMessage(bytes) == 0;

            public void Dispose()
            {
                if (Output == null) return;
                Output.ClosePort();
                Output.Dispose();
                Output = null;
            }
        }

        public IMidiInputPort OpenInput(string name, MidiPortBytesHandler handler, out string problem)
        {
            problem = null;
            int index = _inputProbe != null ? IndexOf(_inputProbe, name) : -1;
            if (index < 0)
            {
                problem = $"No input port \"{name}\".";
                return null;
            }
            MidiIn input = MidiIn.Create();
            // The callback is set before the port opens, or RtMidi queues the first messages.
            input.MessageReceived = (time, data) => handler(data);
            input.OpenPort(index, "Sonosthesia MIDI");
            if (!input.IsOk)
            {
                problem = $"Could not open input \"{name}\": {input.Error}";
                input.Dispose();
                return null;
            }
            // Sysex is kept; timing clock and active sensing are dropped by the library.
            input.IgnoreTypes(sysex: false, time: true, sense: true);
            return new InputPort { Name = name, Input = input };
        }

        public IMidiOutputPort OpenOutput(string name, out string problem)
        {
            problem = null;
            int index = _outputProbe != null ? IndexOf(_outputProbe, name) : -1;
            if (index < 0)
            {
                problem = $"No output port \"{name}\".";
                return null;
            }
            MidiOut output = MidiOut.Create();
            output.OpenPort(index, "Sonosthesia MIDI");
            if (!output.IsOk)
            {
                problem = $"Could not open output \"{name}\": {output.Error}";
                output.Dispose();
                return null;
            }
            return new OutputPort { Name = name, Output = output };
        }

        public void Dispose()
        {
            _inputProbe?.Dispose();
            _outputProbe?.Dispose();
            _inputProbe = null;
            _outputProbe = null;
        }
    }
}
