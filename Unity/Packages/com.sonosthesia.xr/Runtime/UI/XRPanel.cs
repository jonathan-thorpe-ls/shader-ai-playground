using System;
using System.Collections.Generic;
using Sonosthesia.XR.Toolkit;
using Unity.Scripting.LifecycleManagement;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Sonosthesia.XR.UI
{
    /// <summary>
    /// The panel in the world (Design §7): worked with the ray or a fingertip in both modes, moved by
    /// the bar below it, and brought before the user by the lower button of a controller. Put it on an
    /// empty object with the pages it may show beside it; it makes the rest as the scene plays.
    /// Its object stays upright, and its face leans back.
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/XR Panel")]
    public sealed class XRPanel : MonoBehaviour
    {
        /// <summary>The settings the package comes with: in the world, with its theme.</summary>
        public const string DefaultSettings = "Packages/com.sonosthesia.xr/Runtime/UI/XRPanelSettings.asset";

        /// <summary>Its width and height in millimetres, each of which is a pixel of its style sheet.</summary>
        public const int Width = 440, Height = 520;

        /// <summary>How far before the head it is brought, and how far below the eyes its middle is then, in metres.</summary>
        public const float Reach = 0.6f, BelowEyes = 0.28f;

        /// <summary>How far to the side of the hand that asks, in degrees: what the user looked at stays in sight.</summary>
        public const float Aside = 28f;

        /// <summary>The depth of the box a fingertip presses, in metres.</summary>
        private const float Depth = 0.02f;

        [Tooltip("In the world, with a collider that is kept: the package's own, XRPanelSettings.")]
        [SerializeField] private PanelSettings settings;
        [Tooltip("An unlit material whose _BaseColor is set, for the bar; the pipeline's own if empty.")]
        [SerializeField] private Material material;
        [Tooltip("How far its face leans back, in degrees.")]
        [Range(0f, 60f)] [SerializeField] private float lean = 15f;

        private readonly List<XRPage> _pages = new();
        private readonly List<XRRigHand> _hands = new();
        [NonSerialized] private XRWorkspace _workspace;
        [NonSerialized] private GameObject _face;
        [NonSerialized] private UIDocument _document;
        [NonSerialized] private Movable _grip;
        [NonSerialized] private XRPanelView _view;

        /// <summary>What it shows; null until the frame after it was switched on.</summary>
        public XRPanelView View => _view;

        /// <summary>The bar it is moved by.</summary>
        public Movable Grip => _grip;

        public void Configure(PanelSettings panelSettings, Material bar)
        {
            settings = panelSettings;
            material = bar;
        }

        private void OnEnable()
        {
            if (settings == null)
            {
                Debug.LogError($"{name}: the panel has no settings. Give it {DefaultSettings}.", this);
                enabled = false;
                return;
            }
            _workspace = XRWorkspace.Of(gameObject.scene);
            GetComponents(_pages);
            if (_face == null) Make();
            _face.SetActive(true);
            _grip.gameObject.SetActive(true);
            ListenForPresses();
            foreach (XRRigHand hand in FindObjectsByType<XRRigHand>(FindObjectsInactive.Include))
            {
                if (hand.gameObject.scene != gameObject.scene) continue;
                hand.LowerPressed += OnLower;
                _hands.Add(hand);
            }
        }

        private void OnDisable()
        {
            foreach (XRRigHand hand in _hands)
                if (hand != null) hand.LowerPressed -= OnLower;
            _hands.Clear();
            _view?.Dispose();
            _view = null;
            if (_face != null) _face.SetActive(false);
            if (_grip != null) _grip.gameObject.SetActive(false);
        }

        private void Update()
        {
            // The document makes its root when it likes, and again after it was switched off.
            VisualElement root = _document != null ? _document.rootVisualElement : null;
            if (root == null || _workspace == null || _view != null && _view.Root == root) return;
            _view?.Dispose();
            _view = new XRPanelView(root, _workspace, _pages);
        }

        /// <summary>Where the middle of one of its elements is in the world, once it has been laid out.</summary>
        public Vector3 PlaceOf(VisualElement element)
        {
            // In the units of the face, with y up.
            Rect r = element.worldBound;
            return _face.transform.TransformPoint(new Vector3(r.center.x, r.center.y, 0f));
        }

        /// <summary>The way one looks to read it straight on.</summary>
        public Vector3 Facing => _face != null ? _face.transform.forward : transform.rotation * Quaternion.Euler(lean, 0f, 0f) * Vector3.forward;

        /// <summary>Puts it before a head, on the side of the hand that asks, turned to the head. Not while it is held.</summary>
        public void Bring(Transform head, XRSide side)
        {
            if (_grip != null && _grip.IsHeld) return;
            Vector3 ahead = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            // Looking straight up or down: where the top of the head points.
            if (ahead.sqrMagnitude < 1e-3f) ahead = Vector3.ProjectOnPlane(head.up, Vector3.up);
            ahead = Quaternion.AngleAxis(side == XRSide.Left ? -Aside : Aside, Vector3.up) * ahead.normalized;
            transform.SetPositionAndRotation(head.position + ahead * Reach + Vector3.down * BelowEyes, Quaternion.LookRotation(ahead, Vector3.up));
        }

        private void OnLower(XRRigHand hand)
        {
            XROrigin rig = hand.GetComponentInParent<XROrigin>();
            if (rig != null && rig.Camera != null) Bring(rig.Camera.transform, hand.Side);
        }

        private void Make()
        {
            _face = new GameObject("Face") { hideFlags = HideFlags.DontSave };
            _face.SetActive(false);
            _face.transform.SetParent(transform, false);
            _face.transform.localRotation = Quaternion.Euler(lean, 0f, 0f);
            // A hundred pixels are a unit of the panel: so a pixel is a millimetre.
            _face.transform.localScale = Vector3.one * 0.1f;
            // Its own box: the one UI Toolkit would make comes too late and has no depth (Design §3).
            BoxCollider box = _face.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(Width * 0.01f, Height * 0.01f, Depth * 10f);
            XRSimpleInteractable pressed = _face.AddComponent<XRSimpleInteractable>();
            pressed.colliders.Add(box);
            XRPokeFilter filter = _face.AddComponent<XRPokeFilter>();
            filter.pokeInteractable = pressed;
            filter.pokeCollider = box;
            _document = _face.AddComponent<UIDocument>();
            _document.panelSettings = settings;
            _document.worldSpaceSize = new Vector2(Width, Height);

            MoveRules rules = MoveRules.Default;
            rules.turn = MoveTurn.Upright;
            Quaternion leaning = Quaternion.Euler(lean, 0f, 0f);
            _grip = GripBar.Make(transform, material, rules, transform);
            _grip.IsTool = true;
            _grip.transform.localPosition = leaning * new Vector3(0f, -0.0005f * Height - 0.035f, 0f);
        }

        /// <summary>
        /// What a press needs besides the panel, one of each for all panels. Each is looked for by
        /// itself: a scene may have its own, and an interactor of the Toolkit that comes first makes an
        /// event system without the other two.
        /// </summary>
        private void ListenForPresses()
        {
            GameObject made = null;
            GameObject Input()
            {
                if (made != null) return made;
                // Without a flag that would hide it from the next panel that looks, and in the
                // panel's scene, where it stays when this panel goes.
                made = new GameObject("Panel Input");
                made.SetActive(false);
                SceneManager.MoveGameObjectToScene(made, gameObject.scene);
                return made;
            }

            if (EventSystem.current == null && FindAnyObjectByType<EventSystem>() == null)
            {
                Input().AddComponent<EventSystem>();
                Input().AddComponent<XRUIInputModule>();
            }
            if (FindAnyObjectByType<PanelInputConfiguration>() == null)
                Input().AddComponent<PanelInputConfiguration>().panelInputRedirection = PanelInputConfiguration.PanelInputRedirection.Never;
            if (FindAnyObjectByType<XRUIToolkitManager>() == null) Input().AddComponent<XRUIToolkitManager>();
            if (made != null) made.SetActive(true);
        }

#if UNITY_EDITOR
        private void Reset() => settings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(DefaultSettings);
#endif

        /// <summary>It is made as the scene plays: before that its outline shows where it will be.</summary>
        private void OnDrawGizmos()
        {
            if (_face != null) return;
            Gizmos.matrix = transform.localToWorldMatrix * Matrix4x4.Rotate(Quaternion.Euler(lean, 0f, 0f));
            Gizmos.color = new Color(0.7f, 0.8f, 0.95f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(Width * 0.001f, Height * 0.001f, 0f));
        }
    }
}
