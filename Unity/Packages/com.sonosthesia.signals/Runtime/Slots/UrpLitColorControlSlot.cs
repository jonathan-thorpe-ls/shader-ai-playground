using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// The base colour of a URP Lit material, through a property block or, with
    /// <c>createMaterialInstance</c>, on a copy of the material. Any other property is
    /// <see cref="MaterialPropertyControlSlot"/>'s.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Signals/URP Lit Color Control Slot")]
    [NoAutoStaticsCleanup]
    public sealed class UrpLitColorControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<Color>
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public const string ColorSlot = "material.color";

        private const int ColorHandle = 0;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(ColorSlot, ControlSlotInfo.Continuous<Color>())
        };

        [SerializeField] private Renderer targetRenderer;
        [SerializeField, Min(0)] private int materialIndex;
        [SerializeField] private bool createMaterialInstance;

        private readonly List<Material> _materials = new(4);
        // The renderer's own copies of its materials, made for createMaterialInstance, and what they replaced.
        // Not marked [NonSerialized]: Unity must carry them across a script reload, or what they replaced is lost.
        private Material[] _instances;
        private Material[] _shared;
        private Renderer _instanced;
        private MaterialPropertyBlock _propertyBlock;
        [NonSerialized] private bool _baseColorSupported;

        public Color LastColor { get; private set; }

        public void Configure(Renderer renderer, int index = 0, bool instance = false)
        {
            targetRenderer = renderer;
            materialIndex = Mathf.Max(index, 0);
            createMaterialInstance = instance;
            Rebuild();
        }

        public bool TryGetControlSlot(ControlSignalId id, out int slotHandle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out slotHandle, out info);

        public void Write(int slotHandle, in Color value)
        {
            if (slotHandle != ColorHandle || !ControlFinite.Is(value))
                return;
            // In Edit Mode a scene that was just opened has not run OnEnable: look at the material on the first write.
            if (_propertyBlock == null)
                Rebuild();
            if (!_baseColorSupported || targetRenderer == null)
                return;

            LastColor = value;
            if (createMaterialInstance)
            {
                if ((uint)materialIndex < (uint)_materials.Count && _materials[materialIndex] != null)
                    _materials[materialIndex].SetColor(BaseColorId, value);
                return;
            }

            targetRenderer.GetPropertyBlock(_propertyBlock, materialIndex);
            _propertyBlock.SetColor(BaseColorId, value);
            targetRenderer.SetPropertyBlock(_propertyBlock, materialIndex);
        }

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled)
                Rebuild();
        }

        private void OnDestroy() => ReleaseInstances();

        /// <summary>Copies the renderer's materials, as <c>Renderer.materials</c> does, and keeps the copies to destroy them.</summary>
        private void CreateInstances()
        {
            _instanced = targetRenderer;
            _shared = targetRenderer.sharedMaterials;
            _instances = new Material[_shared.Length];
            for (int index = 0; index < _shared.Length; index++)
                if (_shared[index] != null)
                    _instances[index] = new Material(_shared[index]) { hideFlags = HideFlags.DontSave };
            targetRenderer.sharedMaterials = _instances;
        }

        private void ReleaseInstances()
        {
            if (_instances == null)
                return;
            if (_instanced != null)
                _instanced.sharedMaterials = _shared;
            foreach (Material material in _instances)
            {
                if (Application.isPlaying)
                    Destroy(material);
                else
                    DestroyImmediate(material);
            }
            _instances = null;
            _shared = null;
            _instanced = null;
        }

        private void Rebuild()
        {
            _propertyBlock ??= new MaterialPropertyBlock();
            _baseColorSupported = false;
            if (_instances != null && (!createMaterialInstance || targetRenderer != _instanced))
                ReleaseInstances();
            _materials.Clear();
            if (targetRenderer == null)
                return;
            if (createMaterialInstance && _instances == null)
                CreateInstances();
            targetRenderer.GetSharedMaterials(_materials);
            if ((uint)materialIndex >= (uint)_materials.Count || _materials[materialIndex] == null)
                return;

            Material material = _materials[materialIndex];
            _baseColorSupported = material.HasProperty(BaseColorId);
            if (!_baseColorSupported)
                Debug.LogWarning(
                    $"Material '{material.name}' has no _BaseColor property.",
                    this);
        }
    }
}
