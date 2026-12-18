// SPDX-License-Identifier: MIT
// Origin: written for this project; phase 1 polled the ports on the main thread, phase 3 (plan §5.4, M8) moved the work to the ports' threads.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Midi
{
    /// <summary>
    /// Plays a <see cref="NoteSynthGeneratorBase"/> (the subtractive or the wavetable synthesizer,
    /// phase 5, M10) from every MIDI input port (phase 3 plan §5.4, M8). The mapper's bend,
    /// wheel, volume and brightness go to the instrument through its performance controls. Each message is parsed and mapped on the port's own thread (RtMidi's callback)
    /// and written straight to the generator's thread ring, stamped at its arrival, so MIDI keeps
    /// its timing while the main thread stalls. What needs the main thread (the generator's
    /// <c>NoteStarted</c>, <c>NoteEnded</c> and its parameter events, which light keys and move
    /// knobs, and the patch write-back of a parameter) goes through a preallocated queue and is
    /// applied in <c>Update</c>. The port list is read again every <see cref="rescanSeconds"/>:
    /// new ports are opened, vanished ones closed and their held notes released. No port is not
    /// an error: the component does nothing. Desktop only: MIDI is not expected on Android.
    /// </summary>
    public sealed class MidiSynthInput : MonoBehaviour
    {
        public NoteSynthGeneratorBase synth;
        [Tooltip("Semitones at full pitch bend.")]
        public float bendRangeSemitones = 2f;
        [Tooltip("Seconds between two reads of the port list, to open ports plugged in later and close vanished ones.")]
        [Min(0.1f)] public float rescanSeconds = 2f;

        /// <summary>Where ports come from; RtMidi unless set before the component is enabled (tests).</summary>
        public IMidiPortSource PortSource { get; set; }

        enum NoticeKind : byte { NoteStarted, NoteEnded, AllNotesEnded, Parameter }

        struct Notice
        {
            public NoticeKind kind;
            public int id;
            public float a, b;
            /// <summary>A started note: the instance it was sent to (so a reset can play it again, M12).</summary>
            public int generation;
        }

        /// <summary>Single producer (a MIDI thread, under the lock) to single consumer (the main thread).</summary>
        sealed class NoticeQueue
        {
            public const int Capacity = 2048;
            readonly Notice[] _items = new Notice[Capacity];
            long _write, _read;
            public long dropped;

            public void Push(in Notice n)
            {
                long w = _write;
                if (w - Interlocked.Read(ref _read) >= Capacity)
                {
                    dropped++;
                    return;
                }
                _items[w & (Capacity - 1)] = n;
                Interlocked.Exchange(ref _write, w + 1);
            }

            public bool TryPop(out Notice n)
            {
                long r = _read;
                if (r >= Interlocked.Read(ref _write))
                {
                    n = default;
                    return false;
                }
                n = _items[r & (Capacity - 1)];
                Interlocked.Exchange(ref _read, r + 1);
                return true;
            }
        }

        /// <summary>The mapper's target on a MIDI thread: the thread ring, and a notice for the main thread.</summary>
        sealed class ThreadTarget : ISynthTarget
        {
            public SynthThreadInput input;
            public NoticeQueue notices;
            public long arrival;
            /// <summary>The instrument, for its performance mapping (plain C#, safe on this thread).</summary>
            public NoteSynthGeneratorBase generator;
            public float bendRangeSemitones = 2f;

            public int NoteOn(float pitch, float velocity)
            {
                if (input == null) return -1;
                int id = input.NoteOn(pitch, velocity, arrival);
                if (id >= 0)
                    notices.Push(new Notice { kind = NoticeKind.NoteStarted, id = id, a = pitch, b = velocity, generation = input.LastGeneration });
                return id;
            }

            public void NoteOff(int voiceId)
            {
                if (input == null) return;
                input.NoteOff(voiceId, arrival);
                notices.Push(new Notice { kind = NoticeKind.NoteEnded, id = voiceId });
            }

            public void AllNotesOff()
            {
                if (input == null) return;
                input.AllNotesOff(arrival);
                notices.Push(new Notice { kind = NoticeKind.AllNotesEnded });
            }

            /// <summary>The mapper names the subtractive synth's parameters; they are its performance controls, mapped to the instrument's.</summary>
            public void SetParameter(SubtractiveParam parameter, float value)
            {
                if (input == null || generator is null) return;
                PerformanceControl control;
                switch (parameter)
                {
                    case SubtractiveParam.PitchBendSemitones:
                        control = PerformanceControl.Bend;
                        value = bendRangeSemitones > 0f ? value / bendRangeSemitones : 0f;
                        break;
                    case SubtractiveParam.ModWheel: control = PerformanceControl.ModWheel; break;
                    case SubtractiveParam.MasterGainDb: control = PerformanceControl.GainDb; break;
                    case SubtractiveParam.CutoffHz: control = PerformanceControl.Brightness; break;
                    default: return;
                }
                if (!generator.MapPerformance(control, value, bendRangeSemitones, out int index, out float target)) return;
                input.SetParameterIndex(index, target, arrival);
                notices.Push(new Notice { kind = NoticeKind.Parameter, id = index, a = target });
            }
        }

        sealed class Port
        {
            public string name;
            public IMidiPort port;
            public MidiParser parser;
            public readonly MidiSynthMapper mapper = new MidiSynthMapper();
            public bool closed;
            public bool seen;
            public MidiBytesHandler handler;
        }

        readonly List<Port> _ports = new List<Port>();
        readonly List<string> _names = new List<string>();
        readonly NoticeQueue _notices = new NoticeQueue();
        readonly ThreadTarget _target = new ThreadTarget();
        SynthThreadInput _input;
        NoteSynthGeneratorBase _inputFor;
        IMidiPortSource _source;
        bool _ownsSource;
        int _lock;
        bool _closing;
        float _nextScan;
        bool _logged;
        long _afterClose;

        /// <summary>Number of input ports open.</summary>
        public int OpenPorts => _ports.Count;
        /// <summary>Messages handled by a callback after the component started to close (should stay 0).</summary>
        public long MessagesAfterClose => Interlocked.Read(ref _afterClose);
        /// <summary>The last read of the port list, in milliseconds (main thread).</summary>
        public double LastScanMilliseconds { get; private set; }
        /// <summary>The thread ring's producer, for tests and measurement; null without a synth.</summary>
        public SynthThreadInput ThreadInput => _input;

        void Enter()
        {
            var spin = new SpinWait();
            while (Interlocked.CompareExchange(ref _lock, 1, 0) != 0) spin.SpinOnce();
        }

        void Exit() => Interlocked.Exchange(ref _lock, 0);

        void OnEnable()
        {
            _closing = false;
            _source = PortSource;
            _ownsSource = false;
            if (_source == null)
            {
                try
                {
                    _source = new RtMidiPortSource();
                    _ownsSource = true;
                }
                catch (Exception e)
                {
                    // A missing native plug-in on this platform: no MIDI, but the synthesizer still plays.
                    Debug.LogWarning($"MidiSynthInput: MIDI input unavailable ({e.Message}).");
                    _source = null;
                }
            }
            _target.notices = _notices;
            BindSynth();
            _nextScan = 0f;
            Scan();
        }

        void OnDisable()
        {
            // No callback does anything from here on; then the held notes are released, by this
            // thread as the ring's only producer while it holds the lock.
            Enter();
            _closing = true;
            _target.arrival = 0;
            foreach (Port p in _ports)
            {
                p.closed = true;
                p.mapper.ReleaseHeld(_target);
            }
            Exit();
            // Closing a port can wait for its driver's callback, which may wait for the lock: close outside it.
            foreach (Port p in _ports) p.port?.Dispose();
            _ports.Clear();
            ApplyNotices();
            ReleaseInput();
            if (_ownsSource) _source?.Dispose();
            _source = null;
        }

        void ReleaseInput()
        {
            Enter();
            _target.input = null;
            Exit();
            _input?.Dispose();
            _input = null;
            _inputFor = null;
        }

        /// <summary>Takes the thread ring of the current synth (or gives it back when the synth changed).</summary>
        void BindSynth()
        {
            if (_inputFor == synth && _input != null) return;
            if (_input != null)
            {
                // A different synth: the notes held on the old one are released there first.
                Enter();
                _target.arrival = 0;
                foreach (Port p in _ports) p.mapper.ReleaseHeld(_target);
                Exit();
                ReleaseInput();
            }
            if (synth == null) return;
            SynthThreadInput input = synth.CreateThreadInput();
            if (input == null)
            {
                Debug.LogWarning("MidiSynthInput: the synthesizer's thread input is held by another component; MIDI is off.");
                return;
            }
            Enter();
            _input = input;
            _inputFor = synth;
            _target.input = input;
            _target.generator = synth;
            _target.bendRangeSemitones = bendRangeSemitones;
            Exit();
        }

        void Update()
        {
            BindSynth();
            if (_input != null)
            {
                _input.LatencyFrames = synth.directLatencyFrames;
                _input.MarginFrames = synth.directMarginFrames;
            }
            foreach (Port p in _ports) p.mapper.bendRangeSemitones = bendRangeSemitones;
            _target.bendRangeSemitones = bendRangeSemitones;
            if (Time.unscaledTime >= _nextScan) Scan();
            ApplyNotices();
        }

        /// <summary>Raises the generator's events for what the MIDI threads did since the last call.</summary>
        void ApplyNotices()
        {
            NoteSynthGeneratorBase s = _inputFor != null ? _inputFor : synth;
            while (_notices.TryPop(out Notice n))
            {
                if (s == null) continue;
                switch (n.kind)
                {
                    case NoticeKind.NoteStarted: s.NotifyNoteStarted(n.id, n.a, n.b, n.generation); break;
                    case NoticeKind.NoteEnded: s.NotifyNoteEnded(n.id); break;
                    case NoticeKind.AllNotesEnded: s.NotifyAllNotesEnded(); break;
                    case NoticeKind.Parameter: s.NotifyParameterIndexSet(n.id, n.a); break;
                }
            }
        }

        /// <summary>Reads the port list: opens new ports, closes vanished ones and releases their notes. Main thread.</summary>
        void Scan()
        {
            _nextScan = Time.unscaledTime + rescanSeconds;
            if (_source == null) return;
            long start = Stopwatch.GetTimestamp();
            _source.ListPorts(_names);
            LastScanMilliseconds = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;

            foreach (Port p in _ports) p.seen = false;
            foreach (string name in _names)
            {
                Port existing = _ports.Find(p => p.name == name);
                if (existing != null)
                {
                    existing.seen = true;
                    continue;
                }
                var port = new Port { name = name, seen = true };
                port.mapper.bendRangeSemitones = bendRangeSemitones;
                port.handler = data => OnBytes(port, data);
                port.port = _source.Open(name, port.handler);
                if (port.port == null) continue;
                _ports.Add(port);
                if (_logged) Debug.Log($"MidiSynthInput: opened \"{name}\".");
            }
            for (int i = _ports.Count - 1; i >= 0; i--)
            {
                Port p = _ports[i];
                if (p.seen) continue;
                Enter();
                p.closed = true;
                _target.arrival = 0;
                p.mapper.ReleaseHeld(_target);
                Exit();
                p.port.Dispose();
                _ports.RemoveAt(i);
                Debug.Log($"MidiSynthInput: \"{p.name}\" is gone; its notes were released.");
            }
            if (!_logged)
            {
                Debug.Log(_names.Count == 0
                    ? "MidiSynthInput: no MIDI input port."
                    : $"MidiSynthInput: {_names.Count} MIDI input port(s): {string.Join(", ", _names)}; opened {_ports.Count}.");
                _logged = true;
            }
        }

        /// <summary>A port's thread: parse, map, write. Allocates nothing.</summary>
        void OnBytes(Port port, ReadOnlySpan<byte> data)
        {
            long arrival = ProfilerUnsafeUtility.Timestamp;
            Enter();
            try
            {
                if (_closing || port.closed)
                {
                    Interlocked.Increment(ref _afterClose);
                    return;
                }
                _target.arrival = arrival;
                for (int i = 0; i < data.Length; i++)
                    if (port.parser.Feed(data[i], out MidiMessage m)) port.mapper.Apply(m, _target);
            }
            finally { Exit(); }
        }
    }
}
