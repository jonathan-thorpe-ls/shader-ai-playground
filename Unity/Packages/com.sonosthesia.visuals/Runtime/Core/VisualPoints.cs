using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals
{
    /// <summary>
    /// The list of what is present in the scene (Design §5): a point for each finger, strike or pulse,
    /// with its place, strength and age, kept for <see cref="Fade"/> seconds after its end. Effects read
    /// it as a structured buffer (<c>Points</c>, <c>PointCount</c>), materials as arrays in the property
    /// block (<c>VisualPoints.hlsl</c>). Uploaded once a frame, after the channel hubs and signal targets.
    /// <para>
    /// When it is full, a new point takes the place of the oldest that has ended, then of the oldest
    /// that lives; <see cref="Replaced"/> counts them.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [DefaultExecutionOrder(VisualControls.ExecutionOrder)]
    [AddComponentMenu("Sonosthesia/Visuals/Visual Points")]
    public sealed class VisualPoints : MonoBehaviour
    {
        /// <summary>The most points a material reads: the length of the arrays in <c>VisualPoints.hlsl</c>.</summary>
        public const int MaterialCapacity = 64;
        public const string BufferProperty = "Points";
        public const string CountProperty = "PointCount";

        private static readonly int BufferId = Shader.PropertyToID(BufferProperty);
        private static readonly int CountId = Shader.PropertyToID(CountProperty);
        private static readonly int PlacesId = Shader.PropertyToID("_VisualPointPlaces");
        private static readonly int DirectionsId = Shader.PropertyToID("_VisualPointDirections");
        private static readonly int StatesId = Shader.PropertyToID("_VisualPointStates");
        private static readonly int MaterialCountId = Shader.PropertyToID("_VisualPointCount");

        [SerializeField, Range(1, 1024), Tooltip("The most points at once. A material reads the first 64.")]
        private int capacity = MaterialCapacity;

        [SerializeField, Min(0f), Tooltip("Seconds a point is kept after it ends, so that a ring or a glow can run out.")]
        private float fade = 1f;

        [SerializeField, Tooltip("The effects that read the points: their graphs expose 'Points' and 'PointCount'.")]
        private VisualEffect[] effects = Array.Empty<VisualEffect>();

        [SerializeField, Tooltip("The renderers whose materials read the points.")]
        private Renderer[] renderers = Array.Empty<Renderer>();

        [NonSerialized] private VisualPoint[] _points;
        [NonSerialized] private long[] _ids;
        [NonSerialized] private bool[] _fresh;
        [NonSerialized] private VisualPoint[] _packed;
        [NonSerialized] private Vector4[] _places, _directions, _states;
        [NonSerialized] private GraphicsBuffer _buffer;
        [NonSerialized] private MaterialPropertyBlock _block;
        [NonSerialized] private long _nextId;
        [NonSerialized] private uint _random;
        private readonly List<string> _problems = new();

        public int Capacity => capacity;
        public float Fade { get => fade; set => fade = Mathf.Max(0f, value); }
        /// <summary>Points that live or fade.</summary>
        public int Count { get; private set; }
        /// <summary>Points that live.</summary>
        public int LiveCount { get; private set; }
        /// <summary>Points that lost their place to a newer one.</summary>
        public int Replaced { get; private set; }

        /// <summary>What the effects lack, found at setup.</summary>
        public IReadOnlyList<string> Problems
        {
            get
            {
                EnsureBuilt();
                return _problems;
            }
        }

        public void Configure(int maximum, float fadeSeconds, VisualEffect[] targetEffects, Renderer[] targetRenderers)
        {
            capacity = Mathf.Clamp(maximum, 1, 1024);
            fade = Mathf.Max(0f, fadeSeconds);
            effects = targetEffects ?? Array.Empty<VisualEffect>();
            renderers = targetRenderers ?? Array.Empty<Renderer>();
            Release();
            Rebuild();
        }

        /// <summary>Adds a point that lives until <see cref="End"/>. Returns its identifier, never 0.</summary>
        public long Begin(Vector3 position, Vector3 direction, float strength, float value = 0f, float radius = 0.1f)
        {
            EnsureBuilt();
            int slot = TakeSlot();
            _points[slot] = new VisualPoint
            {
                position = position,
                direction = direction,
                strength = strength,
                value = value,
                radius = radius,
                seed = NextRandom(),
                release = -1f
            };
            _ids[slot] = ++_nextId;
            _fresh[slot] = true;
            Recount();
            return _nextId;
        }

        /// <summary>Changes a point that lives. False when it has ended or lost its place.</summary>
        public bool Move(long id, Vector3 position, Vector3 direction, float strength, float value, float radius)
        {
            int slot = SlotOf(id);
            if (slot < 0 || _points[slot].release >= 0f) return false;
            ref VisualPoint point = ref _points[slot];
            point.position = position;
            point.direction = direction;
            point.strength = strength;
            point.value = value;
            point.radius = radius;
            return true;
        }

        /// <summary>Ends a point: it fades from now on.</summary>
        public bool End(long id)
        {
            int slot = SlotOf(id);
            if (slot < 0 || _points[slot].release >= 0f) return false;
            _points[slot].release = 0f;
            Recount();
            return true;
        }

        /// <summary>Adds a point that has already ended: a ring or a flash, with nothing to follow.</summary>
        public long Pulse(Vector3 position, Vector3 direction, float strength, float value = 0f, float radius = 0.1f)
        {
            long id = Begin(position, direction, strength, value, radius);
            End(id);
            return id;
        }

        /// <summary>Ends every point that lives.</summary>
        public void EndAll()
        {
            EnsureBuilt();
            for (int i = 0; i < _points.Length; i++)
                if (_ids[i] != 0 && _points[i].release < 0f) _points[i].release = 0f;
            Recount();
        }

        /// <summary>Removes every point at once.</summary>
        public void Clear()
        {
            EnsureBuilt();
            Array.Clear(_ids, 0, _ids.Length);
            Recount();
            Upload();
        }

        /// <summary>A point by its identifier, while it is in the list.</summary>
        public bool TryGet(long id, out VisualPoint point)
        {
            int slot = SlotOf(id);
            point = slot >= 0 ? _points[slot] : default;
            return slot >= 0;
        }

        /// <summary>Ages the points, lets go of those that have faded, and uploads. Called each frame; tests call it.</summary>
        public void Step(float deltaTime)
        {
            EnsureBuilt();
            for (int i = 0; i < _points.Length; i++)
            {
                if (_ids[i] == 0) continue;
                // A point is seen once at age 0, in the frame it began.
                if (_fresh[i])
                {
                    _fresh[i] = false;
                    continue;
                }
                ref VisualPoint point = ref _points[i];
                point.age += deltaTime;
                if (point.release < 0f) continue;
                point.release += deltaTime;
                if (point.release >= fade) _ids[i] = 0;
            }
            Recount();
            Upload();
        }

        private void LateUpdate()
        {
            if (Application.isPlaying) Step(Time.deltaTime);
        }

        private void OnEnable()
        {
            Replaced = 0;
            Rebuild();
        }

        private void OnDisable() => Release();

        private void OnValidate() => _points = null;

        private int SlotOf(long id)
        {
            // Disabled, or changed in the Inspector: the points it had are gone.
            if (id == 0 || _points == null) return -1;
            for (int i = 0; i < _ids.Length; i++)
                if (_ids[i] == id) return i;
            return -1;
        }

        private int TakeSlot()
        {
            int ended = -1, live = -1;
            for (int i = 0; i < _ids.Length; i++)
            {
                if (_ids[i] == 0) return i;
                // Identifiers grow, so the lowest is the oldest.
                if (_points[i].release >= 0f)
                {
                    if (ended < 0 || _ids[i] < _ids[ended]) ended = i;
                }
                else if (live < 0 || _ids[i] < _ids[live]) live = i;
            }
            Replaced++;
            return ended >= 0 ? ended : live;
        }

        private void Recount()
        {
            int count = 0, live = 0;
            for (int i = 0; i < _ids.Length; i++)
            {
                if (_ids[i] == 0) continue;
                count++;
                if (_points[i].release < 0f) live++;
            }
            Count = count;
            LiveCount = live;
        }

        private void Upload()
        {
            int count = 0;
            for (int i = 0; i < _points.Length; i++)
                if (_ids[i] != 0) _packed[count++] = _points[i];
            if (_buffer != null)
            {
                if (count > 0) _buffer.SetData(_packed, 0, 0, count);
                for (int i = 0; i < effects.Length; i++)
                    if (effects[i] != null && effects[i].HasInt(CountId)) effects[i].SetInt(CountId, count);
            }
            if (renderers.Length == 0) return;
            int read = Mathf.Min(count, MaterialCapacity);
            for (int i = 0; i < read; i++)
            {
                VisualPoint p = _packed[i];
                _places[i] = new Vector4(p.position.x, p.position.y, p.position.z, p.strength);
                _directions[i] = new Vector4(p.direction.x, p.direction.y, p.direction.z, p.age);
                _states[i] = new Vector4(p.release, p.value, p.seed, p.radius);
            }
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                renderers[i].GetPropertyBlock(_block);
                _block.SetVectorArray(PlacesId, _places);
                _block.SetVectorArray(DirectionsId, _directions);
                _block.SetVectorArray(StatesId, _states);
                _block.SetFloat(MaterialCountId, read);
                renderers[i].SetPropertyBlock(_block);
            }
        }

        private void EnsureBuilt()
        {
            if (_points == null || _block == null) Rebuild();
        }

        private void Rebuild()
        {
            _block ??= new MaterialPropertyBlock();
            _random = 0x9E3779B9u;
            _points = new VisualPoint[capacity];
            _packed = new VisualPoint[capacity];
            _ids = new long[capacity];
            _fresh = new bool[capacity];
            _places = new Vector4[MaterialCapacity];
            _directions = new Vector4[MaterialCapacity];
            _states = new Vector4[MaterialCapacity];
            Count = LiveCount = 0;
            _problems.Clear();
            effects ??= Array.Empty<VisualEffect>();
            renderers ??= Array.Empty<Renderer>();
            if (_buffer == null || _buffer.count != capacity)
            {
                _buffer?.Release();
                _buffer = effects.Length > 0 && isActiveAndEnabled && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                    ? new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, VisualPoint.Stride) { name = "Visual Points" }
                    : null;
            }
            foreach (VisualEffect effect in effects)
            {
                if (effect == null) continue;
                if (!effect.HasGraphicsBuffer(BufferId) || !effect.HasInt(CountId))
                {
                    _problems.Add($"{effect.name}: the effect does not expose '{BufferProperty}' (Graphics Buffer) and '{CountProperty}' (int).");
                    continue;
                }
                if (_buffer != null) effect.SetGraphicsBuffer(BufferId, _buffer);
            }
        }

        private void Release()
        {
            if (effects != null)
                foreach (VisualEffect effect in effects)
                    if (effect != null && effect.HasInt(CountId)) effect.SetInt(CountId, 0);
            _buffer?.Release();
            _buffer = null;
            if (_block != null && renderers != null)
                foreach (Renderer target in renderers)
                {
                    if (target == null) continue;
                    target.GetPropertyBlock(_block);
                    _block.SetFloat(MaterialCountId, 0f);
                    target.SetPropertyBlock(_block);
                }
            _points = null;
            Count = LiveCount = 0;
        }

        private float NextRandom()
        {
            _random ^= _random << 13;
            _random ^= _random >> 17;
            _random ^= _random << 5;
            return (_random & 0xFFFFFF) / 16777216f;
        }
    }
}
