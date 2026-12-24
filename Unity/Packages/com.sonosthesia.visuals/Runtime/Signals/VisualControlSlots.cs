using System;
using System.Collections.Generic;
using Sonosthesia.Signals;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Visuals.Signals
{
    /// <summary>
    /// Gives the parts of an effect to Control Signals as slots (Design §3 to §5), so that the routes of a
    /// <see cref="ControlSignalTarget"/> can drive them:
    /// <list type="bullet">
    /// <item><c>visual.&lt;control&gt;</c>: a control, of its own type;</item>
    /// <item><c>visual.&lt;event&gt;</c>: an event, whose payload is its strength; <c>visual.&lt;event&gt;.color</c>, the
    /// colour the next one takes;</item>
    /// <item><c>visual.playRate</c>: the speed of a Visual Effect, 1 as shipped;</item>
    /// <item><c>points.pulse</c>: a point that has already ended, such as a ring from the centre;
    /// <c>points.pulse.value</c>, the value the next one carries.</item>
    /// </list>
    /// Controls are written in Edit Mode too; events and pulses act in Play Mode only. When the target stops
    /// writing, the controls go back to rest.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [DefaultExecutionOrder(ExecutionOrder)]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Visuals/Visual Control Slots")]
    public sealed class VisualControlSlots : MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Color>,
        IControlSlotWriter<Vector3>,
        IControlEventSlotWriter<float>
    {
        /// <summary>After the signal targets (1000), before the controls are applied (1100).</summary>
        public const int ExecutionOrder = 1050;
        public const string Prefix = "visual.";
        public const string ColorSuffix = ".color";
        public const string PlayRateSlot = "visual.playRate";
        public const string PulseSlot = "points.pulse";
        public const string PulseValueSlot = "points.pulse.value";

        private enum Kind : byte
        {
            Control,
            Event,
            EventColor,
            PlayRate,
            Pulse,
            PulseValue
        }

        private readonly struct Entry
        {
            public readonly Kind Kind;
            public readonly int Index;

            public Entry(Kind kind, int index = 0)
            {
                Kind = kind;
                Index = index;
            }
        }

        [SerializeField, Tooltip("The controls. Left empty, those on this GameObject.")]
        private VisualControls controls;

        [SerializeField, Tooltip("The events. Left empty, those on this GameObject.")]
        private VisualEvents events;

        [SerializeField, Tooltip("The points a pulse is added to. Left empty, those on this GameObject.")]
        private VisualPoints points;

        [SerializeField, Tooltip("Where events and pulses happen. Left empty, this object.")]
        private Transform place;

        [SerializeField, Tooltip("Events happen anywhere in a box of this half size around the place. Pulses happen at the place.")]
        private Vector3 spread;

        [SerializeField, Range(0f, 1f), Tooltip("How much nearer to the place a strong event happens. 1: one of full strength happens at the place itself.")]
        private float aim;

        [SerializeField, Tooltip("The velocity an event carries, in the world.")]
        private Vector3 velocity;

        [SerializeField, Min(0f), Tooltip("The radius of a pulse's point, in metres.")]
        private float pulseRadius = 0.1f;

        [NonSerialized] private ControlSlotDefinition[] _slots;
        [NonSerialized] private Entry[] _entries;
        [NonSerialized] private Color[] _colors;
        [NonSerialized] private float _pulseValue;
        [NonSerialized] private uint _random;
        [NonSerialized] private int _written;
        [NonSerialized] private bool _driving;
        private readonly List<string> _problems = new();

        /// <summary>Lets events and pulses act outside Play Mode, for tests.</summary>
        [field: NonSerialized] public bool ActInEditMode { get; set; }

        public VisualControls Controls => controls;
        public VisualEvents Events => events;
        public VisualPoints Points => points;

        /// <summary>How much nearer to the place a strong event happens, 0 to 1.</summary>
        public float Aim { get => aim; set => aim = Mathf.Clamp01(value); }

        /// <summary>Where the last event was sent, in the world.</summary>
        public Vector3 LastPlace { get; private set; }

        /// <summary>The slots, in handle order.</summary>
        public IReadOnlyList<ControlSlotDefinition> Slots => EnsureSlots();

        public IReadOnlyList<string> Problems
        {
            get
            {
                EnsureSlots();
                return _problems;
            }
        }

        /// <summary>Sets the slots up; for builders and tests. What is null is looked for on this GameObject.</summary>
        public void Configure(VisualControls targetControls, VisualEvents targetEvents = null, VisualPoints targetPoints = null,
            Transform targetPlace = null, Vector3 targetSpread = default, Vector3 targetVelocity = default, float radius = 0.1f)
        {
            controls = targetControls;
            events = targetEvents;
            points = targetPoints;
            place = targetPlace;
            spread = targetSpread;
            velocity = targetVelocity;
            pulseRadius = Mathf.Max(0f, radius);
            _slots = null;
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(EnsureSlots(), id, out handle, out info);

        public void Write(int handle, in float value)
        {
            if (!TryEntry(handle, out Entry entry) || !float.IsFinite(value)) return;
            switch (entry.Kind)
            {
                case Kind.Control: controls.Write(entry.Index, value); break;
                case Kind.PlayRate:
                    if (Application.isPlaying) controls.Effect.playRate = Mathf.Max(0f, value);
                    break;
                case Kind.PulseValue: _pulseValue = value; break;
            }
            Mark();
        }

        public void Write(int handle, in Color value)
        {
            if (!TryEntry(handle, out Entry entry) || !IsFinite(value)) return;
            if (entry.Kind == Kind.Control) controls.Write(entry.Index, value);
            else if (entry.Kind == Kind.EventColor) _colors[entry.Index] = value;
            Mark();
        }

        public void Write(int handle, in Vector3 value)
        {
            if (!TryEntry(handle, out Entry entry) || !IsFinite(value)) return;
            if (entry.Kind == Kind.Control) controls.Write(entry.Index, value);
            Mark();
        }

        public void WriteEvent(int handle, float timeOffset, in float payload)
        {
            if (!TryEntry(handle, out Entry entry) || !float.IsFinite(payload) || !(Application.isPlaying || ActInEditMode)) return;
            Transform at = place != null ? place : transform;
            float strength = Mathf.Clamp01(payload);
            if (entry.Kind == Kind.Event)
            {
                Vector3 offset = new(spread.x * Signed(), spread.y * Signed(), spread.z * Signed());
                LastPlace = at.position + offset * (1f - aim * strength);
                events.Send(entry.Index, new VisualPayload(LastPlace, strength) { Velocity = velocity, Color = _colors[entry.Index] });
            }
            else if (entry.Kind == Kind.Pulse)
                points.Pulse(at.position, at.up, strength, _pulseValue, pulseRadius);
        }

        private bool TryEntry(int handle, out Entry entry)
        {
            EnsureSlots();
            bool found = (uint)handle < (uint)_entries.Length;
            entry = found ? _entries[handle] : default;
            return found;
        }

        private static bool IsFinite(Color value) =>
            float.IsFinite(value.r) && float.IsFinite(value.g) && float.IsFinite(value.b) && float.IsFinite(value.a);

        private static bool IsFinite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

        private void Mark()
        {
            _written = Time.frameCount;
            _driving = true;
        }

        private void LateUpdate()
        {
            if (Application.isPlaying) ReturnWhenStale();
        }

        /// <summary>Lets go of the effect when nothing was written in this frame or the last. Called each frame; tests call it.</summary>
        public void ReturnWhenStale()
        {
            if (_driving && Time.frameCount - _written > 1) LetGo();
        }

        private void LetGo()
        {
            if (!_driving) return;
            _driving = false;
            if (controls == null) return;
            controls.ReturnToRest();
            if (controls.Effect != null && Application.isPlaying) controls.Effect.playRate = 1f;
        }

        private void OnEnable() => _slots = null;

        private void OnDisable() => LetGo();

        private void OnValidate() => _slots = null;

        private ControlSlotDefinition[] EnsureSlots()
        {
            if (_slots != null) return _slots;
            _problems.Clear();
            if (controls == null) controls = GetComponent<VisualControls>();
            if (events == null) events = GetComponent<VisualEvents>();
            if (points == null) points = GetComponent<VisualPoints>();
            _random = 0xC0DE1234u;
            var slots = new List<ControlSlotDefinition>();
            var entries = new List<Entry>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            void Add(string slot, ControlSlotInfo info, Entry entry)
            {
                if (!names.Add(slot))
                {
                    _problems.Add($"Two parts are named '{slot}'; the first has the slot.");
                    return;
                }
                slots.Add(new ControlSlotDefinition(slot, info));
                entries.Add(entry);
            }

            if (controls != null)
            {
                for (int i = 0; i < controls.Controls.Count; i++)
                {
                    VisualControl control = controls.Controls[i];
                    if (control == null || string.IsNullOrWhiteSpace(control.name))
                    {
                        _problems.Add($"Control {i} has no name.");
                        continue;
                    }
                    Add(Prefix + control.name, control.type switch
                    {
                        VisualControlType.Color => ControlSlotInfo.Continuous<Color>(),
                        VisualControlType.Vector3 => ControlSlotInfo.Continuous<Vector3>(),
                        _ => ControlSlotInfo.Continuous<float>()
                    }, new Entry(Kind.Control, i));
                }
                if (controls.Effect != null) Add(PlayRateSlot, ControlSlotInfo.Continuous<float>(), new Entry(Kind.PlayRate));
            }
            int count = events != null ? events.Events.Count : 0;
            _colors = new Color[count];
            for (int i = 0; i < count; i++)
            {
                _colors[i] = Color.white;
                string name = events.Events[i]?.name;
                if (string.IsNullOrWhiteSpace(name))
                {
                    _problems.Add($"Event {i} has no name.");
                    continue;
                }
                Add(Prefix + name, ControlSlotInfo.Event<float>(), new Entry(Kind.Event, i));
                Add(Prefix + name + ColorSuffix, ControlSlotInfo.Continuous<Color>(), new Entry(Kind.EventColor, i));
            }
            if (points != null)
            {
                Add(PulseSlot, ControlSlotInfo.Event<float>(), new Entry(Kind.Pulse));
                Add(PulseValueSlot, ControlSlotInfo.Continuous<float>(), new Entry(Kind.PulseValue));
            }
            if (slots.Count == 0) _problems.Add("No Visual Controls, Visual Events or Visual Points: there is nothing to drive.");
            _entries = entries.ToArray();
            return _slots = slots.ToArray();
        }

        // xorshift, −1 to 1: the same track puts its events in the same places each time.
        private float Signed()
        {
            _random ^= _random << 13;
            _random ^= _random >> 17;
            _random ^= _random << 5;
            return (_random & 0xFFFFFF) / 8388608f - 1f;
        }
    }
}
