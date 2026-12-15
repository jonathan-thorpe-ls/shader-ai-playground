using System.Globalization;
using Sonosthesia.ProcGeo;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.ReactiveGeometry.TestScenes
{
    /// <summary>
    /// Demo: a ring of imported models around a camera that turns on the spot. Shows how
    /// many of them ran their pipeline this frame and how many were out of view and
    /// skipped it, and switches the two settings that decide what an update costs.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class ImportedGroveDemo : MonoBehaviour
    {
        [SerializeField] private ProceduralMeshRenderer[] hosts = new ProceduralMeshRenderer[0];
        [SerializeField, Tooltip("Turned about its Y axis; the camera is its child.")]
        private Transform cameraPivot;
        [SerializeField] private float degreesPerSecond = 14f;
        [SerializeField] private bool turning = true;
        [SerializeField, Tooltip("Normals from the model, turned with its paths. Off recomputes them from faces.")]
        private bool skinnedNormals = true;
        [SerializeField, Tooltip("Skip the pipeline of a model no camera sees.")]
        private bool skipOutOfView = true;

        private int[] _skipped = new int[0];
        private Label _status;
        private Button _normalsButton;
        private Button _viewButton;
        private Button _turnButton;
        private float _frameMilliseconds;
        private float _untilStatus;

        /// <summary>Models that ran their pipeline in the last frame.</summary>
        public int UpdatedLastFrame { get; private set; }
        /// <summary>Models that were out of view in the last frame and did nothing.</summary>
        public int SkippedLastFrame { get; private set; }
        public int ModelCount => hosts.Length;
        public bool SkinnedNormals => skinnedNormals;
        public bool SkipOutOfView => skipOutOfView;

        public bool Turning
        {
            get => turning;
            set
            {
                turning = value;
                Refresh();
            }
        }

        private void Start()
        {
            _skipped = new int[hosts.Length];
            BuildUi(GetComponent<UIDocument>().rootVisualElement);
            SetSkinnedNormals(skinnedNormals);
            SetSkipOutOfView(skipOutOfView);
        }

        private void Update()
        {
            if (turning && cameraPivot != null)
                cameraPivot.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.World);

            int skipped = 0;
            for (int index = 0; index < hosts.Length; index++)
            {
                ProceduralMeshRenderer host = hosts[index];
                if (host == null)
                    continue;
                int count = host.SkippedUpdateCount;
                if (count != _skipped[index])
                    skipped++;
                _skipped[index] = count;
            }
            SkippedLastFrame = skipped;
            UpdatedLastFrame = hosts.Length - skipped;

            _frameMilliseconds = Mathf.Lerp(_frameMilliseconds, Time.unscaledDeltaTime * 1000f, 0.05f);
            _untilStatus -= Time.unscaledDeltaTime;
            if (_untilStatus <= 0f)
            {
                _untilStatus = 0.25f;
                Refresh();
            }
        }

        /// <summary>Where every model's normals come from. Takes effect on the next update.</summary>
        public void SetSkinnedNormals(bool value)
        {
            skinnedNormals = value;
            foreach (ProceduralMeshRenderer host in hosts)
            {
                if (host == null || host.PathDeformation == null)
                    continue;
                PathDeformationSettings settings = host.PathDeformation.Settings;
                settings.normals = value ? PathNormalMode.Skinned : PathNormalMode.Recomputed;
                host.PathDeformation.Settings = settings;
            }
            Refresh();
        }

        /// <summary>Whether a model no camera sees skips its pipeline.</summary>
        public void SetSkipOutOfView(bool value)
        {
            skipOutOfView = value;
            foreach (ProceduralMeshRenderer host in hosts)
            {
                if (host != null)
                    host.UpdateWhenOffscreen = !value;
            }
            Refresh();
        }

        private void BuildUi(VisualElement root)
        {
            VisualElement panel = new();
            panel.style.position = Position.Absolute;
            panel.style.left = 16;
            panel.style.top = 16;
            panel.style.width = 320;
            panel.style.paddingLeft = panel.style.paddingRight = 12;
            panel.style.paddingTop = panel.style.paddingBottom = 10;
            panel.style.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 0.85f);
            panel.style.borderTopLeftRadius = panel.style.borderTopRightRadius =
                panel.style.borderBottomLeftRadius = panel.style.borderBottomRightRadius = 6;
            root.Add(panel);

            Label title = new("Imported models: what an update costs");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = Color.white;
            title.style.marginBottom = 6;
            panel.Add(title);

            _status = new Label();
            _status.style.color = new Color(0.8f, 0.85f, 0.9f);
            _status.style.whiteSpace = WhiteSpace.Normal;
            _status.style.marginBottom = 8;
            panel.Add(_status);

            _normalsButton = new Button(() => SetSkinnedNormals(!skinnedNormals));
            _viewButton = new Button(() => SetSkipOutOfView(!skipOutOfView));
            _turnButton = new Button(() => Turning = !turning);
            foreach (Button button in new[] { _normalsButton, _viewButton, _turnButton })
            {
                button.style.marginTop = 2;
                button.style.color = Color.white;
                button.style.backgroundColor = new Color(0.18f, 0.22f, 0.28f);
                panel.Add(button);
            }
        }

        private void Refresh()
        {
            if (_status == null)
                return;
            int points = 0;
            int dispatches = 0;
            foreach (ProceduralMeshRenderer host in hosts)
            {
                if (host == null || !host.IsGenerated)
                    continue;
                points += host.VertexCount;
                // From the settings, not from the last update: the first model may be out of view.
                if (dispatches == 0 && host.PathDeformation != null)
                {
                    dispatches = 1 + host.PathDeformation.Paths.Data.DepthRanges.Length +
                                 host.PathDeformation.SurfaceDispatchCount(false);
                }
            }
            _status.text =
                $"{hosts.Length} models, {points} points\n" +
                $"This frame: {UpdatedLastFrame} updated, {SkippedLastFrame} skipped\n" +
                $"Pipeline dispatches for one model, without its deformers: {dispatches}\n" +
                $"Frame: {_frameMilliseconds.ToString("F1", CultureInfo.InvariantCulture)} ms";
            _normalsButton.text = skinnedNormals ? "Normals: skinned" : "Normals: recomputed";
            _viewButton.text = skipOutOfView ? "Out of view: skipped" : "Out of view: updated";
            _turnButton.text = turning ? "Camera: turning" : "Camera: still";
        }
    }
}
