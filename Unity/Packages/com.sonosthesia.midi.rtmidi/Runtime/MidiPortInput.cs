using System;
using UnityEngine;

namespace Sonosthesia.Midi.Ports
{
    /// <summary>
    /// A local input port in a scene (Design §7). Names a port, or <see cref="MidiPorts.FirstPort"/>
    /// for the first there is, or nothing for none. Bytes are parsed on the library's thread,
    /// stamped there with the clock, and kept in a ring made at set-up until the frame gathers
    /// them; a full ring drops the newest and counts them. A port that goes away interrupts the
    /// input and is opened again when it comes back. Receivers added with
    /// <see cref="AddReceiver"/> are called on the library's thread.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Port Input")]
    public sealed class MidiPortInput : MidiInputComponent, IMidiThreadInput
    {
        [Tooltip("The input port: its name, * for the first there is, or empty for none.")]
        [SerializeField] private string portName = "";

        [Tooltip("Open the port in Edit Mode too. Off by default: a port held by the Editor is held from every other program.")]
        [SerializeField] private bool openInEditMode;

        [Tooltip("Seconds between two lists of the ports while the port named is missing.")]
        [Min(0.1f)] [SerializeField] private float rescanInterval = 1f;

        [Tooltip("Messages kept between two frames before the newest are dropped.")]
        [Min(64)] [SerializeField] private int ringCapacity = 4096;

        private readonly object _gate = new();
        private readonly MidiPortWatcher _watcher = new();
        private Sink _sink;
        private IMidiClock _clock = new StopwatchMidiClock();
        private IMidiInputPort _port;
        private MidiByteParser _parser;
        // Its size is the field's when a port is opened.
        [NonSerialized] private MidiThreadBuffer _buffer = new(1);
        private long _interruptions;
        private MidiPortBytesHandler _handler;

        public override string InputName => _port?.Name ?? (string.IsNullOrEmpty(portName) ? name : portName);

        public override IMidiClock Clock => _clock;

        public override bool IsAvailable => base.IsAvailable && _port != null;

        /// <summary>The port asked for; setting it closes the open port and looks again at the next frame.</summary>
        public string PortName
        {
            get => portName;
            set
            {
                if (portName == value) return;
                portName = value;
                Close(interrupt: true);
                _watcher.Invalidate();
            }
        }

        /// <summary>The port open now, or null.</summary>
        public string OpenPort => _port?.Name;

        /// <summary>Why the port is not open, or null.</summary>
        public string Problem { get; private set; }

        /// <summary>Messages dropped because the ring was full.</summary>
        public long Dropped => _buffer.Dropped;

        /// <summary>Bytes the parser could not make into messages.</summary>
        public long Malformed => _parser?.Dropped ?? 0;

        /// <summary>Times the port was opened.</summary>
        public int Opened { get; private set; }

        /// <summary>Times the ports were listed.</summary>
        public int Scans => _watcher.Scans;

        public void Configure(string port, bool inEditMode = false, int capacity = 4096)
        {
            portName = port;
            openInEditMode = inEditMode;
            ringCapacity = Math.Max(64, capacity);
            Close(interrupt: false);
            _watcher.Invalidate();
        }

        /// <summary>For tests: the clock that stamps messages.</summary>
        public void UseClock(IMidiClock clock) => _clock = clock ?? new StopwatchMidiClock();

        /// <summary>Lists the ports at the next frame, whatever their number.</summary>
        public void Rescan() => _watcher.Invalidate();

        // Under the gate, which the library's thread holds while it calls the receivers: a receiver
        // is not called once it has been removed.
        public void AddReceiver(IMidiReceiver receiver)
        {
            lock (_gate) _buffer.AddReceiver(receiver);
        }

        public void RemoveReceiver(IMidiReceiver receiver)
        {
            lock (_gate) _buffer.RemoveReceiver(receiver);
        }

        protected override long SourceInterruptions => _interruptions;

        protected override void OnGatherBegin() => Poll();

        protected override int ReadNew(Span<TimedMidiMessage> destination) => _buffer.Read(destination);

        protected override void OnDisable()
        {
            base.OnDisable();
            Close(interrupt: true);
            _watcher.Invalidate();
        }

        private void OnValidate() => _watcher.Invalidate();

        /// <summary>Opens, keeps or closes the port as the library and the name say. Main thread.</summary>
        private void Poll()
        {
            if (!Application.isPlaying && !openInEditMode)
            {
                Close(interrupt: false);
                Problem = "Opens in Play Mode only.";
                return;
            }
            // No port named: RtMidi is not even started.
            if (string.IsNullOrEmpty(portName))
            {
                Close(interrupt: true);
                Problem = null;
                return;
            }
            IMidiPortLibrary library = MidiPorts.Library;
            if (library == null)
            {
                Close(interrupt: true);
                Problem = MidiPorts.Problem;
                return;
            }
            if (!_watcher.Poll(library, false, _port == null, Time.realtimeSinceStartupAsDouble, rescanInterval))
                return;
            string chosen = MidiPorts.Choose(_watcher.Names, portName);
            if (_port != null && _port.Name == chosen) return;
            bool lost = _port != null;
            if (lost)
            {
                Close(interrupt: true);
                Problem = $"Port \"{portName}\" went away.";
            }
            if (chosen == null)
            {
                Problem = lost ? Problem : _watcher.Names.Count == 0 ? "No input port." : $"No input port \"{portName}\".";
                return;
            }
            Open(library, chosen);
        }

        private void Open(IMidiPortLibrary library, string port)
        {
            lock (_gate)
            {
                _parser ??= new MidiByteParser();
                _parser.Reset();
                _buffer.Resize(ringCapacity);
            }
            _sink ??= new Sink(this);
            _handler ??= OnBytes;
            _port = library.OpenInput(port, _handler, out string problem);
            Problem = problem;
            if (_port != null) Opened++;
        }

        private void Close(bool interrupt)
        {
            IMidiInputPort port = _port;
            if (port == null) return;
            _port = null;
            // Disposed outside the lock: a library may wait for a callback that is waiting for the lock.
            port.Dispose();
            lock (_gate)
            {
                _parser?.Reset();
                _buffer.Clear();
            }
            if (interrupt) _interruptions++;
        }

        /// <summary>The library's thread.</summary>
        private void OnBytes(ReadOnlySpan<byte> bytes)
        {
            lock (_gate)
            {
                _sink.Time = _clock.Now;
                _parser.Parse(bytes, _sink);
            }
        }

        private sealed class Sink : IMidiMessageSink
        {
            private readonly MidiPortInput _owner;
            public long Time;

            public Sink(MidiPortInput owner) => _owner = owner;

            /// <summary>Under the owner's lock.</summary>
            public void Write(in MidiMessage message)
            {
                TimedMidiMessage timed = new(Time, message);
                _owner._buffer.Write(in timed);
            }
        }
    }
}
