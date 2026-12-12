using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Playables;

namespace Sonosthesia.ControlSignals.Showcase
{
    /// <summary>
    /// On the root of each Phase 9 scene. Played on its own, the scene starts its director at
    /// <c>Start</c> and behaves as it always did. Loaded by the master scene (a
    /// <see cref="ShowcaseHost"/> is alive when it wakes), it hands its camera and its sound to
    /// the host and follows the host's music clock instead (plan §9.2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShowcaseView : MonoBehaviour
    {
        [SerializeField, Tooltip("The director that plays the scene's Timeline into its target. It does not play on awake: this component starts it.")]
        private PlayableDirector _director;

        [SerializeField, Tooltip("The scene's Control Signal Target.")]
        private ControlSignalTarget _target;

        [SerializeField, Tooltip("The Audio Source the director's audio track plays through. Silenced when the master scene hosts the view, whose own music plays instead.")]
        private AudioSource _audio;

        [SerializeField, Tooltip("The scene's camera. Hosted, it is turned off and the host's camera takes its pose.")]
        private Camera _camera;

        [SerializeField, Tooltip("The scene's Stage group: its camera, light, floor, title and caption.")]
        private Transform _stage;

        public PlayableDirector Director => _director;
        public ControlSignalTarget Target => _target;
        public AudioSource Audio => _audio;
        public Camera Camera => _camera;
        public Transform Stage => _stage;

        /// <summary>The host that loaded the view, or null when the scene plays on its own.</summary>
        public ShowcaseHost Host { get; private set; }

        public bool IsHosted => Host != null;

        /// <summary>Sets the references (the Phase 9 kit, when it builds a scene).</summary>
        public void Configure(PlayableDirector director, ControlSignalTarget target, AudioSource audio, Camera camera, Transform stage)
        {
            _director = director;
            _target = target;
            _audio = audio;
            _camera = camera;
            _stage = stage;
        }

        private void Awake()
        {
            ShowcaseHost host = ShowcaseHost.Current;
            if (host == null || !host.isActiveAndEnabled)
                return;
            // Hosted from the first frame: no second camera, listener or sound while the host gets ready.
            Host = host;
            Detach();
            host.Register(this);
        }

        private void Start()
        {
            if (Host == null && _director != null && _director.state != PlayState.Playing)
                _director.Play();
        }

        /// <summary>
        /// Shows the view in the host: the host's camera takes this camera's pose, the view is
        /// silent, and its director plays from the host's time and follows its clock.
        /// </summary>
        public void Enter(ShowcaseHost host)
        {
            Host = host;
            Detach();
            host.TakeView(_camera);
            if (_director == null)
                return;
            if (host.Follow == ShowcaseFollow.Manual)
            {
                _director.timeUpdateMode = DirectorUpdateMode.Manual;
                _director.Play();
                Follow(host.Time);
            }
            else
            {
                // Spike V1: both directors on the DSP clock advance together once their times agree. The view
                // trails the music by about one audio buffer (15 to 20 ms measured); setting its time again later
                // made that worse, not better.
                _director.timeUpdateMode = DirectorUpdateMode.DSPClock;
                _director.Play();
                _director.time = host.Time;
            }
        }

        /// <summary>Manual following: the host sets the view's time every frame and evaluates it.</summary>
        public void Follow(double time)
        {
            if (_director == null)
                return;
            _director.time = time;
            _director.Evaluate();
        }

        private void Detach()
        {
            if (_camera != null)
            {
                _camera.enabled = false;
                AudioListener listener = _camera.GetComponent<AudioListener>();
                if (listener != null)
                    listener.enabled = false;
            }
            Silence();
        }

        /// <summary>
        /// Spike V2: the view's Timeline audio plays through its Audio Source, and only the source's
        /// volume silences it (muting the source, or the audio output's weight at 0, did not).
        /// </summary>
        private void Silence()
        {
            if (_audio != null)
                _audio.volume = 0f;
        }
    }
}
