// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4 and §5.6, M13): the resonator's counterpart of NoteSynthState.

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
    public class ResonatorState : SynthStateBase
    {
        [Tooltip("The resonator to read; empty: the one on this object.")]
        [SerializeField] ResonatorGenerator generator;

        readonly ContactState[] _contacts = new ContactState[ScrapedResonator.ContactSlots];
        readonly float[] _modeLevels = new float[SynthMonitor.MaxModes];
        readonly float[] _modeFrequencies = new float[SynthMonitor.MaxModes];
        [NonSerialized] int _modeCount;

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

        protected override SynthGeneratorBase Source => generator;

        protected override void FindSource() => generator = GetComponent<ResonatorGenerator>();

        protected override bool ReadSlots(out long blockFrame)
        {
            if (generator.ReadContacts(_contacts, out blockFrame) == 0) return false;
            _modeCount = generator.ReadModes(_modeLevels, _modeFrequencies, out _);
            return true;
        }

        protected override void ClearSlots()
        {
            for (int c = 0; c < _contacts.Length; c++) _contacts[c] = new ContactState { contactId = -1 };
            for (int k = 0; k < _modeLevels.Length; k++) _modeLevels[k] = _modeFrequencies[k] = 0f;
            _modeCount = 0;
        }

        protected override Action<VoiceEvent> Handler(VoiceEventKind kind) => kind switch
        {
            VoiceEventKind.Started => ContactStarted,
            VoiceEventKind.Released => ContactReleased,
            VoiceEventKind.Ended => ContactEnded,
            VoiceEventKind.Stolen => ContactTaken,
            VoiceEventKind.Struck => Struck,
            _ => null,
        };
    }
}
