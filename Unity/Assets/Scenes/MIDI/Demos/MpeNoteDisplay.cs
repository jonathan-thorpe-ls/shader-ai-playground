using System;
using UnityEngine;

namespace Sonosthesia.Midi.Demos
{
    /// <summary>
    /// Scene 2: the notes of an input decoded in code, with no control channel. An object per
    /// note, taken from a set made by the builder: its pitch (key and bend) moves it along the
    /// row, its pressure sizes it, its slide colours it, its velocity lifts it. An ended note
    /// fades out over <see cref="fade"/> seconds. Allocates nothing once made.
    /// </summary>
    [AddComponentMenu("Sonosthesia/MIDI/Demos/MPE Note Display")]
    public sealed class MpeNoteDisplay : MonoBehaviour, IMidiNoteListener
    {
        [Tooltip("The input read; empty: the first on this object or above.")]
        [SerializeField] private MidiInputComponent input;
        [SerializeField] private MidiNoteDecoderSettings decoding = MidiNoteDecoderSettings.Mpe;
        [Tooltip("The objects shown for notes, used in turn.")]
        [SerializeField] private Renderer[] markers = Array.Empty<Renderer>();
        [SerializeField] private Vector3 from = new(-6f, 0.5f, 0f);
        [SerializeField] private Vector3 to = new(6f, 0.5f, 0f);
        [SerializeField] private Vector2 pitches = new(36f, 96f);
        [SerializeField] private float lift = 1.5f;
        [SerializeField] private Vector2 sizes = new(0.3f, 1.1f);
        [SerializeField] private float fade = 0.4f;
        [SerializeField] private Color dark = new(0.1f, 0.1f, 0.12f);

        private struct Slot
        {
            public int NoteId;
            public bool Live;
            public float Faded;   // seconds since the end
            public MidiNote Note;
        }

        private Slot[] _slots = Array.Empty<Slot>();
        private MidiNoteDecoder _decoder;
        private MaterialPropertyBlock _block;
        private long _interruptions = -1;
        private MidiInputComponent _source;

        public MidiNoteDecoder Decoder => _decoder;

        /// <summary>Notes shown now, fading ones included.</summary>
        public int Shown { get; private set; }

        /// <summary>Notes that found no free object.</summary>
        public int Unshown { get; private set; }

        public void Configure(MidiInputComponent source, MidiNoteDecoderSettings settings, Renderer[] objects, Vector3 left, Vector3 right, Vector2 pitchRange)
        {
            input = source;
            decoding = settings;
            markers = objects;
            from = left;
            to = right;
            pitches = pitchRange;
            _decoder = null;
        }

        /// <summary>The marker of a live note, or null.</summary>
        public Renderer MarkerOf(int noteId)
        {
            for (int i = 0; i < _slots.Length; i++)
                if (_slots[i].Live && _slots[i].NoteId == noteId) return markers[i];
            return null;
        }

        private void Update() => Tick(Time.deltaTime);

        public void Tick(float deltaTime)
        {
            if (_decoder == null)
            {
                _decoder = new MidiNoteDecoder(decoding);
                _slots = new Slot[markers.Length];
                for (int i = 0; i < _slots.Length; i++) _slots[i].Faded = float.PositiveInfinity;
            }
            MidiInputComponent source = MidiInputComponent.Find(this, input);
            if (source != null)
            {
                if (source != _source || source.Interruptions != _interruptions)
                {
                    if (_interruptions >= 0) _decoder.Interrupt(source.Clock.Now, this);
                    _source = source;
                    _interruptions = source.Interruptions;
                }
                foreach (TimedMidiMessage message in source.Messages)
                    _decoder.Process(message, this);
            }
            Show(deltaTime);
        }

        public void OnNoteBegin(in MidiNote note)
        {
            int free = -1;
            float oldest = -1f;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Live) continue;
                // The slot that faded longest ago.
                if (_slots[i].Faded > oldest)
                {
                    oldest = _slots[i].Faded;
                    free = i;
                }
            }
            if (free < 0)
            {
                Unshown++;
                return;
            }
            _slots[free] = new Slot { NoteId = note.Id, Live = true, Faded = 0f, Note = note };
        }

        public void OnNoteChange(in MidiNote note, MidiNoteChange changed)
        {
            for (int i = 0; i < _slots.Length; i++)
                if (_slots[i].Live && _slots[i].NoteId == note.Id) _slots[i].Note = note;
        }

        public void OnNoteEnd(in MidiNote note, MidiNoteEndReason reason)
        {
            for (int i = 0; i < _slots.Length; i++)
                if (_slots[i].Live && _slots[i].NoteId == note.Id)
                {
                    _slots[i].Live = false;
                    _slots[i].Faded = 0f;
                    _slots[i].Note = note;
                }
        }

        public void OnControl(int channel, int controller, int value, long time) { }

        private void Show(float deltaTime)
        {
            _block ??= new MaterialPropertyBlock();
            int shown = 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                ref Slot slot = ref _slots[i];
                Renderer marker = markers[i];
                if (marker == null) continue;
                if (!slot.Live) slot.Faded += deltaTime;
                float level = slot.Live ? 1f : Mathf.Clamp01(1f - slot.Faded / Mathf.Max(0.01f, fade));
                bool visible = level > 0f;
                if (marker.enabled != visible) marker.enabled = visible;
                if (!visible) continue;
                shown++;
                MidiNote note = slot.Note;
                float along = Mathf.InverseLerp(pitches.x, pitches.y, note.Pitch);
                Vector3 at = Vector3.LerpUnclamped(from, to, along) + Vector3.up * (note.Velocity * lift);
                Transform body = marker.transform;
                body.position = at;
                body.localScale = Vector3.one * Mathf.Lerp(sizes.x, sizes.y, note.Pressure);
                DemoGlow.Set(marker, _block, dark, DemoGlow.Hue(0.6f - note.Slide * 0.6f), level * Mathf.Lerp(0.5f, 1f, note.Velocity));
            }
            Shown = shown;
        }
    }
}
