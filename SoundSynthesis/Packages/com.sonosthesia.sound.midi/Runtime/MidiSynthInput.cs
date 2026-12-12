// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using RtMidi;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Midi
{
    /// <summary>
    /// Plays a <see cref="SubtractiveSynthGenerator"/> from every MIDI input port present when the
    /// component is enabled. Ports are polled once per frame on the main thread, so a message
    /// waits up to one frame before it is scheduled; the synthesizer then adds its fixed latency.
    /// No port is not an error: the component does nothing.
    /// </summary>
    public sealed class MidiSynthInput : MonoBehaviour
    {
        public SubtractiveSynthGenerator synth;
        [Tooltip("Semitones at full pitch bend.")]
        public float bendRangeSemitones = 2f;
        [Tooltip("Vibrato depth, in semitones, at full modulation wheel (CC 1).")]
        public float modWheelSemitones = 1f;

        sealed class GeneratorTarget : ISynthTarget
        {
            public SubtractiveSynthGenerator synth;
            public int NoteOn(float pitch, float velocity) => synth != null ? synth.NoteOn(pitch, velocity) : -1;
            public void NoteOff(int voiceId) { if (synth != null) synth.NoteOff(voiceId); }
            public void AllNotesOff() { if (synth != null) synth.AllNotesOff(); }
            public void SetParameter(SubtractiveParam parameter, float value) { if (synth != null) synth.SetParameter(parameter, value); }
        }

        readonly List<MidiIn> _ports = new List<MidiIn>();
        MidiParser[] _parsers = Array.Empty<MidiParser>();
        readonly MidiSynthMapper _mapper = new MidiSynthMapper();
        readonly GeneratorTarget _target = new GeneratorTarget();
        readonly byte[] _buffer = new byte[1024];
        bool _logged;

        /// <summary>Number of input ports opened.</summary>
        public int OpenPorts => _ports.Count;

        void OnEnable()
        {
            _mapper.Clear();
            MidiIn probe;
            try
            {
                probe = MidiIn.Create();
            }
            catch (Exception e)
            {
                // A missing native plug-in on this platform: no MIDI, but the synthesizer still plays.
                Debug.LogWarning($"MidiSynthInput: MIDI input unavailable ({e.Message}).");
                return;
            }

            int count = probe.PortCount;
            var names = new string[count];
            for (int i = 0; i < count; i++) names[i] = probe.GetPortName(i);
            probe.Dispose();

            for (int i = 0; i < count; i++)
            {
                MidiIn port = MidiIn.Create();
                port.OpenPort(i, "Sonosthesia Synth");
                if (!port.IsOk)
                {
                    Debug.LogWarning($"MidiSynthInput: could not open port {i} \"{names[i]}\": {port.Error}");
                    port.Dispose();
                    continue;
                }
                port.IgnoreTypes();
                _ports.Add(port);
            }
            _parsers = new MidiParser[_ports.Count];

            if (!_logged)
            {
                Debug.Log(count == 0
                    ? "MidiSynthInput: no MIDI input port."
                    : $"MidiSynthInput: {count} MIDI input port(s): {string.Join(", ", names)}; opened {_ports.Count}.");
                _logged = true;
            }
        }

        void OnDisable()
        {
            _target.synth = synth;
            _mapper.ReleaseHeld(_target);
            foreach (MidiIn port in _ports) port.Dispose();
            _ports.Clear();
            _parsers = Array.Empty<MidiParser>();
        }

        void Update()
        {
            _target.synth = synth;
            _mapper.bendRangeSemitones = bendRangeSemitones;
            _mapper.modWheelSemitones = modWheelSemitones;
            for (int p = 0; p < _ports.Count; p++)
            {
                ref MidiParser parser = ref _parsers[p];
                // RtMidi queues whole messages; GetMessage returns an empty span when none is left.
                for (int guard = 0; guard < 1024; guard++)
                {
                    ReadOnlySpan<byte> data = _ports[p].GetMessage(_buffer, out _);
                    if (data.IsEmpty) break;
                    for (int i = 0; i < data.Length; i++)
                    {
                        if (parser.Feed(data[i], out MidiMessage m)) _mapper.Apply(m, _target);
                    }
                }
            }
        }
    }
}
