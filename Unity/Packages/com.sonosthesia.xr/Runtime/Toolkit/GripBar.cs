using UnityEngine;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>The bar by which a hand moves something whole: an instrument, the panel. Where it hangs is its owner's.</summary>
    public static class GripBar
    {
        /// <summary>The bar's length and thickness, in metres.</summary>
        public const float Length = 0.12f, Thickness = 0.018f;

        private static readonly Color AtRest = new(0.62f, 0.72f, 0.82f);

        /// <summary>Makes one, switched off, that moves a target.</summary>
        public static Movable Make(Transform parent, Material material, MoveRules rules, Transform target)
        {
            GameObject made = new("Grip") { hideFlags = HideFlags.DontSave };
            made.SetActive(false);
            made.transform.SetParent(parent, false);
            BoxCollider reach = made.AddComponent<BoxCollider>();
            reach.size = new Vector3(Length + 0.02f, Thickness + 0.02f, Thickness + 0.02f);
            // Solid, as the rays pass through triggers, and in the way of nothing that physics moves.
            reach.excludeLayers = ~0;
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            bar.name = "Bar";
            bar.GetComponent<Collider>().enabled = false;
            Object.Destroy(bar.GetComponent<Collider>());
            bar.transform.SetParent(made.transform, false);
            bar.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            bar.transform.localScale = new Vector3(Thickness, Length * 0.5f, Thickness);
            Renderer look = bar.GetComponent<Renderer>();
            look.sharedMaterial = material != null ? material : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Movable grip = made.AddComponent<Movable>();
            grip.colliders.Clear();
            grip.colliders.Add(reach);
            grip.Configure(rules, target);
            made.AddComponent<HoldTint>().Configure(look, AtRest);
            return grip;
        }
    }
}
