using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ControlSignals.Showcase
{
    /// <summary>How a hosted view's director follows the host's music (spike V1).</summary>
    public enum ShowcaseFollow
    {
        /// <summary>The view's director runs on the DSP clock from the host's time, set once when it enters.</summary>
        Clock = 0,

        /// <summary>The view's director is in Manual mode; the host sets its time and evaluates it every frame.</summary>
        Manual = 1
    }

    /// <summary>
    /// The master scene (plan §9.4, §9.5): plays the demo track's music once, looping, and shows one
    /// Phase 9 scene at a time as a view that follows the music's clock. A panel lists the views,
    /// with Previous and Next buttons, the left and right arrow keys, and the track time. A change of
    /// view fades to the background colour, unloads the old scene, loads the new one, waits two
    /// frames and fades back; the music never stops.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    public sealed class ShowcaseHost : MonoBehaviour
    {
        /// <summary>The host alive now: a view that wakes while it is set is hosted.</summary>
        public static ShowcaseHost Current { get; private set; }

        [SerializeField, Tooltip("The views, in order.")]
        private ShowcaseCatalogue _catalogue;

        [SerializeField, Tooltip("Plays the music on the DSP clock, looping, from start to the end of the scene. Its time is the clock every view follows.")]
        private PlayableDirector _music;

        [SerializeField, Tooltip("The camera every view is seen through: it takes the pose, field of view and background of each view's camera.")]
        private Camera _camera;

        [SerializeField, Tooltip("The panel: the list of views, Previous and Next, the track time, and the fade under them.")]
        private UIDocument _document;

        [SerializeField, Min(0), Tooltip("The view shown at start (an index into the catalogue).")]
        private int _startIndex;

        [SerializeField, Min(0f), Tooltip("Seconds the fade takes to hide the old view.")]
        private float _fadeOut = 0.25f;

        [SerializeField, Min(0f), Tooltip("Seconds the fade takes to show the new view.")]
        private float _fadeIn = 0.35f;

        [SerializeField, Tooltip("How a view's director follows the music. Clock (spike V1): no resets, even across a slow frame. " +
                                 "Manual has no offset, but a frame slower than 50 ms resets the view's nodes with memory.")]
        private ShowcaseFollow _follow = ShowcaseFollow.Clock;

        /// <summary>Frames the host waits after a view enters, so its first evaluation, text and physics step happen unseen.</summary>
        public const int SettleFrames = 2;

        public const string ViewsName = "views";
        public const string PreviousName = "previous";
        public const string NextName = "next";
        public const string TimeName = "time";
        public const string FadeName = "fade";

        private int _requested = -1;
        private float _requestedAt;
        private ShowcaseView _registered;
        private ShowcaseFade _fade;
        private DropdownField _views;
        private Label _time;
        private int _shownSecond = -1;
        private string _durationText = "0:00";
        private Coroutine _changing;

        public ShowcaseCatalogue Catalogue => _catalogue;
        public PlayableDirector Music => _music;
        public Camera Camera => _camera;
        public UIDocument Document => _document;

        /// <summary>The music's time: the clock every view follows.</summary>
        public double Time => _music != null ? _music.time : 0.0;

        /// <summary>The view loaded or loading, as an index into the catalogue; -1 before the first.</summary>
        public int Index { get; private set; } = -1;

        /// <summary>The view shown, once it has entered; null during a change.</summary>
        public ShowcaseView View { get; private set; }

        /// <summary>The scene of the view shown or loading.</summary>
        public Scene ViewScene { get; private set; }

        /// <summary>True from a <see cref="Show"/> to the end of its fade.</summary>
        public bool IsChanging { get; private set; }

        public ShowcaseFollow Follow
        {
            get => _follow;
            set => _follow = value;
        }

        /// <summary>0 when the view shows through, 1 when hidden.</summary>
        public float FadeOpacity => _fade?.Opacity ?? 0f;

        /// <summary>Seconds from the last <see cref="Show"/> to the end of its fade.</summary>
        public float LastChangeSeconds { get; private set; }

        public float LongestChangeSeconds { get; private set; }

        /// <summary>Changes of view completed (each ending with its fade).</summary>
        public int ChangeCount { get; private set; }

        /// <summary>Raised when a view has faded in.</summary>
        public event Action<ShowcaseHost> ViewShown;

        private void Awake()
        {
            if (Current != null && Current != this)
                Debug.LogWarning($"{name}: another Showcase Host ('{Current.name}') is alive; views will follow this one.", this);
            Current = this;
        }

        private void OnDestroy()
        {
            if (Current == this)
                Current = null;
        }

        private void Start()
        {
            BindPanel();
            if (_music != null)
            {
                _music.extrapolationMode = DirectorWrapMode.Loop;
                _music.Play();
                _durationText = Clock(_music.duration);
            }
            if (_catalogue != null && _catalogue.Count > 0)
                Show(Mathf.Clamp(_startIndex, 0, _catalogue.Count - 1));
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.leftArrowKey.wasPressedThisFrame)
                    Previous();
                else if (keyboard.rightArrowKey.wasPressedThisFrame)
                    Next();
            }
            ShowTime();
        }

        private void LateUpdate()
        {
            // After the directors' update this frame: the music's time is this frame's.
            if (_follow == ShowcaseFollow.Manual && View != null)
                View.Follow(Time);
        }

        // ---- Changing view -----------------------------------------------------

        /// <summary>
        /// Shows the view at <paramref name="index"/> (wrapped into the catalogue). During a change the
        /// request is remembered, and only the latest one runs when the change ends.
        /// </summary>
        public void Show(int index)
        {
            if (_catalogue == null || _catalogue.Count == 0)
                return;
            int count = _catalogue.Count;
            _requested = ((index % count) + count) % count;
            _requestedAt = UnityEngine.Time.realtimeSinceStartup;
            if (_changing == null)
                _changing = StartCoroutine(Change());
        }

        public void Next() => Show((_requested >= 0 ? _requested : Index) + 1);

        public void Previous() => Show((_requested >= 0 ? _requested : Index) - 1);

        /// <summary>Sets the references (the Phase 10 builder).</summary>
        public void Configure(ShowcaseCatalogue catalogue, PlayableDirector music, Camera camera, UIDocument document)
        {
            _catalogue = catalogue;
            _music = music;
            _camera = camera;
            _document = document;
        }

        /// <summary>Called by a view that wakes while this host is alive.</summary>
        public void Register(ShowcaseView view) => _registered = view;

        /// <summary>The host's camera takes the pose, lens and background of a view's camera.</summary>
        public void TakeView(Camera view)
        {
            if (_camera == null || view == null)
                return;
            _camera.transform.SetPositionAndRotation(view.transform.position, view.transform.rotation);
            _camera.fieldOfView = view.fieldOfView;
            _camera.nearClipPlane = view.nearClipPlane;
            _camera.farClipPlane = view.farClipPlane;
            _camera.clearFlags = view.clearFlags;
            _camera.backgroundColor = view.backgroundColor;
        }

        private IEnumerator Change()
        {
            IsChanging = true;
            while (_requested >= 0)
            {
                float requestedAt = _requestedAt;
                while (_requested >= 0)
                {
                    int index = _requested;
                    _requested = -1;
                    Index = index;
                    _views?.SetValueWithoutNotify(_catalogue[index].Label);
                    if (_fade != null && _fade.Opacity < 1f)
                        yield return _fade.To(1f, _fadeOut);
                    // Asked for another view while fading out: go straight to the latest, loading nothing in between.
                    if (_requested >= 0)
                        continue;
                    yield return Unload();
                    yield return Load(_catalogue[index].ScenePath);
                    requestedAt = _requestedAt;
                }
                if (_fade != null)
                    yield return _fade.To(0f, _fadeIn);
                if (_requested >= 0)
                    continue;
                LastChangeSeconds = UnityEngine.Time.realtimeSinceStartup - requestedAt;
                LongestChangeSeconds = Mathf.Max(LongestChangeSeconds, LastChangeSeconds);
                ChangeCount++;
                ViewShown?.Invoke(this);
            }
            IsChanging = false;
            _changing = null;
        }

        private IEnumerator Unload()
        {
            View = null;
            _registered = null;
            Scene scene = ViewScene;
            ViewScene = default;
            if (!scene.IsValid() || !scene.isLoaded)
                yield break;
            SceneManager.SetActiveScene(gameObject.scene);
            // One view at a time: its physics slots restore gravity and wind before the next exists.
            AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
            while (unload != null && !unload.isDone)
                yield return null;
        }

        private IEnumerator Load(string path)
        {
            var parameters = new LoadSceneParameters(LoadSceneMode.Additive);
#if UNITY_EDITOR
            // In the Editor scenes load by path, so nothing needs to be in the Build Settings.
            AsyncOperation load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, parameters);
