using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Channels
{
    /// <summary>How a <see cref="SurfaceTouchPitch"/> chooses a note of its scale for a touch.</summary>
    public enum SurfaceTouchPitchRule
    {
        /// <summary>A note drawn by a seeded generator: the same seed and touches give the same notes.</summary>
        Random,
        /// <summary><c>stride</c> places above the last note given, round to the bottom at the top.</summary>
        Ascending,
        /// <summary><c>stride</c> places below the last note given, round to the top at the bottom.</summary>
        Descending,
        /// <summary>The note at the index of the touch's sphere set or probe on the surface, going round.</summary>
        BySet,
        /// <summary>The note at the touch's place along an axis, the scale spread evenly from −1 to 1.</summary>
        ByPlace,
    }

    /// <summary>An axis of a touch's place.</summary>
    public enum SurfaceTouchAxis
    {
        X,
        Y,
        Z,
    }

    /// <summary>
    /// Gives each touch its pitch (Reactive Geometry Phase 9, D18, the owner's): a scale, as an
    /// ordered list of note numbers (fractions allowed, so any tuning fits), and a rule for
    /// choosing in it. A <see cref="SurfaceTouchSource"/> that names it asks it once per touch, at
    /// the begin, in the order touches are delivered. One counter serves the whole component.
    /// <see cref="SetScale"/> replaces the list while a scene plays, without allocating when its
    /// length is unchanged; the counter keeps its place. An empty scale is a problem, reported
    /// once, and the touch source then uses its default pitch.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Surface Touch Pitch")]
    public sealed class SurfaceTouchPitch : MonoBehaviour
    {
        /// <summary>C major from middle C to the C above: the scale of a new component.</summary>
        public static readonly float[] DefaultScale = { 60f, 62f, 64f, 65f, 67f, 69f, 71f, 72f };

        [Tooltip("Note numbers, low to high, fractions allowed (60 is middle C). Typed here, or given by a script (SetScale).")]
        [SerializeField] private float[] scale = (float[])DefaultScale.Clone();

        [Tooltip("Random, Ascending or Descending by a stride, By Set (the touch's sphere set or probe), or By Place (where it landed).")]
        [SerializeField] private SurfaceTouchPitchRule rule = SurfaceTouchPitchRule.Ascending;

        [Tooltip("Places moved per touch, Ascending or Descending. A stride that shares no factor with the scale's length visits every note.")]
        [SerializeField, Min(1)] private int stride = 1;

        [Tooltip("The index of the first note given, Ascending or Descending.")]
        [SerializeField, Min(0)] private int start;

        [Tooltip("The generator's seed, Random.")]
        [SerializeField] private uint seed = 1;

        [Tooltip("Random: whether the note just given may come again at once.")]
        [SerializeField] private bool allowRepeat = true;

        [Tooltip("By Place: the axis of the touch's place along which the scale is spread.")]
        [SerializeField] private SurfaceTouchAxis axis = SurfaceTouchAxis.X;

        [NonSerialized] private float[] _notes = Array.Empty<float>();
        [NonSerialized] private int _count;
        [NonSerialized] private bool _loaded;
        [NonSerialized] private int _last = -1;
        private ContactRandom _random;
        [NonSerialized] private bool _randomSeeded;
        [NonSerialized] private string _reported;

        public SurfaceTouchPitchRule Rule { get => rule; set => rule = value; }
        public int Stride { get => stride; set => stride = Mathf.Max(1, value); }
        public int Start { get => start; set => start = Mathf.Max(0, value); }
        public bool AllowRepeat { get => allowRepeat; set => allowRepeat = value; }
        public SurfaceTouchAxis Axis { get => axis; set => axis = value; }

        public uint Seed
        {
            get => seed;
            set
            {
                seed = value;
                _randomSeeded = false;
            }
        }

        /// <summary>The scale as it is used: the serialized list, or the last one given to <see cref="SetScale"/>.</summary>
        public ReadOnlySpan<float> Scale
        {
            get
            {
                EnsureLoaded();
                return new ReadOnlySpan<float>(_notes, 0, _count);
            }
        }

        /// <summary>The index in the scale of the note last given; −1 before the first.</summary>
        public int LastIndex => _last;

        /// <summary>The note last given, or NaN before the first.</summary>
        public float LastPitch => _last >= 0 && _last < _count ? _notes[_last] : float.NaN;

        /// <summary>Notes given since the component was made or <see cref="Restart"/>.</summary>
        public long Given { get; private set; }

        /// <summary>Why no pitch is given (an empty scale), or null.</summary>
        public string Problem
        {
            get
            {
                EnsureLoaded();
                return _count == 0 ? "The scale is empty: the touch source plays its default pitch." : null;
            }
        }

        /// <summary>
        /// Replaces the scale. Allocates only when the length grows past what was held; the counter
        /// keeps its place (wrapped into the new length). Out of Play Mode it also writes the
        /// serialized list, so the Inspector shows it.
        /// </summary>
        public void SetScale(ReadOnlySpan<float> notes)
        {
            if (_notes.Length < notes.Length)
                _notes = new float[notes.Length];
            notes.CopyTo(_notes);
            _count = notes.Length;
            _loaded = true;
            if (_count > 0 && _last >= _count)
                _last %= _count;
            if (!Application.isPlaying)
            {
                if (scale != null && scale.Length == notes.Length) notes.CopyTo(scale);
                else scale = notes.ToArray();
            }
            Report();
        }

        /// <summary>Back to the first note, and the generator to its seed.</summary>
        public void Restart()
        {
            _last = -1;
            _randomSeeded = false;
            Given = 0;
        }

        /// <summary>
        /// The pitch of the next touch: <paramref name="group"/> is its sphere set or probe on the
        /// surface, <paramref name="place"/> its place over the rest bounds. False with an empty
        /// scale.
        /// </summary>
        public bool TryPitch(int group, Vector3 place, out float pitch)
        {
            EnsureLoaded();
            if (_count == 0)
            {
                Report();
                pitch = 0f;
                return false;
            }
            int index = IndexFor(group, place);
            _last = index;
            Given++;
            pitch = _notes[index];
            return true;
        }

        private int IndexFor(int group, Vector3 place)
        {
            int n = _count;
            switch (rule)
            {
                case SurfaceTouchPitchRule.Random:
                {
                    if (!_randomSeeded)
                    {
                        _random = new ContactRandom(seed);
                        _randomSeeded = true;
                    }
                    int index = (int)(_random.Next() % (uint)n);
                    if (!allowRepeat && n > 1 && index == _last)
                        index = (index + 1 + (int)(_random.Next() % (uint)(n - 1))) % n;
                    return index;
                }
                case SurfaceTouchPitchRule.Ascending:
                    return _last < 0 ? start % n : (_last + stride) % n;
                case SurfaceTouchPitchRule.Descending:
                    return _last < 0 ? start % n : ((_last - stride) % n + n) % n;
                case SurfaceTouchPitchRule.BySet:
                    return group < 0 ? 0 : group % n;
                default:
                {
                    float along = axis == SurfaceTouchAxis.X ? place.x : axis == SurfaceTouchAxis.Y ? place.y : place.z;
                    float t = Mathf.Clamp01((along + 1f) * 0.5f);
                    return Mathf.Clamp(Mathf.FloorToInt(t * n), 0, n - 1);
                }
            }
        }

        private void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            float[] source = scale ?? Array.Empty<float>();
            if (_notes.Length < source.Length)
                _notes = new float[source.Length];
            Array.Copy(source, _notes, source.Length);
            _count = source.Length;
        }

        private void Report()
        {
            string problem = _count == 0 ? Problem : null;
            if (problem == _reported) return;
            _reported = problem;
            if (problem != null)
                Debug.LogWarning($"{name}: {problem}", this);
        }

        private void OnValidate()
        {
            stride = Mathf.Max(1, stride);
            start = Mathf.Max(0, start);
            // The serialized list changed in the Inspector: use it from the next touch.
            _loaded = false;
            _randomSeeded = false;
        }
    }
}
