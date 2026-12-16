// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.4, M8).

using System;
using System.Collections.Generic;
using RtMidi;
using UnityEngine;

namespace Sonosthesia.Sound.Midi
{
    /// <summary>Raw MIDI bytes of one message, on the port's own thread.</summary>
    public delegate void MidiBytesHandler(ReadOnlySpan<byte> data);

    /// <summary>An open input port. Disposing it stops its callbacks.</summary>
    public interface IMidiPort : IDisposable
    {
        string Name { get; }
    }

    /// <summary>
    /// Where <see cref="MidiSynthInput"/> finds its input ports (phase 3 plan §5.4, M8): RtMidi, or
    /// a fake in tests. Listing and opening run on the main thread; an open port calls its handler
    /// on a thread of its own.
    /// </summary>
    public interface IMidiPortSource : IDisposable
    {
        /// <summary>Fills <paramref name="names"/> with the input ports present now.</summary>
        void ListPorts(List<string> names);

        /// <summary>Opens the port of that name; null when it cannot be opened.</summary>
        IMidiPort Open(string name, MidiBytesHandler handler);
    }

    /// <summary>RtMidi's input ports, read with its message callback (RtMidi's own thread).</summary>
    public sealed class RtMidiPortSource : IMidiPortSource
    {
        MidiIn _probe;

        sealed class Port : IMidiPort
        {
            public string Name { get; set; }
            public MidiIn input;

            public void Dispose()
            {
                if (input == null) return;
                // Closing first stops the driver's callbacks before the callback bridge is freed.
                input.ClosePort();
                input.Dispose();
                input = null;
            }
        }

        /// <summary>Creates the probe used to list ports; throws when the native plug-in is missing.</summary>
        public RtMidiPortSource()
        {
            _probe = MidiIn.Create();
        }

        public void ListPorts(List<string> names)
        {
            names.Clear();
            if (_probe == null) return;
            int count = _probe.PortCount;
            for (int i = 0; i < count; i++) names.Add(_probe.GetPortName(i));
        }

        public IMidiPort Open(string name, MidiBytesHandler handler)
        {
            if (_probe == null) return null;
            int count = _probe.PortCount, index = -1;
            for (int i = 0; i < count && index < 0; i++)
                if (_probe.GetPortName(i) == name) index = i;
            if (index < 0) return null;
            MidiIn input = MidiIn.Create();
            // The callback must be set before the port opens, or RtMidi queues the first messages.
            input.MessageReceived = (time, data) => handler(data);
            input.OpenPort(index, "Sonosthesia Synth");
            if (!input.IsOk)
            {
                Debug.LogWarning($"MidiSynthInput: could not open \"{name}\": {input.Error}");
                input.Dispose();
                return null;
            }
            input.IgnoreTypes();
            return new Port { Name = name, input = input };
        }

        public void Dispose()
        {
            _probe?.Dispose();
            _probe = null;
        }
    }
}
