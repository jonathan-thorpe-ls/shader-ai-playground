// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4 and §5.6, M13): the resonator's counterpart of SynthState.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// What the scraped resonator is doing, for a scene to read (phase 4 plan §5.6, M13): each
    /// contact slot's state and each mode's level and frequency, taken once a frame, early
    /// (execution order -100), so every reader of a frame sees the same block; the output's band
    /// energies while <see cref="bands"/> is set. Read from the generator's monitor without a lock;
    /// allocates nothing per frame. It raises what the engine reports, in order, with the engine
    /// frame it happened at: <see cref="ContactStarted"/> (position, pressure),
    /// <see cref="ContactReleased"/>, <see cref="ContactTaken"/> (a fifth contact took its
    /// place), <see cref="ContactEnded"/> (its fade ended) and <see cref="Struck"/> (position, strength). On
    /// its first read it starts from the events written by then; for a later instance (after a
    /// reset) it raises all that instance kept.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [AddComponentMenu("Sonosthesia/Sound/Resonator State")]
    public class ResonatorState : MonoBehaviour
    {
        [Tooltip("The resonator to read; empty: the one on this object.")]
        [SerializeField] ResonatorGenerator generator;
        [Tooltip("Ask for the output's energy in eight octave bands (63 Hz to 8 kHz), measured on the audio thread while asked.")]
        public bool bands;

        readonly ContactState[] _contacts = new ContactState[ScrapedResonator.ContactSlots];
        readonly float[] _modeLevels = new float[SynthMonitor.MaxModes];
        readonly float[] _modeFrequencies = new float[SynthMonitor.MaxModes];
        int _modeCount;
        readonly VoiceEvent[] _events = new VoiceEvent[SynthMonitor.EventRingLength];
        long _eventCursor;
        long _monitorId;
        long _eventsLost;
        long _eventsRaised;
        bool _fresh = true;
        readonly float[] _bandValues = new float[Dsp.BandEnergyMeter.Bands];
        long _bandsBlock = -1;
        ResonatorGenerator _bandsAsked;
        long _blockFrame = -1;
        long _engineFrame = -1;
        int _sampleRate = -1;
        int _snapshots;

        /// <summary>The resonator read.</summary>
        public ResonatorGenerator Generator
        {
            get => generator;
            set => generator = value;
        }

        /// <summary>One entry per contact slot, this frame's snapshot; free slots have contact identifier -1.</summary>
        public IReadOnlyList<ContactState> Contacts => _contacts;

        /// <summary>Contacts touching in this frame's snapshot.</summary>
        public int TouchingCount
        {
            get
            {
                int n = 0;
                for (int c = 0; c < _contacts.Length; c++) if (_contacts[c].touching) n++;
                return n;
            }
        }

        /// <summary>Each mode's peak over the latest block (the first <see cref="ModeCount"/> are sounding).</summary>
        public IReadOnlyList<float> ModeLevels => _modeLevels;

        /// <summary>Each mode's frequency in hertz (the first <see cref="ModeCount"/> are sounding).</summary>
        public IReadOnlyList<float> ModeFrequencies => _modeFrequencies;

        /// <summary>The modes sounding (the <c>Modes</c> parameter as applied); 0 without an instance.</summary>
        public int ModeCount => _modeCount;

        /// <summary>The engine frame at the end of the block the snapshot belongs to; -1 without one.</summary>
        public long BlockFrame => _blockFrame;

        /// <summary>The engine frame playing now, estimated at this frame's snapshot; -1 without an instance.</summary>
        public long EngineFrame => _engineFrame;

        /// <summary>The instance's sample rate at this frame's snapshot; -1 without one.</summary>
        public int SampleRate => _sampleRate;

        /// <summary>Frames in which a snapshot was read from a running instance.</summary>
        public int Snapshots => _snapshots;

        /// <summary>A contact's first sample: <see cref="VoiceEvent.voiceId"/> its identifier, <see cref="VoiceEvent.value0"/> its position, <see cref="VoiceEvent.value1"/> its pressure.</summary>
        public event Action<VoiceEvent> ContactStarted;
        /// <summary>A contact was released (contact-off, or all contacts off).</summary>
        public event Action<VoiceEvent> ContactReleased;
        /// <summary>A fifth contact took a touching contact's place (<see cref="VoiceEvent.otherVoiceId"/> the new one); it fades, and its end is raised by <see cref="ContactEnded"/>.</summary>
        public event Action<VoiceEvent> ContactTaken;
        /// <summary>A contact's excitation fell silent: the fade after its release or after it was taken ended, or its slot was needed.</summary>
        public event Action<VoiceEvent> ContactEnded;
        /// <summary>A strike's first sample: <see cref="VoiceEvent.value0"/> its position, <see cref="VoiceEvent.value1"/> its strength.</summary>
        public event Action<VoiceEvent> Struck;

        /// <summary>Events this component missed because it fell more than <see cref="SynthMonitor.EventRingLength"/> behind.</summary>
        public long EventsLost => _eventsLost;

        /// <summary>Events raised since it was enabled.</summary>
        public long EventsRaised => _eventsRaised;

        /// <summary>The output's energy in eight octave bands (as <see cref="SynthState.Bands"/>): this frame's, while <see cref="bands"/> is set and measured; empty otherwise.</summary>
        public IReadOnlyList<float> Bands => _bandsBlock >= 0 && bands ? _bandValues : Array.Empty<float>();

        /// <summary>The block the band energies belong to; -1 when there are none.</summary>
        public long BandsBlock => bands ? _bandsBlock : -1;

        /// <summary>A band's energy in decibels; −120 when there is none or it is silent.</summary>
        public float BandDb(int band)
        {
            if (!bands || _bandsBlock < 0 || band < 0 || band >= _bandValues.Length) return -120f;
            float m = _bandValues[band];
            return m > 1e-12f ? 10f * Mathf.Log10(m) : -120f;
        }

        /// <summary>A mode's peak in decibels (20 log10); −120 when it is silent or not sounding.</summary>
        public float ModeDb(int mode)
        {
            if (mode < 0 || mode >= _modeCount) return -120f;
            float m = _modeLevels[mode];
            return m > 1e-6f ? 20f * Mathf.Log10(m) : -120f;
        }

        /// <summary>The slot holding the contact with this identifier (touching, or fading after its release).</summary>
        public bool TryGetContact(int contactId, out ContactState contact)
        {
            if (contactId >= 0)
            {
                for (int c = 0; c < _contacts.Length; c++)
                {
                    if (_contacts[c].contactId != contactId) continue;
                    contact = _contacts[c];
                    return true;
                }
            }
            contact = default;
            return false;
        }

        /// <summary>Seconds from an engine frame to the frame playing now, as estimated at this frame's snapshot; 0 without an instance.</summary>
        public double SecondsSince(long engineFrame) =>
            _engineFrame < 0 || _sampleRate <= 0 ? 0.0 : (_engineFrame - engineFrame) / (double)_sampleRate;

        void Awake()
        {
            if (generator == null) generator = GetComponent<ResonatorGenerator>();
            Clear();
        }

        void OnEnable() => _fresh = true;

        void OnDisable() => AskBands(null);

        void AskBands(ResonatorGenerator wanted)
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
            if (generator == null || generator.ReadContacts(_contacts, out long blockFrame) == 0)
            {
                Clear();
                _fresh = false;
                return;
            }
            _blockFrame = blockFrame;
            _modeCount = generator.ReadModes(_modeLevels, _modeFrequencies, out _);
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
                VoiceEventKind.Started => ContactStarted,
                VoiceEventKind.Released => ContactReleased,
                VoiceEventKind.Ended => ContactEnded,
                VoiceEventKind.Stolen => ContactTaken,
                VoiceEventKind.Struck => Struck,
                _ => null,
            };
            _eventsRaised++;
            if (handler == null) return;
            try { handler(e); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        void Clear()
        {
            _bandsBlock = -1;
            for (int c = 0; c < _contacts.Length; c++) _contacts[c] = new ContactState { contactId = -1 };
            for (int k = 0; k < _modeLevels.Length; k++) _modeLevels[k] = _modeFrequencies[k] = 0f;
            _modeCount = 0;
            _blockFrame = _engineFrame = -1;
            _sampleRate = -1;
        }
    }
}
