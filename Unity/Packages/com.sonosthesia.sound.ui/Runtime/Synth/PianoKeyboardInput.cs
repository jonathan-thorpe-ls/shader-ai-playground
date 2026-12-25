// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Connects an on-screen <see cref="PianoKeyboard"/> and wheels to a
    /// <see cref="NoteSynthGeneratorBase"/>, the subtractive or the wavetable synthesizer (phase 2
    /// plan §7.5, §7.8; phase 5, M10). Every note instance gets
    /// its own voice identifier, so one key pressed twice sounds twice and each releases on its
    /// own. A drag on a held key is that note's expression: its <see cref="NoteInstance.x"/> and
    /// <see cref="NoteInstance.y"/> are sent as <see cref="NoteExpression.X"/> and
    /// <see cref="NoteExpression.Y"/> by <see cref="Flush"/>, at most once per call per note and
    /// expression (the panel calls it once per frame). Keys of notes started by other inputs
    /// (computer keyboard, MIDI, a sequence) are lit as external notes; notes this keyboard
    /// started are not lit twice. The pitch wheel sets the instrument's bend
    /// (<see cref="PerformanceControl.Bend"/>; on the subtractive synth over
    /// ±<see cref="BendRangeSemitones"/>), the modulation wheel its wheel, as the MIDI input maps
    /// them; both follow those controls when another input changes them.
    /// </summary>
    public sealed class PianoKeyboardInput : IDisposable
    {
        sealed class Held
        {
            public int voiceId;
            public float sentX, sentY;
        }

        readonly NoteSynthGeneratorBase _synth;
        readonly PianoKeyboard _keyboard;
        readonly Wheel _pitchWheel;
        readonly Wheel _modWheel;
        readonly Dictionary<NoteInstance, Held> _held = new Dictionary<NoteInstance, Held>();
        readonly Dictionary<NoteInstance, int> _voiceIds = new Dictionary<NoteInstance, int>();
        readonly Dictionary<int, int> _externalNotes = new Dictionary<int, int>();
        readonly List<NoteInstance> _moved = new List<NoteInstance>();
        readonly EventCallback<ChangeEvent<float>> _onPitch;
        readonly EventCallback<ChangeEvent<float>> _onMod;
        bool _starting;
        int _sending = -1;

        public float BendRangeSemitones { get; set; } = 2f;

        /// <summary>Voice identifiers of the instances held on the keyboard.</summary>
        public IReadOnlyDictionary<NoteInstance, int> VoiceIds => _voiceIds;

        public PianoKeyboardInput(NoteSynthGeneratorBase synth, PianoKeyboard keyboard, Wheel pitchWheel = null, Wheel modWheel = null)
        {
            _synth = synth ?? throw new ArgumentNullException(nameof(synth));
            _keyboard = keyboard;
            _pitchWheel = pitchWheel;
            _modWheel = modWheel;
            if (_keyboard != null)
            {
                _keyboard.notePressed += OnPressed;
                _keyboard.noteMoved += OnMoved;
                _keyboard.noteReleased += OnReleased;
            }
            _onPitch = e =>
            {
                if (e.target == _pitchWheel) Send(PerformanceControl.Bend, e.newValue);
            };
            _onMod = e =>
            {
                if (e.target == _modWheel) Send(PerformanceControl.ModWheel, e.newValue);
            };
            _pitchWheel?.RegisterValueChangedCallback(_onPitch);
            _modWheel?.RegisterValueChangedCallback(_onMod);
            _synth.NoteStarted += OnNoteStarted;
            _synth.NoteEnded += OnNoteEnded;
            _synth.AllNotesEnded += OnAllNotesEnded;
            _synth.PerformanceChanged += OnPerformanceChanged;
            OnPerformanceChanged(PerformanceControl.Bend);
            OnPerformanceChanged(PerformanceControl.ModWheel);
        }

        public void Dispose()
        {
            if (_keyboard != null)
            {
                _keyboard.notePressed -= OnPressed;
                _keyboard.noteMoved -= OnMoved;
                _keyboard.noteReleased -= OnReleased;
            }
            _pitchWheel?.UnregisterValueChangedCallback(_onPitch);
            _modWheel?.UnregisterValueChangedCallback(_onMod);
            _synth.NoteStarted -= OnNoteStarted;
            _synth.NoteEnded -= OnNoteEnded;
            _synth.AllNotesEnded -= OnAllNotesEnded;
            _synth.PerformanceChanged -= OnPerformanceChanged;
            // When a scene unloads the generator may be destroyed first; its notes went with it.
            if (_synth != null)
                foreach (int id in _voiceIds.Values) _synth.NoteOff(id);
            _voiceIds.Clear();
            _held.Clear();
            _moved.Clear();
        }

        /// <summary>
        /// Sends the expressions of the notes dragged since the last call: for each held note and
        /// expression whose value changed, one <see cref="NoteSynthGeneratorBase.SetNoteExpression"/>
        /// with the latest value. Returns the number sent.
        /// </summary>
        public int Flush()
        {
            int sent = 0;
            foreach (NoteInstance instance in _moved)
            {
                if (!_held.TryGetValue(instance, out Held held)) continue;
                if (instance.x != held.sentX)
                {
                    held.sentX = instance.x;
                    _synth.SetNoteExpression(held.voiceId, NoteExpression.X, instance.x);
                    sent++;
                }
                if (instance.y != held.sentY)
                {
                    held.sentY = instance.y;
                    _synth.SetNoteExpression(held.voiceId, NoteExpression.Y, instance.y);
                    sent++;
                }
            }
            _moved.Clear();
            return sent;
        }

        void OnPressed(NoteInstance instance)
        {
            _starting = true;
            int id;
            try
            {
                id = _synth.NoteOn(instance.note, instance.velocity, Arrival());
            }
            finally
            {
                _starting = false;
            }
            if (id <= 0) return;
            _voiceIds[instance] = id;
            _held[instance] = new Held { voiceId = id };
        }

        void OnMoved(NoteInstance instance)
        {
            if (_held.ContainsKey(instance) && !_moved.Contains(instance)) _moved.Add(instance);
        }

        void OnReleased(NoteInstance instance)
        {
            _held.Remove(instance);
            _moved.Remove(instance);
            if (!_voiceIds.TryGetValue(instance, out int id)) return;
            _voiceIds.Remove(instance);
            if (_synth != null) _synth.NoteOff(id, Arrival());
        }

        /// <summary>
        /// When the pointer input happened (phase 3, M7): UI Toolkit's pointer events carry the time
        /// they were made, during the frame's UI update, so the pointer device's last event time
        /// stands for it; a time older than this frame is taken as now.
        /// </summary>
        static long Arrival()
        {
            UnityEngine.InputSystem.Pointer pointer = UnityEngine.InputSystem.Pointer.current;
            return pointer != null ? SynthArrival.FromInputSystemTimeThisFrame(pointer.lastUpdateTime) : 0;
        }

        void OnNoteStarted(int id, float pitch, float velocity)
        {
            if (_starting || _keyboard == null) return;
            int note = Mathf.RoundToInt(pitch);
            _externalNotes[id] = note;
            _keyboard.SetExternalNote(note, true);
        }

        void OnNoteEnded(int id)
        {
            if (!_externalNotes.TryGetValue(id, out int note)) return;
            _externalNotes.Remove(id);
            _keyboard?.SetExternalNote(note, false);
        }

        void OnAllNotesEnded()
        {
            _externalNotes.Clear();
            _keyboard?.ClearExternalNotes();
        }

        void Send(PerformanceControl control, float value)
        {
            _sending = (int)control;
            try
            {
                _synth.SetPerformance(control, value, BendRangeSemitones);
            }
            finally
            {
                _sending = -1;
            }
        }

        void OnPerformanceChanged(PerformanceControl control)
        {
            if ((int)control == _sending) return;
            if (control == PerformanceControl.Bend && _pitchWheel != null && !_pitchWheel.Model.IsDragging)
                _pitchWheel.SetValueWithoutNotify(_synth.GetPerformance(PerformanceControl.Bend, BendRangeSemitones));
            if (control == PerformanceControl.ModWheel && _modWheel != null && !_modWheel.Model.IsDragging)
                _modWheel.SetValueWithoutNotify(_synth.GetPerformance(PerformanceControl.ModWheel, BendRangeSemitones));
        }
    }
}
