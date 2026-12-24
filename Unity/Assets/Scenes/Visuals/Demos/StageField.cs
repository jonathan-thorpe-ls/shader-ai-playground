using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.Visuals.Demos
{
    /// <summary>
    /// Draws one object many times over a field, each with its own place in the shader, such as the blades of a
    /// lawn. The controls and the points of the object reach every copy; the object itself is not drawn.
    /// </summary>
    [RequireComponent(typeof(MeshRenderer), typeof(MeshFilter))]
    [DefaultExecutionOrder(1200)] // After Visual Controls and Visual Points (1100).
    public sealed class StageField : MonoBehaviour
    {
        private const int Batch = 500;

        [SerializeField, Tooltip("The half size of the field.")] private Vector2 size = new(3f, 2f);
        [SerializeField, Tooltip("How far apart the copies stand.")] private float spacing = 0.1f;
        [SerializeField] private Vector2 scale = new(0.8f, 1.2f);

        private readonly List<Matrix4x4[]> _batches = new();
        [NonSerialized] private MaterialPropertyBlock _block;
        [NonSerialized] private MeshRenderer _renderer;
        [NonSerialized] private Mesh _mesh;

        public int Count { get; private set; }

        public void Configure(Vector2 halfSize, float apart, Vector2 scales)
        {
            size = halfSize;
            spacing = apart;
            scale = scales;
        }

        private void OnEnable()
        {
            _block = new MaterialPropertyBlock();
            _renderer = GetComponent<MeshRenderer>();
            _mesh = GetComponent<MeshFilter>().sharedMesh;
            _renderer.forceRenderingOff = true;
            _batches.Clear();
            var all = new List<Matrix4x4>();
            var random = new System.Random(1234);
            float Next() => (float)random.NextDouble();
            Vector3 own = transform.localScale;
            for (float z = -size.y; z <= size.y; z += spacing)
                for (float x = -size.x; x <= size.x; x += spacing)
                    all.Add(Matrix4x4.TRS(transform.position + new Vector3(x + (Next() - 0.5f) * spacing, 0f, z + (Next() - 0.5f) * spacing),
                        transform.rotation, own * Mathf.Lerp(scale.x, scale.y, Next())));
            Count = all.Count;
            for (int i = 0; i < all.Count; i += Batch) _batches.Add(all.GetRange(i, Mathf.Min(Batch, all.Count - i)).ToArray());
        }

        private void OnDisable() => _renderer.forceRenderingOff = false;

        private void LateUpdate()
        {
            _renderer.GetPropertyBlock(_block);
            var draw = new RenderParams(_renderer.sharedMaterial)
            {
                matProps = _block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                worldBounds = new Bounds(transform.position, new Vector3(size.x * 2f + 2f, 4f, size.y * 2f + 2f))
            };
            foreach (Matrix4x4[] batch in _batches) Graphics.RenderMeshInstanced(draw, _mesh, 0, batch);
        }
    }
}
