// SPDX-License-Identifier: MIT

using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// Piano keyboard with any number of simultaneous note instances (phase 2 plan §7.3).
    /// Behaviour in <see cref="PianoKeyboardModel"/>. Every pointer press starts an instance,
    /// raises <see cref="notePressed"/>, and captures that pointer: its moves raise
    /// <see cref="noteMoved"/> (expression, also off the keyboard), its release or cancel raises
    /// <see cref="noteReleased"/>. Each live instance is drawn as a marker at its pointer with a
    /// line from its press point. <see cref="SetExternalNote"/> lights keys played from elsewhere.
    /// Colours: <c>--keyboard-white-color</c>, <c>--keyboard-black-color</c>,
    /// <c>--keyboard-line-color</c>, <c>--keyboard-held-color</c>,
    /// <c>--keyboard-external-color</c>, <c>--keyboard-marker-color</c>.
    /// </summary>
    [UxmlElement]
    public partial class PianoKeyboard : VisualElement
    {
        public const string UssClassName = "sound-keyboard";
        public const string KeysUssClassName = UssClassName + "__keys";
        public const string OctaveUssClassName = UssClassName + "__octave";
        public const string OctaveButtonUssClassName = UssClassName + "__octave-button";
        public const string RangeUssClassName = UssClassName + "__range";

        readonly CustomStyleProperty<Color> _whiteProperty = new CustomStyleProperty<Color>("--keyboard-white-color");
        readonly CustomStyleProperty<Color> _blackProperty = new CustomStyleProperty<Color>("--keyboard-black-color");
        readonly CustomStyleProperty<Color> _lineProperty = new CustomStyleProperty<Color>("--keyboard-line-color");
        readonly CustomStyleProperty<Color> _heldProperty = new CustomStyleProperty<Color>("--keyboard-held-color");
        readonly CustomStyleProperty<Color> _externalProperty = new CustomStyleProperty<Color>("--keyboard-external-color");
        readonly CustomStyleProperty<Color> _markerProperty = new CustomStyleProperty<Color>("--keyboard-marker-color");

        readonly PianoKeyboardModel _model = new PianoKeyboardModel();
        readonly VisualElement _keys;
        readonly Label _range;
        int _lowest = 48;
        int _octaves = 2;
        int _whiteKeys;
        Color _white = new Color(0.86f, 0.87f, 0.89f);
        Color _black = new Color(0.1f, 0.11f, 0.13f);
        Color _line = new Color(0.3f, 0.32f, 0.36f);
        Color _held = new Color(0.31f, 0.7f, 1f);
        Color _external = new Color(1f, 0.7f, 0.28f);
        Color _marker = new Color(1f, 0.35f, 0.35f);

        /// <summary>A pointer pressed a key: a new instance.</summary>
        public event Action<NoteInstance> notePressed;
        /// <summary>An instance's pointer moved: its expressions changed.</summary>
        public event Action<NoteInstance> noteMoved;
        /// <summary>An instance ended (release, cancel, lost capture, or the keyboard leaving its panel).</summary>
        public event Action<NoteInstance> noteReleased;
        /// <summary>The range moved; the argument is the new lowest note.</summary>
        public event Action<int> rangeChanged;

        public PianoKeyboardModel Model => _model;

        /// <summary>The element that draws the keys and receives their pointer events.</summary>
        public VisualElement Keys => _keys;

        [UxmlAttribute("lowest-note")]
        public int lowestNote
        {
            get => _model.LowestNote;
            set
            {
                _lowest = value;
                ApplyRange();
            }
        }

        /// <summary>Whole octaves from a C; used while <see cref="whiteKeys"/> is 0.</summary>
        [UxmlAttribute]
        public int octaves
        {
            get => _model.Octaves;
            set
            {
                _octaves = value;
                ApplyRange();
            }
        }

        /// <summary>
        /// A number of white keys (2 or more) from the white key at <see cref="lowestNote"/>, in
        /// place of whole octaves; 0 for whole octaves (phase 3, M5).
        /// </summary>
        [UxmlAttribute("white-keys")]
        public int whiteKeys
        {
            get => _whiteKeys;
            set
            {
                _whiteKeys = Math.Max(0, value);
                ApplyRange();
            }
        }

        // The attributes may arrive in any order: keep what was asked and apply it as a whole.
        void ApplyRange()
        {
            if (_whiteKeys >= 2) _model.SetRange(_lowest, _whiteKeys);
            else
            {
                _model.Octaves = _octaves;
                _model.LowestNote = _lowest;
            }
            UpdateRange();
            _keys?.MarkDirtyRepaint();
        }

        /// <summary>
        /// Shows <paramref name="count"/> white keys from the current lowest key (the compact
        /// layout fits the count to the keyboard's width). Raises <see cref="rangeChanged"/> when
        /// the range changed.
        /// </summary>
        public void SetWhiteKeyCount(int count)
        {
            int lowest = _model.LowestNote, highest = _model.HighestNote;
            _lowest = lowest;
            whiteKeys = count;
            if (_model.LowestNote != lowest || _model.HighestNote != highest) rangeChanged?.Invoke(_model.LowestNote);
        }

        public PianoKeyboard()
        {
            AddToClassList(UssClassName);
            var octave = new VisualElement();
            octave.AddToClassList(OctaveUssClassName);
            var up = new Button(() => ShiftOctave(1)) { text = "+", name = "octaveUp" };
            var down = new Button(() => ShiftOctave(-1)) { text = "−", name = "octaveDown" };
            up.AddToClassList(OctaveButtonUssClassName);
            down.AddToClassList(OctaveButtonUssClassName);
            _range = new Label();
            _range.AddToClassList(RangeUssClassName);
            octave.Add(up);
            octave.Add(_range);
            octave.Add(down);

            _keys = new VisualElement { name = "keys" };
            _keys.AddToClassList(KeysUssClassName);
            _keys.generateVisualContent += Draw;
            _keys.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                _model.Width = _keys.contentRect.width;
                _model.Height = _keys.contentRect.height;
            });
            _keys.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _keys.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _keys.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _keys.RegisterCallback<PointerCancelEvent>(OnPointerCancel);
            _keys.RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
            RegisterCallback<DetachFromPanelEvent>(_ => ReleaseAll());
            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyleResolved);

            Add(octave);
            Add(_keys);
            UpdateRange();
        }

        public static string NoteName(int note) => PianoKeyboardModel.NoteName(note);

        void UpdateRange()
        {
            if (_range != null) _range.text = NoteName(_model.LowestNote) + "\n" + NoteName(_model.HighestNote);
        }

        /// <summary>Moves the range by whole octaves; notes held keep sounding at their notes.</summary>
        public void ShiftOctave(int octaves)
        {
            if (!_model.ShiftOctave(octaves)) return;
            _lowest = _model.LowestNote;
            UpdateRange();
            _keys.MarkDirtyRepaint();
            rangeChanged?.Invoke(_model.LowestNote);
        }

        /// <summary>Lights (or unlights) the key of a note played by another input.</summary>
        public void SetExternalNote(int note, bool on)
        {
            _model.SetExternalNote(note, on);
            _keys.MarkDirtyRepaint();
        }

        public void ClearExternalNotes()
        {
            _model.ClearExternalNotes();
            _keys.MarkDirtyRepaint();
        }

        /// <summary>Ends every live instance, raising <see cref="noteReleased"/> for each.</summary>
        public void ReleaseAll()
        {
            foreach (NoteInstance i in _model.ReleaseAll())
            {
                ReleaseCapture(i.pointerId);
                noteReleased?.Invoke(i);
            }
            _keys.MarkDirtyRepaint();
        }

        // Instances made through the model directly may carry ids outside the panel's pointer range.
        void ReleaseCapture(int pointerId)
        {
            if (pointerId >= 0 && pointerId < PointerId.maxPointers && _keys.HasPointerCapture(pointerId))
                _keys.ReleasePointer(pointerId);
        }

        Vector2 Local(Vector3 panelPosition) => _keys.WorldToLocal(panelPosition);

        /// <summary>
        /// A pointer pressed at a point in the keys' local coordinates: what a pointer-down
        /// does, without capturing the pointer. Raises the events; returns the new instance or null.
        /// </summary>
        public NoteInstance Press(int pointerId, Vector2 local)
        {
            NoteInstance instance = _model.Press(pointerId, local, out NoteInstance released);
            if (released != null) noteReleased?.Invoke(released);
            if (instance != null) notePressed?.Invoke(instance);
            _keys.MarkDirtyRepaint();
            return instance;
        }

        /// <summary>The pointer moved to a point in the keys' local coordinates; raises <see cref="noteMoved"/>.</summary>
        public NoteInstance Move(int pointerId, Vector2 local)
        {
            NoteInstance instance = _model.Move(pointerId, local);
            if (instance == null) return null;
            noteMoved?.Invoke(instance);
            _keys.MarkDirtyRepaint();
            return instance;
        }

        /// <summary>The pointer was released or cancelled; raises <see cref="noteReleased"/>.</summary>
        public NoteInstance Release(int pointerId)
        {
            NoteInstance instance = _model.Release(pointerId);
            if (instance == null) return null;
            ReleaseCapture(pointerId);
            noteReleased?.Invoke(instance);
            _keys.MarkDirtyRepaint();
            return instance;
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (Press(e.pointerId, Local(e.position)) == null) return;
            _keys.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent e) => Move(e.pointerId, Local(e.position));

        void OnPointerUp(PointerUpEvent e) => Release(e.pointerId);

        void OnPointerCancel(PointerCancelEvent e) => Release(e.pointerId);

        void OnPointerCaptureOut(PointerCaptureOutEvent e) => Release(e.pointerId);

        void OnCustomStyleResolved(CustomStyleResolvedEvent e)
        {
            ICustomStyle s = e.customStyle;
            if (s.TryGetValue(_whiteProperty, out Color c)) _white = c;
            if (s.TryGetValue(_blackProperty, out c)) _black = c;
            if (s.TryGetValue(_lineProperty, out c)) _line = c;
            if (s.TryGetValue(_heldProperty, out c)) _held = c;
            if (s.TryGetValue(_externalProperty, out c)) _external = c;
            if (s.TryGetValue(_markerProperty, out c)) _marker = c;
            _keys.MarkDirtyRepaint();
        }

        Color KeyColor(int note, Color normal) =>
            _model.IsHeld(note) ? _held : _model.IsExternal(note) ? _external : normal;

        void Draw(MeshGenerationContext context)
        {
            Rect area = _keys.contentRect;
            if (area.width < 1f || area.height < 1f) return;
            Painter2D p = context.painter2D;
            int low = _model.LowestNote, high = _model.HighestNote;

            for (int note = low; note <= high; note++)
            {
                if (PianoKeyboardModel.IsBlack(note)) continue;
                Rect r = _model.KeyRect(note);
                p.fillColor = KeyColor(note, _white);
                p.strokeColor = _line;
                p.lineWidth = 1f;
                Rectangle(p, r);
                p.Fill();
                p.Stroke();
            }
            for (int note = low; note <= high; note++)
            {
                if (!PianoKeyboardModel.IsBlack(note)) continue;
                p.fillColor = KeyColor(note, _black);
                Rectangle(p, _model.KeyRect(note));
                p.Fill();
            }

            foreach (NoteInstance i in _model.Instances)
            {
                p.strokeColor = _marker;
                p.lineWidth = 2f;
                p.BeginPath();
                p.MoveTo(i.pressPoint);
                p.LineTo(i.point);
                p.Stroke();
                p.fillColor = _marker;
                p.BeginPath();
                p.Arc(i.pressPoint, 3f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
                p.lineWidth = 3f;
                p.BeginPath();
                p.Arc(i.point, 11f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Stroke();
            }
        }

        static void Rectangle(Painter2D p, Rect r)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
        }
    }
}
