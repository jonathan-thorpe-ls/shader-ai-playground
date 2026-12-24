using System;
using System.Collections.Generic;
using System.Text;
using Sonosthesia.Instrument;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Pitch;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>
    /// Scene 3 of Virtual Instrument Phase 2, <c>3 Kit And Bars</c>: mallets under gravity let
    /// fall onto the elements of struck layouts, one every period, from a height. Each layout in
    /// turn plays a run: the elements named in its pattern by their label (a groove on a drum kit),
    /// or every element in rising pitch and back (a marimba). The elements are read from the
    /// layouts as they are at each drop, so a layout changed while it plays is played as it is. What a
    /// mallet does after its strike is physics. A click on an element drops a mallet on it; 1 and
    /// 2 change the patch; R starts the runs again.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Layout Dropper")]
    public sealed class LayoutDropper : MonoBehaviour, IDemoStatus
    {
        public const float DropHeight = 0.25f;

        [Serializable]
        public sealed class Run
        {
            public PitchedLayout layout;
            [Tooltip("The elements played, by label, in order (Kick, Snare...). Empty: every element in rising pitch, then down again.")]
            public string[] pattern = Array.Empty<string>();
        }

        [SerializeField] private Run[] runs = Array.Empty<Run>();
        [SerializeField] private Rigidbody[] mallets = Array.Empty<Rigidbody>();
        [SerializeField] private GestureVoices voices;
        [SerializeField] private GestureResponse[] responses = Array.Empty<GestureResponse>();
        [SerializeField] private Camera view;
        [Tooltip("Seconds between two drops.")]
        [Min(0.1f)] [SerializeField] private float period = 0.4f;
        [Tooltip("Seconds of rest after each run.")]
        [Min(0f)] [SerializeField] private float pause = 0.8f;
        [Tooltip("Seconds a mallet stays on the instrument after it is let go, before it is put away: time for its strike and the start of its bounce, not for a second strike.")]
        [Min(0.1f)] [SerializeField] private float life = 0.3f;
        [Tooltip("Seconds before the first drop, for the audio engine to start.")]
        [Min(0f)] [SerializeField] private float leadIn = 1f;

        private readonly List<PitchedElement> _elements = new();
        private readonly List<PitchedElement> _targets = new();
        /// <summary>The identifiers of the targets: an element made again (another shape) is found by it.</summary>
        private readonly List<int> _targetIds = new();
        private float[] _droppedAt = Array.Empty<float>();
        private float _time;
        private float _clock;
        private int _run = -1;
        private int _index = -1;
        private int _mallet;
        private int _response;
        private PitchedElement _last;

        public int Drops { get; private set; }
        public int Runs { get; private set; }
        public PitchedElement Last => _last;
        /// <summary>True between the last drop of a run and the start of the next.</summary>
        public bool Resting => _run >= 0 && _clock >= _targets.Count * period;
        public float Period => period;

        public void Configure(Run[] played, Rigidbody[] bodies, GestureVoices consumer, GestureResponse[] patches, Camera camera, float seconds = 0.4f)
        {
            runs = played ?? Array.Empty<Run>();
            mallets = bodies ?? Array.Empty<Rigidbody>();
            voices = consumer;
            responses = patches ?? Array.Empty<GestureResponse>();
            view = camera;
            period = seconds;
        }

        private void OnEnable()
        {
            _clock = -leadIn;
            _run = -1;
            _index = -1;
            _time = 0f;
            _droppedAt = new float[mallets.Length];
            for (int i = 0; i < mallets.Length; i++)
            {
                _droppedAt[i] = float.NegativeInfinity;
                Park(i);
            }
        }

        /// <summary>Puts a mallet away, still, below the scene.</summary>
        private void Park(int i)
        {
            Rigidbody body = mallets[i];
            if (body == null) return;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
            body.useGravity = false;
            Vector3 away = transform.position + new Vector3(0.2f * i, -2f, 0f);
            body.position = away;
            body.transform.position = away;
        }

        private void FixedUpdate() => Step(Time.fixedDeltaTime);

        /// <summary>Moves the schedule by a step of time: the physics step, or a test.</summary>
        public void Step(float dt)
        {
            if (runs.Length == 0 || mallets.Length == 0) return;
            _time += dt;
            for (int i = 0; i < _droppedAt.Length; i++)
                if (_droppedAt[i] > float.NegativeInfinity && _time - _droppedAt[i] > life)
                {
                    _droppedAt[i] = float.NegativeInfinity;
                    Park(i);
                }
            _clock += dt;
            if (_clock < 0f) return;
            if (_run < 0 || _clock >= _targets.Count * period + pause) NextRun();
            int index = Mathf.FloorToInt(_clock / period);
            if (index == _index || index >= _targets.Count) return;
            _index = index;
            PitchedElement target = _targets[index];
            if (target == null && runs[_run].layout != null) target = _targets[index] = runs[_run].layout.ElementOf(_targetIds[index]);
            if (target == null || !target.isActiveAndEnabled) return;
            DropOn(target);
        }

        private void NextRun()
        {
            _run = (_run + 1) % runs.Length;
            _clock = 0f;
            _index = -1;
            Runs++;
            CollectTargets();
            _targetIds.Clear();
            foreach (PitchedElement e in _targets) _targetIds.Add(e.Id);
        }

        private void CollectTargets()
        {
            _targets.Clear();
            Run run = runs[_run];
            if (run?.layout == null) return;
            run.layout.GetElements(_elements);
            if (run.pattern != null && run.pattern.Length > 0)
            {
                foreach (string label in run.pattern)
                    foreach (PitchedElement e in _elements)
                        if (e.WritesChannel && string.Equals(e.Label, label, StringComparison.OrdinalIgnoreCase))
                        {
                            _targets.Add(e);
                            break;
                        }
                return;
            }
            foreach (PitchedElement e in _elements)
                if (e.WritesChannel)
                    _targets.Add(e);
            _targets.Sort((a, b) => a.Pitch.CompareTo(b.Pitch));
            for (int i = _targets.Count - 2; i >= 0; i--) _targets.Add(_targets[i]);
        }

        /// <summary>Where a mallet is let go above an element: over its centre, above its top.</summary>
        public static Vector3 DropPoint(PitchedElement target)
        {
            Bounds b = target.TryGetComponent(out Collider c) ? c.bounds : new Bounds(target.transform.position, Vector3.zero);
            return new Vector3(b.center.x, b.max.y + DropHeight, b.center.z);
        }

        public void DropOn(PitchedElement target)
        {
            if (_droppedAt.Length != mallets.Length) OnEnable();
            Rigidbody body = mallets[_mallet];
            _droppedAt[_mallet] = _time;
            _mallet = (_mallet + 1) % mallets.Length;
            Vector3 at = DropPoint(target);
            body.isKinematic = false;
            body.useGravity = true;
            body.position = at;
            body.transform.position = at;
            body.rotation = Quaternion.identity;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            _last = target;
            Drops++;
        }

        private void Use(int response)
        {
            if (voices == null || response < 0 || response >= responses.Length || responses[response] == null) return;
            _response = response;
            voices.SetResponse(responses[response], applyPatch: true);
        }

#if ENABLE_INPUT_SYSTEM
        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.digit1Key.wasPressedThisFrame) Use(0);
                if (keys.digit2Key.wasPressedThisFrame) Use(1);
                if (keys.rKey.wasPressedThisFrame) OnEnable();
            }
            Mouse mouse = Mouse.current;
            if (mouse == null || view == null || mallets.Length == 0 || !mouse.leftButton.wasPressedThisFrame) return;
            Ray ray = view.ScreenPointToRay(mouse.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit, 20f) && hit.collider.GetComponentInParent<PitchedElement>() is PitchedElement element)
                DropOn(element);
        }
#endif

        public string Status
        {
            get
            {
                StringBuilder s = new();
                string patch = responses.Length > _response && responses[_response] != null ? responses[_response].name : "?";
                s.Append("Patch: ").Append(patch);
                if (responses.Length > 1) s.Append(" (1/2 to change)");
                s.AppendLine();
                if (_last != null && _last.Layout != null)
                {
                    PitchSetDefinition p = _last.Layout.Definition.pitches;
                    s.Append("Dropped on ").Append(_last.Layout.name).Append(": ").Append(_last.Label).Append(", ")
                        .Append(PitchNotation.Describe(_last.Pitch, p.middleCOctave, p.referenceA4)).AppendLine();
                }
                else s.AppendLine("Starting");
                s.Append("Mouse: click an element to drop a mallet on it; R starts again");
                return s.ToString();
            }
        }
    }
}
