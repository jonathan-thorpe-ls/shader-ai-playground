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
    [AddComponentMenu("Sonosthesia/Sound/Note Synth State")]
    public class NoteSynthState : SynthStateBase
    {
        [Tooltip("The synthesizer to read; empty: the one on this object.")]
        [SerializeField] NoteSynthGeneratorBase generator;

        // Nine slots for both note instruments.
        readonly VoiceState[] _voices = new VoiceState[EngineLimits.SlotCount];

        /// <summary>The synthesizer read.</summary>
        public NoteSynthGeneratorBase Generator
        {
            get => generator;
            set => generator = value;
        }

        /// <summary>One entry per slot, this frame's snapshot; free slots have voice identifier -1.</summary>
        public IReadOnlyList<VoiceState> Voices => _voices;

        /// <summary>A note's first sample (phase 4, M6): <see cref="VoiceEvent.value0"/> its pitch, <see cref="VoiceEvent.value1"/> its velocity.</summary>
        public event Action<VoiceEvent> VoiceStarted;
        /// <summary>A note went into release.</summary>
        public event Action<VoiceEvent> VoiceReleased;
        /// <summary>A note fell silent: its release ended, or the fade after a steal.</summary>
        public event Action<VoiceEvent> VoiceEnded;
        /// <summary>Another note took a note's slot (<see cref="VoiceEvent.otherVoiceId"/>); its fade ends with <see cref="VoiceEnded"/>.</summary>
        public event Action<VoiceEvent> VoiceStolen;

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

        protected override SynthGeneratorBase Source => generator;

        protected override void FindSource() => generator = GetComponent<NoteSynthGeneratorBase>();

        protected override bool ReadSlots(out long blockFrame) => generator.ReadVoices(_voices, out blockFrame) > 0;

        protected override void ClearSlots()
        {
            for (int v = 0; v < _voices.Length; v++) _voices[v] = new VoiceState { voiceId = -1 };
        }

        protected override Action<VoiceEvent> Handler(VoiceEventKind kind) => kind switch
        {
            VoiceEventKind.Started => VoiceStarted,
            VoiceEventKind.Released => VoiceReleased,
            VoiceEventKind.Ended => VoiceEnded,
            VoiceEventKind.Stolen => VoiceStolen,
            _ => null,
        };
    }
}
