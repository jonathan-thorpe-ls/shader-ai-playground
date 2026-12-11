using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Signals
{
    public enum MaterialPropertyKind
    {
        Float = 0,
        Color = 1,
        /// <summary>A Vector3, written to a Vector property with w = 0.</summary>
        Vector = 2
    }

    [Serializable]
    public sealed class MaterialPropertyEntry
    {
        [Tooltip("The slot is material.<Name>: material.emission for 'emission'.")]
        public string name = "emission";

        [Tooltip("The shader property, such as _EmissionColor, _BaseColor or _Smoothness.")]
        public string property = "_EmissionColor";

        [Tooltip("Float, Color or Vector (a Vector3). The slot has this type.")]
        public MaterialPropertyKind type = MaterialPropertyKind.Color;

        [Tooltip("Multiplies the value. Above 1 on a colour gives HDR emission that blooms.")]
        public float gain = 1f;

        public MaterialPropertyEntry()
        {
        }

        public MaterialPropertyEntry(string name, string property, MaterialPropertyKind type, float gain = 1f)
        {
            this.name = name;
            this.property = property;
            this.type = type;
            this.gain = gain;
        }
    }

    /// <summary>
    /// Material properties of a renderer as slots, one per entry:
    /// <c>material.&lt;name&gt;</c> of type Float, Color or Vector3, written
    /// through a <see cref="MaterialPropertyBlock"/> so the material asset is
    /// untouched. Emission needs its keyword on in the material.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Material Property Control Slot")]
    public sealed class MaterialPropertyControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Color>,
        IControlSlotWriter<Vector3>
    {
        public const string Prefix = "material.";

        [SerializeField, Tooltip("The renderer. Default: the one on this GameObject.")]
        private Renderer targetRenderer;

        [SerializeField, Min(0), Tooltip("Which of the renderer's materials.")]
        private int materialIndex;

        [SerializeField, Tooltip("One slot per entry.")]
        private MaterialPropertyEntry[] entries = { new() };

        private ControlSlotDefinition[] _slots;
        private int[] _ids;
        private bool[] _supported;
        private MaterialPropertyBlock _block;
        private readonly List<Material> _materials = new(4);

        public Renderer TargetRenderer => targetRenderer != null ? targetRenderer : targetRenderer = GetComponent<Renderer>();
        public IReadOnlyList<MaterialPropertyEntry> Entries => entries;

        public void Configure(Renderer renderer, params MaterialPropertyEntry[] values)
        {
            targetRenderer = renderer;
            entries = values ?? Array.Empty<MaterialPropertyEntry>();
            Rebuild();
        }

        private void OnEnable() => Rebuild();

        private void OnValidate()
        {
            if (isActiveAndEnabled)
                Rebuild();
        }

        // Setup: names hashed, properties looked up, missing ones reported. Allocates.
        private void Rebuild()
        {
            _block ??= new MaterialPropertyBlock();
            MaterialPropertyEntry[] list = entries ?? Array.Empty<MaterialPropertyEntry>();
            _slots = new ControlSlotDefinition[list.Length];
            _ids = new int[list.Length];
            _supported = new bool[list.Length];
            Material material = null;
            Renderer renderer = TargetRenderer;
            if (renderer != null)
            {
                renderer.GetSharedMaterials(_materials);
                if ((uint)materialIndex < (uint)_materials.Count)
                    material = _materials[materialIndex];
            }
            for (int index = 0; index < list.Length; index++)
            {
                MaterialPropertyEntry entry = list[index] ?? new MaterialPropertyEntry();
                ControlSlotInfo info = entry.type switch
                {
                    MaterialPropertyKind.Float => ControlSlotInfo.Continuous<float>(),
                    MaterialPropertyKind.Vector => ControlSlotInfo.Continuous<Vector3>(),
                    _ => ControlSlotInfo.Continuous<Color>()
                };
                _slots[index] = new ControlSlotDefinition(Prefix + entry.name, info);
                _ids[index] = Shader.PropertyToID(entry.property ?? string.Empty);
                _supported[index] = material != null && material.HasProperty(_ids[index]);
                if (material != null && !_supported[index])
                    Debug.LogWarning($"{name}: material '{material.name}' has no property '{entry.property}' for slot '{Prefix}{entry.name}'.", this);
            }
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info)
        {
            if (_slots == null)
                Rebuild();
            return ControlSlotDefinition.TryFind(_slots, id, out handle, out info);
        }

        /// <summary>The value last written to a property of the block, for tests.</summary>
        public bool TryReadBlock(string slotName, out Vector4 value)
        {
            value = default;
            if (_slots == null)
                Rebuild();
            Renderer renderer = TargetRenderer;
            for (int index = 0; index < _slots.Length; index++)
            {
                if (_slots[index].Name != slotName || renderer == null)
                    continue;
                renderer.GetPropertyBlock(_block, materialIndex);
                value = entries[index].type == MaterialPropertyKind.Float
                    ? new Vector4(_block.GetFloat(_ids[index]), 0, 0, 0)
                    : _block.GetVector(_ids[index]);
                return true;
            }
            return false;
        }

        private bool Ready(int handle, MaterialPropertyKind kind, out Renderer renderer)
        {
            renderer = null;
            // In Edit Mode a scene that was just opened has not run OnEnable: look at the material on the first write.
            if (_slots == null || _block == null)
                Rebuild();
            if ((uint)handle >= (uint)_slots.Length || entries[handle].type != kind || !_supported[handle])
                return false;
            renderer = TargetRenderer;
            return renderer != null;
        }

        public void Write(int handle, in float value)
        {
            if (!float.IsFinite(value) || !Ready(handle, MaterialPropertyKind.Float, out Renderer renderer))
                return;
            renderer.GetPropertyBlock(_block, materialIndex);
            _block.SetFloat(_ids[handle], value * entries[handle].gain);
            renderer.SetPropertyBlock(_block, materialIndex);
        }

        public void Write(int handle, in Color value)
        {
            if (!float.IsFinite(value.r) || !float.IsFinite(value.g) || !float.IsFinite(value.b) || !float.IsFinite(value.a)
                || !Ready(handle, MaterialPropertyKind.Color, out Renderer renderer))
                return;
            float gain = entries[handle].gain;
            renderer.GetPropertyBlock(_block, materialIndex);
            _block.SetColor(_ids[handle], new Color(value.r * gain, value.g * gain, value.b * gain, value.a));
            renderer.SetPropertyBlock(_block, materialIndex);
        }

        public void Write(int handle, in Vector3 value)
        {
            if (!float.IsFinite(value.x) || !float.IsFinite(value.y) || !float.IsFinite(value.z)
                || !Ready(handle, MaterialPropertyKind.Vector, out Renderer renderer))
                return;
            renderer.GetPropertyBlock(_block, materialIndex);
            _block.SetVector(_ids[handle], (Vector4)(value * entries[handle].gain));
            renderer.SetPropertyBlock(_block, materialIndex);
        }
    }
}
