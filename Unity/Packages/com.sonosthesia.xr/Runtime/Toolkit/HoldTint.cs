using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// The colour of a handle: its own at rest, white when a hand points at it, orange while it is
    /// held, as the brackets of <see cref="HoldMarks"/> are.
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(XRHold))]
    [AddComponentMenu("Sonosthesia/XR/Hold Tint")]
    public sealed class HoldTint : MonoBehaviour
    {
        public static readonly Color Held = new(1f, 0.62f, 0.15f), Pointed = Color.white;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Renderer target;
        [SerializeField] private Color idle = new(0.35f, 0.9f, 1f);

        [NonSerialized] private XRHold _hold;
        [NonSerialized] private MaterialPropertyBlock _block;

        public Color Shown { get; private set; }

        public void Configure(Renderer tinted, Color atRest)
        {
            target = tinted;
            idle = atRest;
            Show();
        }

        private void OnEnable()
        {
            _hold = GetComponent<XRHold>();
            _hold.StateChanged += Show;
            Show();
        }

        private void OnDisable()
        {
            if (_hold != null) _hold.StateChanged -= Show;
        }

        private void Show()
        {
            if (target == null) return;
            Shown = _hold == null ? idle : _hold.IsHeld ? Held : _hold.isHovered && _hold.CanHold ? Pointed : idle;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColor, Shown);
            target.SetPropertyBlock(_block);
        }
    }
}
