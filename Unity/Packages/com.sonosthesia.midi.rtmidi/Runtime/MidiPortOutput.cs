using System;
using UnityEngine;

namespace Sonosthesia.Midi.Ports
{
    /// <summary>
    /// A local output port in a scene (Design §7). Names a port, <see cref="MidiPorts.FirstPort"/>
    /// for the first, or nothing for none. Sends each message at once: a port cannot schedule, so
    /// a time ahead of the clock is sent now. Keeps the notes it has sounding, so that
    /// <see cref="Silence"/>, a port that goes away and disabling end them.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Port Output")]
    public sealed class MidiPortOutput : MidiOutputComponent
    {
        [Tooltip("The output port: its name, * for the first there is, or empty for none.")]
        [SerializeField] private string portName = "";

        [Tooltip("Open the port in Edit Mode too. Off by default.")]
        [SerializeField] private bool openInEditMode;

        [Tooltip("Seconds between two lists of the ports while the port named is missing.")]
        [Min(0.1f)] [SerializeField] private float rescanInterval = 1f;

        private readonly MidiPortWatcher _watcher = new();
        private readonly MidiSoundingNotes _sounding = new();
        private IMidiClock _clock = new StopwatchMidiClock();
        private IMidiOutputPort _port;

        public override string OutputName => _port?.Name ?? (string.IsNullOrEmpty(portName) ? name : portName);

        public override IMidiClock Clock => _clock;

        public string PortName
        {
            get => portName;
            set
            {
                if (portName == value) return;
                portName = value;
                Close();
                _watcher.Invalidate();
            }
        }

        public string OpenPort => _port?.Name;

        public string Problem { get; private set; }

        /// <summary>Messages sent to the port.</summary>
        public long Sent { get; private set; }

        /// <summary>Messages given while no port was open, or that the port refused.</summary>
        public long Unsent { get; private set; }

        public int Opened { get; private set; }

        public int Sounding => _sounding.Count;

        public void Configure(string port, bool inEditMode = false)
        {
            portName = port;
            openInEditMode = inEditMode;
            Close();
            _watcher.Invalidate();
        }

        public void UseClock(IMidiClock clock) => _clock = clock ?? new StopwatchMidiClock();

        public void Rescan() => _watcher.Invalidate();

        public override void Send(in TimedMidiMessage message)
        {
            if (_port == null) Poll();
            if (_port == null)
            {
                Unsent++;
                return;
            }
            Span<byte> bytes = stackalloc byte[MidiBytes.MaximumLength];
            int length = MidiBytes.Write(message.Message, bytes);
            if (length == 0 || !_port.Send(bytes.Slice(0, length)))
            {
                Unsent++;
                return;
            }
            Sent++;
            _sounding.Track(message.Message);
        }

        public override void Silence()
        {
            if (_port == null)
            {
                _sounding.Clear();
                return;
            }
            Span<byte> bytes = stackalloc byte[MidiBytes.MaximumLength];
            while (_sounding.TryTakeNoteOff(out MidiMessage off))
            {
                int length = MidiBytes.Write(off, bytes);
                if (_port.Send(bytes.Slice(0, length))) Sent++;
                else Unsent++;
            }
        }

        private void Update() => Poll();

        private void OnDisable()
        {
            Silence();
            Close();
            _watcher.Invalidate();
        }

        private void OnValidate() => _watcher.Invalidate();

        /// <summary>Opens, keeps or closes the port as the library and the name say.</summary>
        public void Poll()
        {
            if (!isActiveAndEnabled || (!Application.isPlaying && !openInEditMode))
            {
                Close();
                Problem = isActiveAndEnabled ? "Opens in Play Mode only." : null;
                return;
            }
            // No port named: RtMidi is not even started.
            if (string.IsNullOrEmpty(portName))
            {
                Silence();
                Close();
                Problem = null;
                return;
            }
            IMidiPortLibrary library = MidiPorts.Library;
            if (library == null)
            {
                Close();
                Problem = MidiPorts.Problem;
                return;
            }
            if (!_watcher.Poll(library, true, _port == null, Time.realtimeSinceStartupAsDouble, rescanInterval))
                return;
            string chosen = MidiPorts.Choose(_watcher.Names, portName);
            if (_port != null && _port.Name == chosen) return;
            bool lost = _port != null;
            if (lost)
            {
                Close();
                Problem = $"Port \"{portName}\" went away.";
            }
            if (chosen == null)
            {
                Problem = lost ? Problem : _watcher.Names.Count == 0 ? "No output port." : $"No output port \"{portName}\".";
                return;
            }
            _port = library.OpenOutput(chosen, out string problem);
            Problem = problem;
            if (_port != null) Opened++;
        }

        private void Close()
        {
            if (_port == null) return;
            _port.Dispose();
            _port = null;
            // The notes of a port closed are lost with it: nothing can end them now.
            _sounding.Clear();
        }
    }
}
