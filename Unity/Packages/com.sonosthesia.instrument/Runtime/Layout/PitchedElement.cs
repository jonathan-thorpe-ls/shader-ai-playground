using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// One object of a layout (plan §5.9): its identifier, step, pitch as typed and as a number,
    /// label, place in the period, class and template, written by its <see cref="PitchedLayout"/>.
    /// The number is also written into the object's <c>ContactPitch</c>, which the sources read.
    /// It raises <see cref="Changed"/> when the layout sets something new, for a template's own
    /// scripts. Its colour is applied through a property block, again whenever it is enabled.
    /// </summary>
    [NoAutoStaticsCleanup]
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Instrument/Pitched Element")]
    public sealed class PitchedElement : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int PlainColor = Shader.PropertyToID("_Color");
        private static MaterialPropertyBlock _block;

        [SerializeField] private int id;
        [SerializeField] private bool hasStep;
        [SerializeField] private int step;
        [SerializeField] private float pitch;
        [SerializeField] private string pitchText = "";
        [SerializeField] private string label = "";
        [SerializeField] private float placeInPeriod;
        [SerializeField] private int classIndex;
        [SerializeField] private bool ghost;
        [SerializeField] private bool muted;
        [SerializeField] private bool pinned;
        [SerializeField] private string template = "";
        [SerializeField] private string madeFrom = "";
        [SerializeField] private GameObject madeFromPrefab;
        [SerializeField] private Color color = Color.white;

        public int Id => id;
        public bool HasStep => hasStep;
        public int Step => step;
        public float Pitch => pitch;
        public string PitchText => pitchText;
        public string Label => label;
        public float PlaceInPeriod => placeInPeriod;
        public int Class => classIndex;
        public bool Ghost => ghost;
        public bool Muted => muted;
        public bool Pinned => pinned;
        public string Template => template;
        /// <summary>What the object was made from: the prefab's name, or the template's shape and contact. Another means the object is made again.</summary>
        public string MadeFrom => madeFrom;
        /// <summary>The prefab the object was made from, which is compared by reference; none on an object made before Phase 3.</summary>
        public GameObject MadeFromPrefab => madeFromPrefab;
        public Color Color => color;
        public bool IsRoot => Mathf.Abs(placeInPeriod) < 1e-4f;
        public bool WritesChannel => !ghost && !muted;

        /// <summary>The layout that made the element: its parent's.</summary>
        public PitchedLayout Layout => transform.parent != null ? transform.parent.GetComponent<PitchedLayout>() : null;

        /// <summary>Raised when the layout gave the element something new.</summary>
        public event Action<PitchedElement> Changed;

        /// <summary>True when a slot and a colour would change something on this element.</summary>
        public bool Differs(in LayoutSlot slot, Color slotColor) =>
            id != slot.Id || hasStep != slot.HasStep || step != slot.Step || pitch != slot.Pitch || pitchText != (slot.PitchText ?? "") ||
            label != (slot.Label ?? "") || placeInPeriod != slot.PlaceInPeriod || classIndex != slot.Class || ghost != slot.Ghost ||
            muted != slot.Muted || pinned != slot.Pinned || template != (slot.Template ?? "") || color != slotColor;

        /// <summary>True when what a contact plays, or what is read of it, is not the slot's.</summary>
        public bool DiffersInPitch(in LayoutSlot slot) =>
            hasStep != slot.HasStep || step != slot.Step || pitch != slot.Pitch || label != (slot.Label ?? "") || placeInPeriod != slot.PlaceInPeriod;

        /// <summary>Takes a slot's values; the layout records the element for undo first.</summary>
        public void Assign(in LayoutSlot slot, Color slotColor)
        {
            id = slot.Id;
            hasStep = slot.HasStep;
            step = slot.Step;
            pitch = slot.Pitch;
            pitchText = slot.PitchText ?? "";
            label = slot.Label ?? "";
            placeInPeriod = slot.PlaceInPeriod;
            classIndex = slot.Class;
            ghost = slot.Ghost;
            muted = slot.Muted;
            pinned = slot.Pinned;
            template = slot.Template ?? "";
            color = slotColor;
            ApplyColor();
            Changed?.Invoke(this);
        }

        /// <summary>Set by <see cref="ElementBuilder"/> on an element just made, or made before prefabs were kept by reference.</summary>
        internal void SetMadeFrom(string value, GameObject prefab)
        {
            madeFrom = value ?? "";
            madeFromPrefab = prefab;
        }

        private void OnEnable() => ApplyColor();

        /// <summary>Writes the element's colour into every renderer below it, as a property block (not saved, so not a change to the scene).</summary>
        public void ApplyColor()
        {
            _block ??= new MaterialPropertyBlock();
            foreach (Renderer target in GetComponentsInChildren<Renderer>(true))
            {
                target.GetPropertyBlock(_block);
                _block.SetColor(BaseColor, color);
                _block.SetColor(PlainColor, color);
                target.SetPropertyBlock(_block);
            }
        }
    }
}
