// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// One note held on a <see cref="PianoKeyboard"/>: a pointer pressed a key and has not been
    /// released. The note never changes after the press; dragging is expression.
    /// </summary>
    public sealed class NoteInstance
    {
        /// <summary>Unique within the model that made it, increasing.</summary>
        public int serial;
        public int pointerId;
        /// <summary>MIDI note number of the key pressed.</summary>
        public int note;
        public float velocity;
        /// <summary>Press point and current point, in the keyboard's local coordinates (pixels, y down).</summary>
        public Vector2 pressPoint;
        public Vector2 point;
        /// <summary>Horizontal expression, -1..1: travel since the press over one octave's width.</summary>
        public float x;
        /// <summary>Vertical expression, -1..1: upward travel since the press over the key height.</summary>
        public float y;
    }

    /// <summary>
    /// Geometry and note instances of a piano keyboard, without any visual element (phase 2 plan
    /// §7.3). The range starts on a C (<see cref="LowestNote"/> is a multiple of 12) and covers
    /// <see cref="Octaves"/> octaves plus the top C. Every pointer press starts a new note
    /// instance, whatever is already sounding, so one key pressed by two pointers gives two
    /// instances. Points are in the keyboard's local coordinates: x to the right, y downward,
    /// keys from y = 0 to <see cref="Height"/>.
    /// </summary>
    public sealed class PianoKeyboardModel
    {
        public const float BlackKeyWidthRatio = 0.6f;
        public const float BlackKeyHeightRatio = 0.62f;
        public const float VelocityAtTop = 0.2f;
        public const float VelocityAtBottom = 1f;
        const int WhitesPerOctave = 7;

        readonly List<NoteInstance> _instances = new List<NoteInstance>();
        readonly int[] _external = new int[128];
        int _lowestNote = 48;
        int _octaves = 2;
        int _nextSerial;

        public float Width { get; set; } = 600f;
        public float Height { get; set; } = 120f;

        /// <summary>MIDI note of the lowest key, rounded down to a C and kept so the range stays within 0..127.</summary>
        public int LowestNote
        {
            get => _lowestNote;
            set => _lowestNote = ClampLowest(value, _octaves);
        }

        public int Octaves
        {
            get => _octaves;
            set
            {
                _octaves = Math.Max(1, Math.Min(10, value));
                _lowestNote = ClampLowest(_lowestNote, _octaves);
            }
        }

        public int HighestNote => _lowestNote + 12 * _octaves;
        public int WhiteKeyCount => WhitesPerOctave * _octaves + 1;
        public float WhiteKeyWidth => Width / WhiteKeyCount;
        public float BlackKeyHeight => Height * BlackKeyHeightRatio;
        public float OctaveWidth => WhiteKeyWidth * WhitesPerOctave;

        /// <summary>Live instances, oldest first.</summary>
        public IReadOnlyList<NoteInstance> Instances => _instances;

        static int ClampLowest(int lowest, int octaves)
        {
            int c = (int)Math.Floor(lowest / 12.0) * 12;
            int max = (127 - 12 * octaves) / 12 * 12;
            return Math.Max(0, Math.Min(max, c));
        }

        public static bool IsBlack(int note)
        {
            int pc = ((note % 12) + 12) % 12;
            return pc == 1 || pc == 3 || pc == 6 || pc == 8 || pc == 10;
        }

        /// <summary>Index of a white key from the left; for a black key, the white key to its left.</summary>
        int WhiteIndex(int note)
        {
            int offset = note - _lowestNote;
            int octave = (int)Math.Floor(offset / 12.0);
            int pc = offset - 12 * octave;
            int[] whiteBelow = { 0, 0, 1, 1, 2, 3, 3, 4, 4, 5, 5, 6 };
            return octave * WhitesPerOctave + whiteBelow[pc];
        }

        /// <summary>The key's rectangle in local coordinates.</summary>
        public Rect KeyRect(int note)
        {
            float w = WhiteKeyWidth;
            if (!IsBlack(note)) return new Rect(WhiteIndex(note) * w, 0f, w, Height);
            float bw = w * BlackKeyWidthRatio;
            return new Rect((WhiteIndex(note) + 1) * w - bw * 0.5f, 0f, bw, BlackKeyHeight);
        }

        /// <summary>The note of the key under a point, black keys first; -1 outside the keyboard.</summary>
        public int NoteAt(Vector2 p)
        {
            if (p.x < 0f || p.y < 0f || p.x >= Width || p.y >= Height) return -1;
            int white = Math.Min(WhiteKeyCount - 1, (int)(p.x / WhiteKeyWidth));
            int octave = white / WhitesPerOctave;
            int[] whitePc = { 0, 2, 4, 5, 7, 9, 11 };
            int whiteNote = _lowestNote + 12 * octave + whitePc[white % WhitesPerOctave];
            if (p.y < BlackKeyHeight)
            {
                foreach (int candidate in new[] { whiteNote - 1, whiteNote + 1 })
                    if (candidate >= _lowestNote && candidate <= HighestNote && IsBlack(candidate) && KeyRect(candidate).Contains(p))
                        return candidate;
            }
            return whiteNote;
        }

        /// <summary>Velocity of a press at a point on a key: 0.2 at the top of the key, 1 at its bottom, linear.</summary>
        public float VelocityAt(int note, Vector2 p)
        {
            Rect r = KeyRect(note);
            float t = Mathf.Clamp01((p.y - r.yMin) / r.height);
            return VelocityAtTop + (VelocityAtBottom - VelocityAtTop) * t;
        }

        /// <summary>
        /// A pointer pressed at a point: starts a new instance on the key under it, or returns null
        /// off the keys. If that pointer still holds an instance (a lost release), that one is
        /// released first and returned in <paramref name="released"/>.
        /// </summary>
        public NoteInstance Press(int pointerId, Vector2 p, out NoteInstance released)
        {
            released = Release(pointerId);
            int note = NoteAt(p);
            if (note < 0) return null;
            var instance = new NoteInstance
            {
                serial = ++_nextSerial, pointerId = pointerId, note = note, velocity = VelocityAt(note, p),
                pressPoint = p, point = p,
            };
            _instances.Add(instance);
            return instance;
        }

        public NoteInstance Find(int pointerId)
        {
            foreach (NoteInstance i in _instances)
                if (i.pointerId == pointerId) return i;
            return null;
        }

        /// <summary>
        /// The pointer moved, anywhere (also off the keyboard): updates the instance's point and
        /// expressions. Returns the instance, or null when the pointer holds none.
        /// </summary>
        public NoteInstance Move(int pointerId, Vector2 p)
        {
            NoteInstance i = Find(pointerId);
            if (i == null) return null;
            i.point = p;
            i.x = Mathf.Clamp((p.x - i.pressPoint.x) / OctaveWidth, -1f, 1f);
            i.y = Mathf.Clamp((i.pressPoint.y - p.y) / Height, -1f, 1f);
            return i;
        }

        /// <summary>The pointer was released or cancelled: removes and returns its instance, or null.</summary>
        public NoteInstance Release(int pointerId)
        {
            NoteInstance i = Find(pointerId);
            if (i != null) _instances.Remove(i);
            return i;
        }

        /// <summary>Removes every instance and returns them (for a panel that goes away).</summary>
        public List<NoteInstance> ReleaseAll()
        {
            var all = new List<NoteInstance>(_instances);
            _instances.Clear();
            return all;
        }

        /// <summary>Moves the range by whole octaves; held instances keep their notes.</summary>
        public bool ShiftOctave(int octaves)
        {
            int before = _lowestNote;
            LowestNote = _lowestNote + 12 * octaves;
            return _lowestNote != before;
        }

        /// <summary>Lights or unlights a key for a note played from elsewhere; counts nested ons and offs.</summary>
        public void SetExternalNote(int note, bool on)
        {
            if (note < 0 || note > 127) return;
            _external[note] = Math.Max(0, _external[note] + (on ? 1 : -1));
        }

        public void ClearExternalNotes() => Array.Clear(_external, 0, _external.Length);

        public bool IsExternal(int note) => note >= 0 && note <= 127 && _external[note] > 0;

        public bool IsHeld(int note)
        {
            foreach (NoteInstance i in _instances)
                if (i.note == note) return true;
            return false;
        }
    }
}
