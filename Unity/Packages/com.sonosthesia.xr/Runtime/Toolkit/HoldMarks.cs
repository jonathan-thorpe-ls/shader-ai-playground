using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// Brackets at the corners of what can be held: faint in <i>Edit</i>, bright when a hand points
    /// at it, coloured while it is held or selected, lighter when also pointed at; nothing in
    /// <i>Perform</i> unless a hand points at it. Redrawn when one of these changes and at no other time.
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(XRHold))]
    [AddComponentMenu("Sonosthesia/XR/Hold Marks")]
    public sealed class HoldMarks : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("An unlit material whose _BaseColor is set; the pipeline's own if empty.")]
        [SerializeField] private Material material;
        [SerializeField] private Color idle = new(0.55f, 0.6f, 0.68f);
        [SerializeField] private Color pointed = Color.white;
        [SerializeField] private Color chosen = new(1f, 0.62f, 0.15f);
        [Tooltip("Thickness of a bracket, in metres. A thing larger than 30 cm has thicker ones.")]
        [Min(0.0005f)] [SerializeField] private float thickness = 0.003f;
        [Tooltip("Space between the object and its brackets, in metres.")]
        [Min(0f)] [SerializeField] private float gap = 0.006f;

        [Tooltip("Whether they show in Perform when a hand points at the object. Off for what is played: they would flash at each note.")]
        [SerializeField] private bool inPerform = true;

        [NonSerialized] private XRHold _hold;
        [NonSerialized] private XRWorkspace _workspace;
        [NonSerialized] private MeshRenderer _marks;
        [NonSerialized] private Mesh _mesh;
        [NonSerialized] private MaterialPropertyBlock _block;

        /// <summary>Whether the brackets are drawn now.</summary>
        public bool IsShown => _marks != null && _marks.enabled;

        public Color Shown { get; private set; }

        public void Configure(Material marks) => material = marks;

        public bool InPerform
        {
            get => inPerform;
            set
            {
                inPerform = value;
                Show();
            }
        }

        private void OnEnable()
        {
            _hold = GetComponent<XRHold>();
            _hold.StateChanged += Show;
            _workspace = _hold.Workspace;
            if (_workspace != null)
            {
                _workspace.ModeChanged += OnMode;
                _workspace.SelectionChanged += OnSelection;
            }
            if (_marks == null) Build();
            Show();
        }

        private void OnDisable()
        {
            if (_hold != null) _hold.StateChanged -= Show;
            if (_workspace != null)
            {
                _workspace.ModeChanged -= OnMode;
                _workspace.SelectionChanged -= OnSelection;
            }
            if (_marks != null) _marks.enabled = false;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        private void OnMode(XRMode mode) => Show();
        private void OnSelection(Selectable selected) => Show();

        private void Show()
        {
            if (_marks == null) return;
            bool editing = _hold.CanHold;
            bool isChosen = _hold.IsHeld || editing && _workspace != null && _hold.Selectable != null && _workspace.Selected == _hold.Selectable;
            _marks.enabled = isActiveAndEnabled && (editing || inPerform && _hold.isHovered);
            // What is selected stays so to the eye while a hand points at it.
            Shown = isChosen ? _hold.isHovered && !_hold.IsHeld ? Color.Lerp(chosen, pointed, 0.4f) : chosen : _hold.isHovered ? pointed : idle;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColor, Shown);
            _marks.SetPropertyBlock(_block);
        }

        /// <summary>Measures the object again, after its shape or its parts changed.</summary>
        public void Refresh()
        {
            if (_marks != null)
            {
                // Destroyed at the end of the frame only: until then neither drawn nor measured.
                _marks.gameObject.SetActive(false);
                Destroy(_marks.gameObject);
            }
            if (_mesh != null) Destroy(_mesh);
            Build();
            Show();
        }

        private void Build()
        {
            Bounds bounds = Measure();
            Vector3 scale = transform.lossyScale;
            GameObject made = new("Marks") { hideFlags = HideFlags.DontSave };
            made.transform.SetParent(transform, false);
            // The brackets are as thick on every object: the scale of the object is taken out of them.
            made.transform.localScale = new Vector3(1f / Safe(scale.x), 1f / Safe(scale.y), 1f / Safe(scale.z));
            Vector3 extents = Vector3.Scale(bounds.extents, Abs(scale));
            // A large thing is held from afar, where a thin line is lost.
            float thick = Mathf.Max(thickness, 0.02f * Mathf.Max(extents.x, extents.y, extents.z));
            _mesh = Brackets(Vector3.Scale(bounds.center, scale), extents + Vector3.one * Mathf.Max(gap, thick), thick);
            made.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _marks = made.AddComponent<MeshRenderer>();
            _marks.sharedMaterial = material != null ? material : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            _marks.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _marks.receiveShadows = false;
        }

        private static float Safe(float v) => Mathf.Abs(v) < 1e-5f ? 1e-5f : v;
        private static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>The meshes of this object and of its parts, in its own space.</summary>
        private Bounds Measure()
        {
            bool any = false;
            Bounds bounds = new(Vector3.zero, Vector3.zero);
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            {
                // What has a hold of its own (a handle) is not a part of the object.
                if (filter.sharedMesh == null || filter.GetComponentInParent<XRHold>() != _hold) continue;
                Bounds b = filter.sharedMesh.bounds;
                Matrix4x4 m = toLocal * filter.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, Corner(i)));
                    if (any) bounds.Encapsulate(corner);
                    else bounds = new Bounds(corner, Vector3.zero);
                    any = true;
                }
            }
            return any ? bounds : new Bounds(Vector3.zero, Vector3.one * 0.1f);
        }

        private static Vector3 Corner(int i) => new((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);

        private static Mesh Brackets(Vector3 center, Vector3 extents, float thickness)
        {
            List<Vector3> vertices = new(8 * 3 * 8);
            List<int> triangles = new(8 * 3 * 36);
            // Each arm by its own edge, so that a flat thing has corners too, and not eight lumps.
            float longest = Mathf.Max(0.05f, thickness * 12f);
            Vector3 arms = new(Mathf.Min(extents.x * 0.6f, longest), Mathf.Min(extents.y * 0.6f, longest), Mathf.Min(extents.z * 0.6f, longest));
            for (int i = 0; i < 8; i++)
            {
                Vector3 sign = Corner(i);
                Vector3 corner = center + Vector3.Scale(extents, sign);
                for (int axis = 0; axis < 3; axis++)
                {
                    float arm = Mathf.Max(arms[axis], thickness);
                    Vector3 half = Vector3.one * (thickness * 0.5f);
                    half[axis] = arm * 0.5f;
                    Vector3 at = corner;
                    at[axis] -= sign[axis] * (arm - thickness) * 0.5f;
                    Box(vertices, triangles, at, half);
                }
            }
            Mesh mesh = new() { name = "Marks", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        private static readonly int[] BoxTriangles =
        {
            0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4,
            2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5,
        };

        private static void Box(List<Vector3> vertices, List<int> triangles, Vector3 center, Vector3 half)
        {
            int first = vertices.Count;
            for (int i = 0; i < 8; i++) vertices.Add(center + Vector3.Scale(half, Corner(i)));
            foreach (int t in BoxTriangles) triangles.Add(first + t);
        }
    }
}
