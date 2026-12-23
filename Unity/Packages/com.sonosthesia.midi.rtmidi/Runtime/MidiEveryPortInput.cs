using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Midi.Ports
{
    /// <summary>
    /// Every local input port as one input (Design §7): for something to be played by whatever
    /// keyboard is plugged in, with nothing to name. A port that appears is opened, one that goes
    /// away is closed and the notes it held are ended, by note-offs like any other; the other
    /// ports play on. Each port has a UMP group of its own (<see cref="MidiMessage.Group"/>),
    /// 0 to 15, so the same key held on two of them is two notes; beyond sixteen ports the groups
    /// are shared. Receivers added with <see cref="AddReceiver"/> are called on the ports' threads,
    /// one message at a time. On Windows a port opened here is not free for a
    /// <see cref="MidiPortInput"/>: name a port there instead when both are wanted.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Every Port Input")]
    public sealed class MidiEveryPortInput : MidiInputComponent, IMidiThreadInput
    {
        [Tooltip("Open the ports in Edit Mode too. Off by default: a port held by the Editor is held from every other program.")]
        [SerializeField] private bool openInEditMode;

        [Tooltip("Seconds between two attempts at a port that could not be opened.")]
        [Min(0.1f)] [SerializeField] private float rescanInterval = 2f;

        [Tooltip("Messages kept between two frames before the newest are dropped.")]
        [Min(64)] [SerializeField] private int ringCapacity = 4096;

        private sealed class Port : IMidiMessageSink
        {
            public string Name;
            public int Group;
            public IMidiInputPort Open;
            public MidiByteParser Parser;
            public readonly MidiSoundingNotes Notes = new();
            public MidiEveryPortInput Owner;
            public long Time;
            public bool Closed;

            /// <summary>The library's thread.</summary>
            public void OnBytes(ReadOnlySpan<byte> bytes)
            {
                lock (Owner._gate)
                {
                    if (Closed) return;
                    Time = Owner._clock.Now;
                    Parser.Parse(bytes, this);
                }
            }

            /// <summary>Under the owner's lock.</summary>
            public void Write(in MidiMessage message)
            {
                Notes.Track(in message);
                TimedMidiMessage timed = new(Time, message);
                Owner._buffer.Write(in timed);
            }

            /// <summary>Under the owner's lock: ends what the port has sounding.</summary>
            public void EndNotes()
            {
                Time = Owner._clock.Now;
                while (Notes.TryTakeNoteOff(out MidiMessage noteOff))
                {
                    TimedMidiMessage timed = new(Time, noteOff);
                    Owner._buffer.Write(in timed);
                }
            }
        }

        private readonly object _gate = new();
        private readonly MidiPortWatcher _watcher = new();
        private readonly List<Port> _ports = new();
        private IMidiClock _clock = new StopwatchMidiClock();
        // Its size is the field's when the first port is opened.
        [NonSerialized] private MidiThreadBuffer _buffer = new(1);
        [NonSerialized] private long _interruptions;
        [NonSerialized] private bool _refused;

        public override string InputName => "Every port";

        public override IMidiClock Clock => _clock;

        public override bool IsAvailable => base.IsAvailable && _ports.Count > 0;

        /// <summary>The number of ports open now.</summary>
        public int OpenPorts => _ports.Count;

        /// <summary>The name of an open port, in the order they were opened.</summary>
        public string OpenPort(int index) => _ports[index].Name;

        /// <summary>Why there is no port, or why one could not be opened; or null.</summary>
        public string Problem { get; private set; }

        /// <summary>Messages dropped because the ring was full. The receivers still had them.</summary>
        public long Dropped => _buffer.Dropped;

        /// <summary>Times the ports were listed.</summary>
        public int Scans => _watcher.Scans;

        public void Configure(bool inEditMode = false, int capacity = 4096)
        {
            openInEditMode = inEditMode;
            ringCapacity = Math.Max(64, capacity);
            CloseAll();
            _watcher.Invalidate();
        }

        /// <summary>For tests: the clock that stamps messages.</summary>
        public void UseClock(IMidiClock clock) => _clock = clock ?? new StopwatchMidiClock();

        // Under the gate, which a port's thread holds while it calls the receivers: a receiver is
        // not called once it has been removed.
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
            CloseAll();
            _watcher.Invalidate();
        }

        private void OnValidate() => _watcher.Invalidate();

        /// <summary>Opens what appeared and closes what went away. Main thread.</summary>
        private void Poll()
        {
            if (!isActiveAndEnabled) return;
            if (!Application.isPlaying && !openInEditMode)
            {
                CloseAll();
                Problem = "Opens in Play Mode only.";
                return;
            }
            IMidiPortLibrary library = MidiPorts.Library;
            if (library == null)
            {
                CloseAll();
                Problem = MidiPorts.Problem;
                return;
            }
            if (!_watcher.Poll(library, false, _refused, Time.realtimeSinceStartupAsDouble, rescanInterval)) return;

            for (int i = _ports.Count - 1; i >= 0; i--)
            {
                if (_watcher.Names.Contains(_ports[i].Name)) continue;
                Close(_ports[i]);
                _ports.RemoveAt(i);
            }
            if (_ports.Count == 0)
                lock (_gate) _buffer.Resize(ringCapacity);
            _refused = false;
            Problem = _watcher.Names.Count == 0 ? "No input port." : null;
            foreach (string port in _watcher.Names)
            {
                if (_ports.Exists(p => p.Name == port)) continue;
                Open(library, port);
            }
        }

        private void Open(IMidiPortLibrary library, string name)
        {
            int group = FreeGroup();
            Port port = new() { Name = name, Group = group, Owner = this, Parser = new MidiByteParser(group) };
            port.Open = library.OpenInput(name, port.OnBytes, out string problem);
            if (port.Open == null)
            {
                _refused = true;
                Problem = problem;
                return;
            }
            _ports.Add(port);
        }

        private int FreeGroup()
        {
            for (int group = 0; group < 16; group++)
                if (!_ports.Exists(p => p.Group == group)) return group;
            return _ports.Count % 16;
        }

        private void Close(Port port)
        {
            // Disposed outside the lock: a library may wait for a callback that is waiting for the lock.
            port.Open.Dispose();
            lock (_gate)
            {
                port.Closed = true;
                port.EndNotes();
            }
        }

        private void CloseAll()
        {
            if (_ports.Count == 0) return;
            foreach (Port port in _ports) Close(port);
            _ports.Clear();
            // The receivers had the note-offs; a reader of frames is told that what it holds is over.
            lock (_gate) _buffer.Clear();
            _interruptions++;
        }
    }
}
