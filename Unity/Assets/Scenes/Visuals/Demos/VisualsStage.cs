using System;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals.Demos
{
    /// <summary>
    /// What every scene of the section shares: the track that plays, the switches <em>Music</em> and
    /// <em>Touch</em>, and a panel that says what drives what. With both switches off the scene shows the
    /// effect as its author left it.
    /// </summary>
    public sealed class VisualsStage : MonoBehaviour
    {
        [Serializable]
        public sealed class Track
        {
            public string name;
            public PlayableAsset timeline;
        }

        [SerializeField] private string title = "";
        [SerializeField, TextArea] private string musicText = "";
        [SerializeField, TextArea] private string touchText = "";
        [SerializeField] private Track[] tracks = Array.Empty<Track>();
        [SerializeField] private int startTrack;
        [SerializeField] private PlayableDirector director;
        [SerializeField] private ControlSignalTarget target;
        [SerializeField, Tooltip("Active while Touch is on: the hub, its source and the pointers.")]
        private GameObject touchRoot;
        [SerializeField] private StagePointers pointers;
        [SerializeField] private VisualEffect effect;
        [SerializeField] private VisualPoints points;
        [SerializeField] private bool showPanel = true;

        /// <summary>The frames in a second the scenes run at.</summary>
        public const int FrameRate = 60;
        private int _vSync, _frameRate;

        [NonSerialized] private bool _music = true, _touch = true;
        [NonSerialized] private GUIStyle _text, _heading;
        [NonSerialized] private float _nextReading;
        [NonSerialized] private string _reading = "";

        private const float Width = 300f;

        public int CurrentTrack { get; private set; } = -1;
        public int TrackCount => tracks.Length;
        public string TrackName(int index) => tracks[index].name;
        public PlayableDirector Director => director;
        public ControlSignalTarget Target => target;
        public bool ShowPanel { get => showPanel; set => showPanel = value; }

        public void Configure(string sceneTitle, string music, string touch, Track[] timelines, int first, PlayableDirector player,
            ControlSignalTarget signals, GameObject touchObjects, StagePointers pointer, VisualEffect shown, VisualPoints list)
        {
            title = sceneTitle;
            musicText = music;
            touchText = touch;
            tracks = timelines;
            startTrack = first;
            director = player;
            target = signals;
            touchRoot = touchObjects;
            pointers = pointer;
            effect = shown;
            points = list;
        }

        /// <summary>Plays the track and drives the effect from it. Off: silence, and the controls go back to rest.</summary>
        public bool Music
        {
            get => _music;
            set
            {
                if (_music == value) return;
                _music = value;
                target.gameObject.SetActive(value);
                if (value) director.Play();
                else director.Pause();
            }
        }

        /// <summary>Lets the mouse and the script reach the effect.</summary>
        public bool Touch
        {
            get => _touch;
            set
            {
                if (_touch == value) return;
                _touch = value;
                touchRoot.SetActive(value);
            }
        }

        public void SetTrack(int index)
        {
            if (index == CurrentTrack || (uint)index >= (uint)tracks.Length) return;
            CurrentTrack = index;
            director.Stop();
            director.time = 0;
            director.playableAsset = tracks[index].timeline;
            if (_music) director.Play();
        }

        /// <summary>Moves the playhead, in seconds.</summary>
        public void Seek(double time)
        {
            director.time = Math.Clamp(time, 0, Math.Max(0, director.duration - 0.1));
            if (!_music) director.Evaluate();
        }

        private void Start() => SetTrack(startTrack);

        // Some of Unity's samples change a velocity by a share per frame, not per second: at 200 frames a second its
        // mushrooms stay on the ground. At 60 they are as Unity made them.
        private void OnEnable()
        {
            (_vSync, _frameRate) = (QualitySettings.vSyncCount, Application.targetFrameRate);
            (QualitySettings.vSyncCount, Application.targetFrameRate) = (0, FrameRate);
        }

        private void OnDisable() => (QualitySettings.vSyncCount, Application.targetFrameRate) = (_vSync, _frameRate);

        private void OnGUI()
        {
            if (!showPanel) return;
            _text ??= new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 12 };
            _heading ??= new GUIStyle(_text) { fontStyle = FontStyle.Bold, fontSize = 14 };
            // The same share of the screen on a dense display as on an ordinary one.
            float scale = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUILayout.BeginArea(new Rect(12, 12, Width, Screen.height / scale - 24));
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(title, _heading);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < tracks.Length; i++)
                if (GUILayout.Toggle(CurrentTrack == i, tracks[i].name, GUI.skin.button)) SetTrack(i);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("−15 s")) Seek(director.time - 15);
            GUILayout.Label($"{(int)director.time / 60}:{(int)director.time % 60:00} / {(int)director.duration / 60}:{(int)director.duration % 60:00}", _text);
            if (GUILayout.Button("+15 s")) Seek(director.time + 15);
            GUILayout.EndHorizontal();
            Music = GUILayout.Toggle(Music, " Music");
            GUILayout.Label(musicText, _text);
            Touch = GUILayout.Toggle(Touch, " Touch");
            GUILayout.Label(touchText, _text);
            GUILayout.Label(Reading(), _text);
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint && pointers != null)
            {
                // The panel is not a place to touch: screen pixels count from the bottom, the panel's from the top.
                Rect used = GUILayoutUtility.GetLastRect();
                pointers.Excluded = new Rect(12 * scale, Screen.height - (12 + used.height) * scale, Width * scale, used.height * scale);
            }
            GUILayout.EndArea();
        }

        /// <summary>What is alive, and what a full list or system has swallowed.</summary>
        private string Reading()
        {
            if (Time.unscaledTime < _nextReading) return _reading;
            _nextReading = Time.unscaledTime + 0.25f;
            _reading = effect != null ? $"Particles: {effect.aliveParticleCount}" : "";
            if (points != null)
            {
                _reading += $"{(_reading.Length > 0 ? "   " : "")}Points: {points.Count} of {points.Capacity}";
                if (points.Replaced > 0) _reading += $", {points.Replaced} replaced: the list was full";
            }
            return _reading;
        }
    }
}
