using Sonosthesia.Signals;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Plays a clip of the host's geometry as its pose. Path deformers on the same host
    /// add to the animated shape: the pose takes the place of the rest shape for them.
    /// A model's clips come with it (an imported model's Blender actions, for one).
    /// <para>
    /// The player keeps its own clock. Routing a control signal to
    /// <c>procgeo.clip.time</c> replaces the clock, so a control graph or a Timeline
    /// curve can drive or scrub the clip.
    /// </para>
    /// </summary>
    public sealed class PathClipPlayer : HostBoundComponent, IPathPoseDriver
    {
        [SerializeField, Tooltip("Name of a clip of the host's geometry. Empty plays the first one.")]
        private string clip = string.Empty;
        [SerializeField, Tooltip("Advance the clock. Off holds the current time.")]
        private bool playing = true;
        [SerializeField, Tooltip("Seconds of clip per second. Negative plays backwards.")]
        private float speed = 1f;
        [SerializeField, Range(0f, 1f), Tooltip("How much of the clip shows: 0 is the rest shape.")]
        private float weight = 1f;
        [SerializeField, Tooltip("Play round. Off holds the last frame (or the first, backwards).")]
        private bool loop = true;
        [SerializeField, Min(0f), Tooltip("Seconds into the clip at which the player starts.")]
        private float startTime;
        [SerializeField, Min(0f), Tooltip("Seconds Play takes to fade from the clip showing to a new one.")]
        private float crossFade = 0.3f;

        private float _time;
        private int _clipIndex = -1;
        private string _resolvedName;
        private PathClipSetData _resolvedSet;
        private int _previousIndex = -1;
        private float _previousTime;
        private bool _previousLoop;
        private float _fade;
        private float _fadeDuration;
        private string _problem;

        private const int TimeSlot = 0, WeightSlot = 1, SpeedSlot = 2;
        private static readonly ControlSlotDefinition[] Slots =
        {
            FloatSlot("clip", "time"),
            FloatSlot("clip", "weight"),
            FloatSlot("clip", "speed"),
        };

        protected override ControlSlotDefinition[] ControlSlots => Slots;

        public bool Enabled => isActiveAndEnabled;

        /// <summary>
        /// The clip that plays. Setting it switches at once, to the clip's start;
        /// <see cref="Play"/> fades.
        /// </summary>
        public string Clip
        {
            get => clip;
            set
            {
                clip = value ?? string.Empty;
                _time = 0f;
                _previousIndex = -1;
            }
        }

        public bool Playing
        {
            get => playing;
            set => playing = value;
        }

        public float Speed
        {
            get => speed;
            set => speed = value;
        }

        public float Weight
        {
            get => weight;
            set => weight = Mathf.Clamp01(value);
        }

        public bool Loop
        {
            get => loop;
            set => loop = value;
        }

        /// <summary>The player's clock, in seconds into the clip.</summary>
        public float Time
        {
            get => _time;
            set => _time = value;
        }

        /// <summary>Why nothing plays, or null. Set when the host's geometry lacks the clip.</summary>
        public string Problem => _problem;

        /// <summary>
        /// Starts a clip from its beginning, fading from the one that shows.
        /// </summary>
        /// <param name="fadeSeconds">Length of the fade; negative uses the Cross Fade field.</param>
        public void Play(string name, float fadeSeconds = -1f)
        {
            if (fadeSeconds < 0f)
                fadeSeconds = crossFade;
            if (_clipIndex >= 0 && fadeSeconds > 0f)
            {
                _previousIndex = _clipIndex;
                _previousTime = _time;
                _previousLoop = loop;
                _fade = 0f;
                _fadeDuration = fadeSeconds;
            }
            else
                _previousIndex = -1;
            clip = name ?? string.Empty;
            _time = 0f;
            playing = true;
        }

        public void Drive(PathPoseStage pose, float deltaTime)
        {
            Resolve(pose.Clips);
            if (_clipIndex < 0)
                return;
            float rate = Controlled(SpeedSlot, speed);
            float step = playing ? deltaTime * rate : 0f;
            PathClipData current = pose.Clips.Clips[_clipIndex];
            _time += step;
            // Keep the clock inside the clip, so that it neither loses precision over
            // a long run nor has to rewind before a held clip moves again.
            _time = loop ? Mathf.Repeat(_time, current.Duration) : Mathf.Clamp(_time, 0f, current.Duration);

            float shown = Mathf.Clamp01(Controlled(WeightSlot, weight));
            float fadeIn = 1f;
            if (_previousIndex >= 0)
            {
                _fade += deltaTime / _fadeDuration;
                if (_fade >= 1f)
                    _previousIndex = -1;
                else
                {
                    fadeIn = _fade * _fade * (3f - 2f * _fade);
                    _previousTime += step;
                    pose.AddLayer(_previousIndex, _previousTime, shown * (1f - fadeIn), _previousLoop);
                }
            }
            pose.AddLayer(_clipIndex, Controlled(TimeSlot, _time), shown * fadeIn, loop);
        }

        // Names resolve when the clip name or the geometry changes, not every update.
        private void Resolve(PathClipSetData clips)
        {
            if (ReferenceEquals(clips, _resolvedSet) &&
                string.Equals(clip, _resolvedName, System.StringComparison.Ordinal))
                return;
            if (!ReferenceEquals(clips, _resolvedSet))
                _previousIndex = -1;
            _resolvedSet = clips;
            _resolvedName = clip;
            _clipIndex = string.IsNullOrEmpty(clip) ? 0 : clips.Find(clip);
            if (_clipIndex >= 0)
            {
                _problem = null;
                return;
            }
            string[] names = new string[clips.ClipCount];
            for (int index = 0; index < names.Length; index++)
                names[index] = clips.Clips[index].Name;
            _problem = $"The geometry has no clip called '{clip}'. It has: {string.Join(", ", names)}.";
        }

        protected override void OnEnable()
        {
            _time = startTime;
            _previousIndex = -1;
            // Resolve afresh: the geometry may have changed while this was disabled.
            _resolvedSet = null;
            base.OnEnable();
        }

        protected override void RegisterWith(IPathDeformerHost host) =>
            (host as IPathPoseHost)?.RegisterPoseDriver(this);

        protected override void UnregisterWith(IPathDeformerHost host) =>
            (host as IPathPoseHost)?.UnregisterPoseDriver(this);
    }
}
