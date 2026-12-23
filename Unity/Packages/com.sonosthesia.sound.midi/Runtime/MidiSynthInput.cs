// SPDX-License-Identifier: MIT
// Origin: written for this project; phase 1 polled the ports on the main thread, phase 3 (plan §5.4, M8) moved the work to the ports' threads, and since 2026-12-23 the ports and the parser are the MIDI section's.

using System;
using System.Threading;
using Sonosthesia.Midi;
using Sonosthesia.Midi.Ports;
using Sonosthesia.Sound.Unity;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace Sonosthesia.Sound.Midi
{
    /// <summary>
    /// Plays a <see cref="NoteSynthGeneratorBase"/> (the subtractive or the wavetable synthesizer)
    /// from an input of the MIDI section: a named port, a feed of the Link hub, or, when there is
    /// none on this object or above it, every local port (<see cref="MidiEveryPortInput"/>, which
    /// it adds). The mapper's bend, wheel, volume and brightness go to the instrument through its
    /// performance controls. Each message is mapped on the thread that receives it
    /// (<see cref="IMidiReceiver"/>) and written straight to the generator's thread ring, stamped
    /// at its arrival, so MIDI keeps its timing while the main thread stalls. What needs the main
    /// thread (the generator's <c>NoteStarted</c>, <c>NoteEnded</c> and its parameter events, which
    /// light keys and move knobs, and the patch write-back of a parameter) goes through a
    /// preallocated queue and is applied in <c>Update</c>. An input that is interrupted or
    /// disabled has its held notes released. No port is not an error: the component does nothing.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/MIDI Synth Input")]
    public sealed class MidiSynthInput : MonoBehaviour, IMidiReceiver
    {
        public NoteSynthGeneratorBase synth;
        [Tooltip("Where the messages come from; empty for the MIDI input on this object or above it, or else every local port.")]
        public MidiInputComponent input;
        [Tooltip("Semitones at full pitch bend.")]
        public float bendRangeSemitones = 2f;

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

            public void SetPerformance(PerformanceControl control, float value)
            {
                if (input == null || generator is null) return;
                if (!generator.MapPerformance(control, value, bendRangeSemitones, out int index, out float target)) return;
                input.SetParameterIndex(index, target, arrival);
                notices.Push(new Notice { kind = NoticeKind.Parameter, id = index, a = target });
            }
        }

        readonly NoticeQueue _notices = new NoticeQueue();
        readonly ThreadTarget _target = new ThreadTarget();
        readonly MidiSynthMapper _mapper = new MidiSynthMapper();
        [NonSerialized] SynthThreadInput _ring;
        [NonSerialized] NoteSynthGeneratorBase _ringFor;
        [NonSerialized] MidiInputComponent _source;
        [NonSerialized] MidiEveryPortInput _everyPort;
        [NonSerialized] long _interruptions;
        [NonSerialized] bool _sourceGiven;
        [NonSerialized] bool _sourceLive;
        [NonSerialized] int _lock;
        [NonSerialized] bool _closing;
        [NonSerialized] long _afterClose;

        /// <summary>The input being played.</summary>
        public MidiInputComponent Source => _source;
        /// <summary>Messages received after the component started to close (should stay 0).</summary>
        public long MessagesAfterClose => Interlocked.Read(ref _afterClose);
        /// <summary>The thread ring's producer, for tests and measurement; null without a synth.</summary>
        public SynthThreadInput ThreadInput => _ring;

        void Enter()
        {
            var spin = new SpinWait();
            while (Interlocked.CompareExchange(ref _lock, 1, 0) != 0) spin.SpinOnce();
        }

        void Exit() => Interlocked.Exchange(ref _lock, 0);

        void OnEnable()
        {
            _closing = false;
            _target.notices = _notices;
            BindSynth();
            BindSource();
        }

        void OnDisable()
        {
            // No message does anything from here on; then the held notes are released, by this
            // thread as the ring's only producer while it holds the lock.
            Enter();
            _closing = true;
            Release();
            Exit();
            ReleaseSource();
            ApplyNotices();
            ReleaseRing();
        }

        /// <summary>Ends the held notes, now. Under the lock.</summary>
        void Release()
        {
            _target.arrival = 0;
            _mapper.ReleaseHeld(_target);
        }

        void ReleaseHeld()
        {
            Enter();
            Release();
            Exit();
        }

        /// <summary>Finds the input and listens to it; the lock is never held here, since a receiving thread holds the input's while it waits for this one's.</summary>
        void BindSource()
        {
            if (_source != null && (input != null ? input == _source : !_sourceGiven)) return;
            _sourceGiven = input != null;
            MidiInputComponent wanted = MidiInputComponent.Find(this, input);
            if (wanted == null) wanted = _everyPort = gameObject.AddComponent<MidiEveryPortInput>();
            if (wanted == _everyPort) _everyPort.enabled = true;
            ReleaseSource();
            _source = wanted;
            _sourceLive = false;
            if (_source is IMidiThreadInput thread) thread.AddReceiver(this);
            else Debug.LogWarning($"MidiSynthInput: \"{_source.InputName}\" gives its messages once a frame and not as they arrive; MIDI is off.", this);
        }

        void ReleaseSource()
        {
            if (_source is null) return;
            if (_source is IMidiThreadInput thread) thread.RemoveReceiver(this);
            // Only the one this component added: it closes its ports.
            if (_source != null && _source == _everyPort) _everyPort.enabled = false;
            _source = null;
            ReleaseHeld();
        }

        void ReleaseRing()
        {
            Enter();
            _target.input = null;
            Exit();
            _ring?.Dispose();
            _ring = null;
            _ringFor = null;
        }

        /// <summary>Takes the thread ring of the current synth (or gives it back when the synth changed).</summary>
        void BindSynth()
        {
            if (_ringFor == synth && _ring != null) return;
            if (_ring != null)
            {
                // A different synth: the notes held on the old one are released there first.
                ReleaseHeld();
                ReleaseRing();
            }
            if (synth == null) return;
            SynthThreadInput ring = synth.CreateThreadInput();
            if (ring == null)
            {
                Debug.LogWarning("MidiSynthInput: the synthesizer's thread input is held by another component; MIDI is off.");
                return;
            }
            Enter();
            _ring = ring;
            _ringFor = synth;
            _target.input = ring;
            _target.generator = synth;
            _target.bendRangeSemitones = bendRangeSemitones;
            Exit();
        }

        void Update()
        {
            BindSynth();
            BindSource();
            if (_ring != null)
            {
                _ring.LatencyFrames = synth.directLatencyFrames;
                _ring.MarginFrames = synth.directMarginFrames;
            }
            _target.bendRangeSemitones = bendRangeSemitones;
            FollowSource();
            ApplyNotices();
        }

        /// <summary>
        /// Reads the input once a frame: that is when it opens and closes its ports. Its messages
        /// were received already; an interruption, or the input going off, ends what is held.
        /// </summary>
        void FollowSource()
        {
            bool live = _source.isActiveAndEnabled;
            if (live)
            {
                long interruptions = _source.Interruptions;
                if (_sourceLive && interruptions != _interruptions) ReleaseHeld();
                _interruptions = interruptions;
            }
            else if (_sourceLive) ReleaseHeld();
            _sourceLive = live;
        }

        /// <summary>Raises the generator's events for what the MIDI threads did since the last call.</summary>
        void ApplyNotices()
        {
            NoteSynthGeneratorBase s = _ringFor != null ? _ringFor : synth;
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

        /// <summary>The receiving thread: maps the message and writes it to the ring. Allocates nothing.</summary>
        void IMidiReceiver.Receive(in TimedMidiMessage message)
        {
            // The ring's clock is the Profiler's; the message's own time is on its input's clock.
            long arrival = ProfilerUnsafeUtility.Timestamp;
            Enter();
            try
            {
                if (_closing)
                {
                    Interlocked.Increment(ref _afterClose);
                    return;
                }
                _target.arrival = arrival;
                MidiMessage m = message.Message;
                _mapper.Apply(in m, _target);
            }
            finally { Exit(); }
        }
    }
}