#else
            AsyncOperation load = SceneManager.LoadSceneAsync(path, parameters);
#endif
            if (load == null)
            {
                Debug.LogError($"{name}: the view '{path}' could not be loaded.", this);
                yield break;
            }
            while (!load.isDone)
                yield return null;
            Scene scene = SceneManager.GetSceneByPath(path);
            ViewScene = scene;
            if (scene.IsValid())
                SceneManager.SetActiveScene(scene); // its lighting settings apply
            ShowcaseView view = _registered != null ? _registered : Find(scene);
            if (view == null)
            {
                Debug.LogError($"{name}: '{path}' has no Showcase View on its root; regenerate it with Phase 9 > Create All.", this);
                yield break;
            }
            view.Enter(this);
            View = view;
            for (int frame = 0; frame < SettleFrames; frame++)
                yield return null;
        }

        private static ShowcaseView Find(Scene scene)
        {
            if (!scene.IsValid())
                return null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var view = root.GetComponentInChildren<ShowcaseView>(true);
                if (view != null)
                    return view;
            }
            return null;
        }

        // ---- Panel ---------------------------------------------------------------

        private void BindPanel()
        {
            VisualElement root = _document != null ? _document.rootVisualElement : null;
            _fade = new ShowcaseFade(root?.Q<VisualElement>(FadeName), 1f);
            if (root == null)
                return;
            _views = root.Q<DropdownField>(ViewsName);
            if (_views != null && _catalogue != null)
            {
                var labels = new List<string>(_catalogue.Count);
                foreach (ShowcaseCatalogue.Entry entry in _catalogue.Entries)
                    labels.Add(entry.Label);
                _views.choices = labels;
                _views.RegisterValueChangedCallback(change =>
                {
                    int index = _views.index;
                    if (index >= 0 && index != Index)
                        Show(index);
                });
            }
            root.Q<Button>(PreviousName)?.RegisterCallback<ClickEvent>(_ => Previous());
            root.Q<Button>(NextName)?.RegisterCallback<ClickEvent>(_ => Next());
            _time = root.Q<Label>(TimeName);
        }

        private void ShowTime()
        {
            if (_time == null)
                return;
            int second = (int)Time;
            if (second == _shownSecond)
                return;
            _shownSecond = second;
            _time.text = $"{Clock(Time)} / {_durationText}";
        }

        private static string Clock(double seconds)
        {
            int whole = Math.Max(0, (int)seconds);
            return $"{whole / 60}:{whole % 60:00}";
        }
    }
}
