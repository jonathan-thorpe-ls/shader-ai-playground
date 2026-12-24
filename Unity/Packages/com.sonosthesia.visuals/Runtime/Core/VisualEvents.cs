using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals
{
    /// <summary>How the value of an added attribute is chosen for each event.</summary>
    public enum VisualAttributeMode
    {
        Constant = 0,
        /// <summary>Anywhere between the two values.</summary>
        Random = 1,
        /// <summary>From the first value up to the second in steps of 1, then again: the next strip of a multi-strip system.</summary>
        Cycle = 2
    }

    /// <summary>A float an effect's spawning expects beside the payload, such as a strip's index or a lifetime.</summary>
    [Serializable]
    public sealed class VisualEventAttribute
    {
        [Tooltip("The attribute's name in the graph, such as texIndex or lifetime.")]
        public string name = "lifetime";
        public VisualAttributeMode mode;
        [Tooltip("The value; for Random the lowest, for Cycle the first.")]
        public float from = 1f;
        [Tooltip("For Random the highest, for Cycle the last.")]
        public float to = 1f;

        public VisualEventAttribute()
        {
        }

        public VisualEventAttribute(string name, VisualAttributeMode mode, float from, float to)
        {
            this.name = name;
            this.mode = mode;
            this.from = from;
            this.to = to;
        }
    }

    /// <summary>An event an effect listens to.</summary>
    [Serializable]
    public sealed class VisualEvent
    {
        [Tooltip("The event's name in the graph. Its slot is visual.<name>.")]
        public string name = "Launch";

        [Tooltip("The particles spawned by a payload whose count is 1.")]
        [Min(0f)] public float count = 1f;

        [Tooltip("Floats the effect's spawning expects beside the payload.")]
        public VisualEventAttribute[] attributes = Array.Empty<VisualEventAttribute>();

        public VisualEvent()
        {
        }

        public VisualEvent(string name, float count, params VisualEventAttribute[] attributes)
        {
            this.name = name;
            this.count = count;
            this.attributes = attributes;
        }
    }

    /// <summary>
    /// Sends events with a payload to a <see cref="VisualEffect"/> (Design §4). One attribute object is
    /// made at setup and reused; an attribute the effect does not read is not written.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Visuals/Visual Events")]
    public sealed class VisualEvents : MonoBehaviour
    {
        [SerializeField] private VisualEffect effect;

        [SerializeField, Tooltip("The systems the events spawn into simulate in the effect's local space (Visual Effect Graph's " +
                                 "default): positions and velocities, given in the world, are turned into it.")]
        private bool localSpace = true;

        [SerializeField, Tooltip("The events the effect listens to.")]
        private VisualEvent[] events = Array.Empty<VisualEvent>();

        [NonSerialized] private VFXEventAttribute _attribute;
        [NonSerialized] private VisualEffectAsset _asset;
        [NonSerialized] private int[] _eventIds;
        [NonSerialized] private int[][] _addedIds;
        [NonSerialized] private int[][] _cycles;
        [NonSerialized] private bool _position, _velocity, _color, _strength, _count;
        [NonSerialized] private uint _random;
        private readonly List<string> _problems = new();
        private readonly List<string> _names = new();

        private static readonly int PositionId = Shader.PropertyToID("position");
        private static readonly int VelocityId = Shader.PropertyToID("velocity");
        private static readonly int ColorId = Shader.PropertyToID("color");
        private static readonly int StrengthId = Shader.PropertyToID("strength");
        private static readonly int CountId = Shader.PropertyToID("spawnCount");

        public VisualEffect Effect => effect;
        public IReadOnlyList<VisualEvent> Events => events;
        /// <summary>Events sent since the component was enabled.</summary>
        public int Sent { get; private set; }

        public IReadOnlyList<string> Problems
        {
            get
            {
                EnsureBuilt();
                return _problems;
            }
        }

        public void Configure(VisualEffect target, bool simulatesLocally, params VisualEvent[] values)
        {
            effect = target;
            localSpace = simulatesLocally;
            events = values ?? Array.Empty<VisualEvent>();
            Rebuild();
        }

        public bool TryFind(string eventName, out int handle)
        {
            for (int i = 0; i < events.Length; i++)
                if (string.Equals(events[i].name, eventName, StringComparison.Ordinal))
                {
                    handle = i;
                    return true;
                }
            handle = -1;
            return false;
        }

        /// <summary>Sends an event. It takes hold at the effect's next update.</summary>
        public void Send(int handle, in VisualPayload payload)
        {
            EnsureBuilt();
            if (_attribute == null || (uint)handle >= (uint)events.Length) return;
            VisualEvent sent = events[handle];
            Transform space = effect.transform;
            if (_position) _attribute.SetVector3(PositionId, localSpace ? space.InverseTransformPoint(payload.Position) : payload.Position);
            if (_velocity) _attribute.SetVector3(VelocityId, localSpace ? space.InverseTransformVector(payload.Velocity) : payload.Velocity);
            if (_color) _attribute.SetVector3(ColorId, new Vector3(payload.Color.r, payload.Color.g, payload.Color.b));
            if (_strength) _attribute.SetFloat(StrengthId, payload.Strength);
            if (_count) _attribute.SetFloat(CountId, Mathf.Max(0f, Mathf.Round(sent.count * payload.Count)));
            for (int i = 0; i < sent.attributes.Length; i++)
                if (_addedIds[handle][i] != 0) _attribute.SetFloat(_addedIds[handle][i], Next(handle, i, sent.attributes[i]));
            effect.SendEvent(_eventIds[handle], _attribute);
            Sent++;
        }

        private float Next(int handle, int index, VisualEventAttribute attribute)
        {
            switch (attribute.mode)
            {
                case VisualAttributeMode.Random: return Mathf.LerpUnclamped(attribute.from, attribute.to, NextRandom());
                case VisualAttributeMode.Cycle:
                {
                    int steps = Mathf.Max(1, Mathf.RoundToInt(attribute.to - attribute.from) + 1);
                    int step = _cycles[handle][index];
                    _cycles[handle][index] = (step + 1) % steps;
                    return attribute.from + step;
                }
                default: return attribute.from;
            }
        }

        // xorshift: the same events give the same values each time the scene plays.
        private float NextRandom()
        {
            _random ^= _random << 13;
            _random ^= _random >> 17;
            _random ^= _random << 5;
            return (_random & 0xFFFFFF) / 16777216f;
        }

        private void OnEnable()
        {
            Sent = 0;
            Rebuild();
        }

        private void OnDisable()
        {
            _attribute?.Dispose();
            _attribute = null;
        }

        private void OnValidate() => _eventIds = null;

        private void EnsureBuilt()
        {
            if (_eventIds == null || _attribute == null || effect == null || effect.visualEffectAsset != _asset) Rebuild();
        }

        private void Rebuild()
        {
            _problems.Clear();
            events ??= Array.Empty<VisualEvent>();
            _attribute?.Dispose();
            _attribute = null;
            _random = 0x5EED1234u;
            _eventIds = new int[events.Length];
            _addedIds = new int[events.Length][];
            _cycles = new int[events.Length][];
            _asset = effect != null ? effect.visualEffectAsset : null;
            if (_asset == null)
            {
                _problems.Add(effect == null ? "No effect." : "The effect has no asset.");
                return;
            }
            _attribute = effect.CreateVFXEventAttribute();
            _position = _attribute.HasVector3(PositionId);
            _velocity = _attribute.HasVector3(VelocityId);
            _color = _attribute.HasVector3(ColorId);
            _strength = _attribute.HasFloat(StrengthId);
            _count = _attribute.HasFloat(CountId);
            _asset.GetEvents(_names);
            for (int e = 0; e < events.Length; e++)
            {
                VisualEvent entry = events[e] ??= new VisualEvent();
                entry.attributes ??= Array.Empty<VisualEventAttribute>();
                _eventIds[e] = Shader.PropertyToID(entry.name ?? string.Empty);
                if (!_names.Contains(entry.name)) _problems.Add($"{entry.name}: '{_asset.name}' has no such event.");
                _addedIds[e] = new int[entry.attributes.Length];
                _cycles[e] = new int[entry.attributes.Length];
                for (int a = 0; a < entry.attributes.Length; a++)
                {
                    int id = Shader.PropertyToID(entry.attributes[a].name ?? string.Empty);
                    if (_attribute.HasFloat(id)) _addedIds[e][a] = id;
                    else _problems.Add($"{entry.name}: the effect's spawning reads no float '{entry.attributes[a].name}'.");
                }
            }
        }
    }
}
