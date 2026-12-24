using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Sonosthesia.Instrument;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Pitch;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>
    /// Plays the elements of one or more layouts with a scripted finger, a touch actor (Virtual
    /// Instrument Phase 2, scenes 1 and 2), and lets the mouse play too. <see cref="Gesture.Press"/>
    /// presses each element that plays, in rising pitch, up and down again: a keyboard.
    /// <see cref="Gesture.Sweep"/> draws the finger through every element of a layout at a steady
    /// speed, then the next layout's: a harp. The elements are read from the layouts as they are
    /// when the scene plays: a layout changed while it plays is followed where it goes, and its run
    /// starts again only when its objects or their order changed. The
    /// keys 1 and 2 change the patch; R gives the finger back to the script after the mouse.
    /// </summary>
    public sealed class LayoutPlayer : MonoBehaviour, IDemoStatus
    {
        public enum Gesture
        {
            Press,
            Sweep,
        }

        /// <summary>Seconds before the first note: the audio engine starts first (Phase 1, scene 1).</summary>
        public const float LeadIn = 1f;
        public const float HoverHeight = 0.025f, PressDepth = 0.008f;
        public const float Descend = 0.06f, Rise = 0.08f;

        [SerializeField] private PitchedLayout[] layouts = Array.Empty<PitchedLayout>();
        [SerializeField] private Transform finger;
        [SerializeField] private Transform mouseFinger;
        [SerializeField] private Gesture gesture = Gesture.Press;
        [Tooltip("Press: seconds each element is held down. Sweep: unused.")]
        [SerializeField, Min(0.01f)] private float hold = 0.3f;
        [Tooltip("Press: seconds between two notes, the finger moving above. Sweep: unused.")]
        [SerializeField, Min(0f)] private float gap = 0.08f;
        [Tooltip("Sweep: metres per second along the path through the elements.")]
        [SerializeField, Min(0.01f)] private float speed = 0.35f;
        [Tooltip("Seconds of rest after each layout's run.")]
        [SerializeField, Min(0f)] private float pause = 1.2f;
        [SerializeField] private GestureVoices voices;
        [SerializeField] private GestureResponse[] responses = Array.Empty<GestureResponse>();
        [SerializeField] private Camera view;

        private readonly List<PitchedElement> _elements = new();
        private readonly List<PitchedElement> _run = new();
        /// <summary>The elements that play, in rising pitch: the run is made of them.</summary>
        private readonly List<PitchedElement> _order = new(), _newOrder = new();
        private readonly List<Vector3> _path = new();
        private float _clock;
        private int _layout = -1;
        private float _runLength;
        private bool _scriptStopped;
        private PitchedElement _current, _mouseOn;
        private int _response;

        public int Runs { get; private set; }
        /// <summary>True between the end of a run and the start of the next.</summary>
        public bool Resting => _layout >= 0 && _clock >= _runLength;
        public int Presses { get; private set; }
        public PitchedElement Current => _current;
        public IReadOnlyList<PitchedLayout> Layouts => layouts;

        public void Configure(PitchedLayout[] played, Transform scripted, Transform mouse, Gesture kind, GestureVoices consumer,
            GestureResponse[] patches, Camera camera, float holdSeconds = 0.3f, float sweepSpeed = 0.35f)
        {
            layouts = played ?? Array.Empty<PitchedLayout>();
            finger = scripted;
            mouseFinger = mouse;
            gesture = kind;
            voices = consumer;
            responses = patches ?? Array.Empty<GestureResponse>();
            view = camera;
            hold = holdSeconds;
            speed = sweepSpeed;
        }

        private bool _rebuilt;

        private void OnEnable()
        {
            _clock = -LeadIn;
            _layout = -1;
            Park(mouseFinger, 1);
            foreach (PitchedLayout layout in layouts)
                if (layout != null) layout.Rebuilt += OnRebuilt;
        }

        private void OnDisable()
        {
            foreach (PitchedLayout layout in layouts)
                if (layout != null) layout.Rebuilt -= OnRebuilt;
        }

        /// <summary>A layout was made again while it played: the run follows its objects, or starts again when they are others or in another order.</summary>
        private void OnRebuilt(PitchedLayout layout) => _rebuilt = true;

        private void FixedUpdate() => Step(Time.fixedDeltaTime);

        /// <summary>Moves the scripted finger by a step of time (called by the physics step, or by a test).</summary>
        public void Step(float dt)
        {
            if (finger == null || layouts.Length == 0 || _scriptStopped) return;
            _clock += dt;
            if (_clock < 0f)
            {
                Park(finger, 0);
                return;
            }
            if (_rebuilt && _layout >= 0)
            {
                _rebuilt = false;
                CollectOrder(layouts[_layout], _newOrder);
                if (_newOrder.SequenceEqual(_order)) Follow();
                else
                {
                    // The same layout's run again, from its first element.
                    _layout--;
                    _current = null;
                    NextRun();
                }
                if (_run.Count == 0) return;
            }
            if (_layout < 0 || _clock >= _runLength + pause)
            {
                _rebuilt = false;
                NextRun();
                if (_run.Count == 0) return;
            }
            if (gesture == Gesture.Press) Press(_clock);
            else Sweep(_clock);
        }

        private void NextRun()
        {
            _layout = (_layout + 1 + layouts.Length) % layouts.Length;
            _clock = 0f;
            Runs++;
            _run.Clear();
            _path.Clear();
            CollectOrder(layouts[_layout], _order);
            _run.AddRange(_order);
            if (gesture == Gesture.Press)
            {
                // Up the scale and down again, the top note once.
                for (int i = _run.Count - 2; i >= 0; i--) _run.Add(_run[i]);
                _runLength = _run.Count * (Descend + hold + Rise + gap);
            }
            else MakePath();
        }

        private void CollectOrder(PitchedLayout layout, List<PitchedElement> order)
        {
            order.Clear();
            if (layout == null) return;
            layout.GetElements(_elements);
            foreach (PitchedElement e in _elements)
                if (e.gameObject.activeInHierarchy && e.WritesChannel)
                    order.Add(e);
            order.Sort((a, b) => a.Pitch.CompareTo(b.Pitch));
        }

        /// <summary>The way of a sweep, through the elements as they stand now.</summary>
        private void MakePath()
        {
            _path.Clear();
            if (_run.Count == 0) return;
            Vector3 first = Centre(_run[0]), last = Centre(_run[^1]);
            Vector3 inward = _run.Count > 1 ? (Centre(_run[1]) - first).normalized : Vector3.right;
            Vector3 outward = _run.Count > 1 ? (last - Centre(_run[^2])).normalized : Vector3.right;
            _path.Add(first - inward * 0.05f);
            foreach (PitchedElement e in _run) _path.Add(Centre(e));
            _path.Add(last + outward * 0.05f);
            _runLength = 0f;
            for (int i = 1; i < _path.Count; i++) _runLength += Vector3.Distance(_path[i - 1], _path[i]);
            _runLength /= speed;
        }

        /// <summary>
        /// The same objects, moved or sized or tuned: a press reads them where they are at each
        /// step; a sweep takes its new way at the same place between the same two of them.
        /// </summary>
        private void Follow()
        {
            if (gesture == Gesture.Press) return;
            float rest = _clock - _runLength;
            float distance = _clock * speed;
            int at = 1;
            float along = 0f;
            for (; at < _path.Count; at++)
            {
                float segment = Vector3.Distance(_path[at - 1], _path[at]);
                if (distance <= segment)
                {
                    along = segment > 0f ? distance / segment : 1f;
                    break;
                }
                distance -= segment;
            }
            bool swept = at >= _path.Count;
            MakePath();
            if (swept)
            {
                _clock = _runLength + Mathf.Max(0f, rest);
                return;
            }
            float before = 0f;
            for (int i = 1; i < at; i++) before += Vector3.Distance(_path[i - 1], _path[i]);
            _clock = (before + along * Vector3.Distance(_path[at - 1], _path[at])) / speed;
        }

        private static Vector3 Centre(PitchedElement e) =>
            e.TryGetComponent(out Renderer r) ? r.bounds.center : e.transform.position;

        /// <summary>The middle of an element's top face, and its up: a finger presses along it (a key's up is the world's; a pad of a dome faces its centre).</summary>
        private static Vector3 Face(PitchedElement e, out Vector3 up)
        {
            Transform t = e.transform;
            up = t.up;
            if (!e.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return t.position;
            Bounds local = filter.sharedMesh.bounds;
            return t.TransformPoint(local.center + new Vector3(0f, local.extents.y, 0f));
        }

        private void Press(float t)
        {
            float each = Descend + hold + Rise + gap;
            int index = Mathf.FloorToInt(t / each);
            if (index >= _run.Count)
            {
                _current = null;
                Hover(_run[^1]);
                return;
            }
            PitchedElement e = _run[index];
            float local = t - index * each;
            Vector3 face = Face(e, out Vector3 up);
            Vector3 above = face + up * HoverHeight;
            Vector3 pressed = face - up * PressDepth;
            if (local < Descend)
            {
                finger.position = Vector3.Lerp(above, pressed, local / Descend);
            }
            else if (local < Descend + hold)
            {
                finger.position = pressed;
                if (_current != e)
                {
                    _current = e;
                    Presses++;
                }
            }
            else if (local < Descend + hold + Rise)
            {
                finger.position = Vector3.Lerp(pressed, above, (local - Descend - hold) / Rise);
            }
            else
            {
                _current = null;
                PitchedElement next = index + 1 < _run.Count ? _run[index + 1] : e;
                Vector3 nextAbove = Face(next, out Vector3 nextUp) + nextUp * HoverHeight;
                finger.position = Vector3.Lerp(above, nextAbove, (local - Descend - hold - Rise) / Mathf.Max(gap, 1e-4f));
            }
        }

        private void Hover(PitchedElement e)
        {
            finger.position = Face(e, out Vector3 up) + up * HoverHeight;
        }

        private void Sweep(float t)
        {
            float distance = t * speed;
            for (int i = 1; i < _path.Count; i++)
            {
                float segment = Vector3.Distance(_path[i - 1], _path[i]);
                if (distance <= segment)
                {
                    finger.position = Vector3.Lerp(_path[i - 1], _path[i], segment > 0f ? distance / segment : 1f);
                    PitchedElement near = null;
                    foreach (PitchedElement e in _run)
                        if ((Centre(e) - finger.position).sqrMagnitude < 0.0004f) near = e;
                    if (near != null && near != _current) Presses++;
                    _current = near;
                    return;
                }
                distance -= segment;
            }
            if (_path.Count > 0) finger.position = _path[^1];
            _current = null;
        }

        /// <summary>Puts a finger well away from every layout.</summary>
        private void Park(Transform t, int which)
        {
            if (t != null) t.position = transform.position + new Vector3(which * 0.3f, -2f, 0f);
        }

        // ------------------------------------------------------------------ mouse and keys

        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.digit1Key.wasPressedThisFrame) Use(0);
                if (keys.digit2Key.wasPressedThisFrame) Use(1);
                if (keys.rKey.wasPressedThisFrame)
                {
                    _scriptStopped = false;
                    _clock = 0f;
                    _layout = -1;
                }
            }
            Mouse mouse = Mouse.current;
            if (mouse == null || view == null || mouseFinger == null) return;
            if (mouse.leftButton.isPressed)
            {
                Ray ray = view.ScreenPointToRay(mouse.position.ReadValue());
                if (Physics.Raycast(ray, out RaycastHit hit, 20f) && hit.collider.GetComponentInParent<PitchedElement>() is PitchedElement element &&
                    element.Layout != null && Array.IndexOf(layouts, element.Layout) >= 0)
                {
                    if (!_scriptStopped)
                    {
                        _scriptStopped = true;
                        Park(finger, 0);
                    }
                    _mouseOn = element;
                    mouseFinger.position = hit.point - hit.normal * PressDepth;
                    return;
                }
            }
            if (_mouseOn != null)
            {
                _mouseOn = null;
                Park(mouseFinger, 1);
            }
        }

        private void Use(int response)
        {
            if (voices == null || response < 0 || response >= responses.Length || responses[response] == null) return;
            _response = response;
            voices.SetResponse(responses[response], applyPatch: true);
        }

        public string Status
        {
            get
            {
                StringBuilder s = new();
                string patch = responses.Length > _response && responses[_response] != null ? responses[_response].name : "?";
                s.Append("Patch: ").Append(patch);
                if (responses.Length > 1) s.Append(" (1/2 to change)");
                s.AppendLine();
                PitchedElement shown = _mouseOn != null ? _mouseOn : _current;
                if (shown != null && shown.Layout != null)
                {
                    PitchSetDefinition p = shown.Layout.Definition.pitches;
                    s.Append(_mouseOn != null ? "Mouse on " : "Playing ").Append(shown.Layout.name).Append(": ").Append(shown.Label)
                        .Append(", ").Append(PitchNotation.Describe(shown.Pitch, p.middleCOctave, p.referenceA4)).AppendLine();
                }
                else if (_scriptStopped) s.AppendLine("The mouse plays; R gives the finger back to the script");
                else s.AppendLine(_layout >= 0 && _layout < layouts.Length && layouts[_layout] != null ? $"Next: {layouts[_layout].name}" : "Starting");
                s.Append("Mouse: press on an element to play it");
                return s.ToString();
            }
        }
    }
}
