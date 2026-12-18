// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4, M5 to M7).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// What a synthesizer is doing, for a scene to read (phase 4 plan §5.4): a snapshot of every
    /// note slot taken once a frame, early (execution order -100), so every reader of a frame sees
    /// the same block. Read from the generator's monitor without a lock; allocates nothing per frame.
    /// It also raises what the engine reports of each note, in order, with the engine frame it
    /// happened at (phase 4, M6): <see cref="VoiceStarted"/>, <see cref="VoiceReleased"/>,
    /// <see cref="VoiceEnded"/>, <see cref="VoiceStolen"/>. They come about a margin after the
    /// generator's own <c>NoteStarted</c> and <c>NoteEnded</c> (raised when a note is sent), and
    /// they are the only report of steals and of the end of a release. On its first read it starts
    /// from the events written by then; for a later instance (after a reset) it raises all that
    /// instance kept.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [AddComponentMenu("Sonosthesia/Sound/Synth State")]
    public class SynthState : MonoBehaviour
    {
        [Tooltip("The synthesizer to read; empty: the one on this object.")]
        [SerializeField] NoteSynthGeneratorBase generator;
        [Tooltip("Ask for the output's energy in eight octave bands (63 Hz to 8 kHz), measured on the audio thread while asked.")]
        public bool bands;

        // Nine slots for both note instruments (the wavetable synth has the same, phase 5).
        readonly VoiceState[] _voices = new VoiceState[SubtractiveSynth.SlotCount];
        readonly VoiceEvent[] _events = new VoiceEvent[SynthMonitor.EventRingLength];
        long _eventCursor;
        long _monitorId;
        long _eventsLost;
        long _eventsRaised;
        bool _fresh = true;
        readonly float[] _bandValues = new float[Dsp.BandEnergyMeter.Bands];
        long _bandsBlock = -1;
        /// <summary>The generator this component asked for bands, while it asks.</summary>
        NoteSynthGeneratorBase _bandsAsked;
        long _blockFrame = -1;
        long _engineFrame = -1;
        int _sampleRate = -1;
        int _snapshots;

        /// <summary>The synthesizer read.</summary>
        public NoteSynthGeneratorBase Generator
        {
            get => generator;
            set => generator = value;
        }

        /// <summary>One entry per slot, this frame's snapshot; free slots have voice identifier -1.</summary>
        public IReadOnlyList<VoiceState> Voices => _voices;

        /// <summary>The engine frame at the end of the block the snapshot belongs to; -1 without one.</summary>
        public long BlockFrame => _blockFrame;

        /// <summary>The engine frame playing now, estimated at this frame's snapshot; -1 without an instance.</summary>
        public long EngineFrame => _engineFrame;

        /// <summary>The instance's sample rate at this frame's snapshot; -1 without one.</summary>
        public int SampleRate => _sampleRate;

        /// <summary>Frames in which a snapshot was read from a running instance.</summary>
        public int Snapshots => _snapshots;

        /// <summary>A note's first sample (phase 4, M6): <see cref="VoiceEvent.value0"/> its pitch, <see cref="VoiceEvent.value1"/> its velocity.</summary>
        public event Action<VoiceEvent> VoiceStarted;
        /// <summary>A note went into release.</summary>
        public event Action<VoiceEvent> VoiceReleased;
        /// <summary>A note fell silent: its release ended, or the fade after a steal.</summary>
        public event Action<VoiceEvent> VoiceEnded;
        /// <summary>Another note took a note's slot (<see cref="VoiceEvent.otherVoiceId"/>); its fade ends with <see cref="VoiceEnded"/>.</summary>
        public event Action<VoiceEvent> VoiceStolen;

        /// <summary>Events this component missed because it fell more than <see cref="SynthMonitor.EventRingLength"/> behind (a frame that long).</summary>
        public long EventsLost => _eventsLost;

        /// <summary>Events raised since it was enabled.</summary>
        public long EventsRaised => _eventsRaised;

        /// <summary>
        /// The output's energy in eight octave bands, 62.5 Hz to 8 kHz (mean squares over the latest
        /// block, a sine of amplitude A at a centre reading A² / 2): this frame's, while
        /// <see cref="bands"/> is set and measured; empty otherwise (phase 4, M7).
        /// </summary>
        public IReadOnlyList<float> Bands => _bandsBlock >= 0 && bands ? _bandValues : Array.Empty<float>();

        /// <summary>The block the band energies belong to; -1 when there are none.</summary>
        public long BandsBlock => bands ? _bandsBlock : -1;

        /// <summary>A band's energy in decibels (10 log10 of its mean square; a full-scale sine at its centre reads −3 dB); −120 when there is none or it is silent.</summary>
        public float BandDb(int band)
        {
            if (!bands || _bandsBlock < 0 || band < 0 || band >= _bandValues.Length) return -120f;
            float m = _bandValues[band];
            return m > 1e-12f ? 10f * Mathf.Log10(m) : -120f;
        }

        /// <summary>The slot holding the note with this identifier (sounding, released or fading after a steal).</summary>
        public bool TryGetVoice(int voiceId, out VoiceState voice)
        {
            if (voiceId >= 0)
            {
                for (int v = 0; v < _voices.Length; v++)
                {
                    if (_voices[v].voiceId != voiceId) continue;
                    voice = _voices[v];
                    return true;
                }
            }
            voice = default;
            return false;
        }

        /// <summary>
        /// Seconds from an engine frame (a voice's <see cref="VoiceState.startFrame"/>, say) to the
        /// frame playing now, as estimated at this frame's snapshot; negative for a frame still ahead.
        /// 0 without an instance.
        /// </summary>
        public double SecondsSince(long engineFrame) =>
            _engineFrame < 0 || _sampleRate <= 0 ? 0.0 : (_engineFrame - engineFrame) / (double)_sampleRate;

        void Awake()
        {
            if (generator == null) generator = GetComponent<NoteSynthGeneratorBase>();
            Clear();
        }

        void OnEnable() => _fresh = true;

        void OnDisable() => AskBands(null);

        /// <summary>Keeps the band request in step with <see cref="bands"/> and the generator: one request, to the generator read, while set.</summary>
        void AskBands(NoteSynthGeneratorBase wanted)
        {
            if (wanted == _bandsAsked) return;
            if (_bandsAsked != null) _bandsAsked.ReleaseBands();
            _bandsAsked = wanted;
            if (_bandsAsked != null) _bandsAsked.RequestBands();
            _bandsBlock = -1;
        }

        void Update() => Refresh();

        /// <summary>Takes the snapshot now (done each frame in <c>Update</c>; tests may call it).</summary>
        public void Refresh()
        {
            AskBands(bands && isActiveAndEnabled ? generator : null);
            if (generator == null || generator.ReadVoices(_voices, out long blockFrame) == 0)
            {
                Clear();
                _fresh = false;
                return;
            }
            _blockFrame = blockFrame;
            _engineFrame = generator.EstimatedEngineFrame;
            _sampleRate = generator.SampleRate;
            _snapshots++;
            if (bands && !generator.ReadBands(_bandValues, out _bandsBlock)) _bandsBlock = -1;
            RaiseEvents();
        }

        void RaiseEvents()
        {
            for (int pass = 0; pass < 3; pass++)
            {
                long cursor = _eventCursor;
                int n = generator.ReadVoiceEvents(ref cursor, _events, out long lost, out long monitorId);
                if (monitorId != _monitorId)
                {
                    // Another instance: start again, from now on a first read, else from its first event.
                    _monitorId = monitorId;
                    _eventCursor = _fresh ? generator.VoiceEventsWritten : 0;
                    _fresh = false;
                    continue;
                }
                _fresh = false;
                _eventCursor = cursor;
                _eventsLost += lost;
                for (int i = 0; i < n; i++) Raise(_events[i]);
                if (n < _events.Length) return;
            }
        }

        void Raise(in VoiceEvent e)
        {
            Action<VoiceEvent> handler = e.kind switch
            {
                VoiceEventKind.Started => VoiceStarted,
                VoiceEventKind.Released => VoiceReleased,
                VoiceEventKind.Ended => VoiceEnded,
                VoiceEventKind.Stolen => VoiceStolen,
                _ => null,
            };
            _eventsRaised++;
            if (handler == null) return;
            // One listener's failure does not keep the others, or the next events, from being raised.
            try { handler(e); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        void Clear()
        {
            _bandsBlock = -1;
            for (int v = 0; v < _voices.Length; v++) _voices[v] = new VoiceState { voiceId = -1 };
            _blockFrame = _engineFrame = -1;
            _sampleRate = -1;
        }
    }
}
