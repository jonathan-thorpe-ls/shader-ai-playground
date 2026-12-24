using Sonosthesia.Channels.Interaction;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// Makes an element from a template and keeps it in step with its slot (plan §5.9): its name,
    /// pose and size, its pitch (into <see cref="ContactPitch"/>), its source's channel and
    /// whether it writes at all, its profile, its colour. Every write is skipped when the value is
    /// already there, so that a layout made again with nothing changed changes nothing.
    /// </summary>
    public static class ElementBuilder
    {
        /// <summary>The size of the primitive of a shape at scale 1: a cylinder and a capsule are 2 tall.</summary>
        public static Vector3 NaturalSize(TemplateShape shape) => shape is TemplateShape.Cylinder or TemplateShape.Capsule ? new Vector3(1f, 2f, 1f) : Vector3.one;

        public static PrimitiveType PrimitiveOf(TemplateShape shape) => shape switch
        {
            TemplateShape.Sphere => PrimitiveType.Sphere,
            TemplateShape.Cylinder => PrimitiveType.Cylinder,
            TemplateShape.Capsule => PrimitiveType.Capsule,
            _ => PrimitiveType.Cube,
        };

        public static PitchedElement Make(PitchedLayout layout, ElementTemplate template, in LayoutSlot slot, IElementFactory factory)
        {
            GameObject made;
            if (template != null && template.IsPrefab)
            {
                made = factory.Instantiate(template.prefab, layout.transform);
            }
            else
            {
                TemplateShape shape = template?.shape ?? TemplateShape.Cube;
                made = GameObject.CreatePrimitive(PrimitiveOf(shape));
                // In Play Mode a source binds when it is enabled: the object waits, inactive,
                // until Apply has given it its channel, and switches it on last.
                if (Application.isPlaying) made.SetActive(false);
                if (shape == TemplateShape.Cylinder) FitCylinderCollider(made);
                made.transform.SetParent(layout.transform, false);
                factory.Created(made);
                if (template?.material != null) made.GetComponent<Renderer>().sharedMaterial = template.material;
            }
            made.name = NameOf(template, slot);
            if (!made.TryGetComponent(out InteractionEndpoint _)) factory.AddComponent<InteractionEndpoint>(made);
            if (!made.TryGetComponent(out ContactPitch _)) factory.AddComponent<ContactPitch>(made);
            if (template != null && !template.IsPrefab)
            {
                factory.AddComponent<ContactProfile>(made);
                if (template.contact == ContactKind.Touch) factory.AddComponent<TouchSource>(made);
                else factory.AddComponent<CollisionChannelSource>(made);
            }
            PitchedElement element = factory.AddComponent<PitchedElement>(made);
            element.SetMadeFrom(MadeFrom(template), template?.prefab);
            return element;
        }

        /// <summary>
        /// A cylinder's own collider is a capsule, which on a flat cylinder (a drum head, a cymbal)
        /// is a ball: the element gets a convex collider of its mesh instead, so that what strikes
        /// it or touches it meets the shape that is drawn. Done before the factory is told of the
        /// object, so that its undo covers it.
        /// </summary>
        private static void FitCylinderCollider(GameObject made)
        {
            if (made.TryGetComponent(out CapsuleCollider capsule)) Object.DestroyImmediate(capsule);
            MeshCollider fitted = made.AddComponent<MeshCollider>();
            fitted.sharedMesh = made.GetComponent<MeshFilter>().sharedMesh;
            fitted.convex = true;
        }

        /// <summary>What an object of a template is made from; an element made from something else is made again.</summary>
        public static string MadeFrom(ElementTemplate template) =>
            template == null ? "" : template.IsPrefab ? "prefab:" + template.prefab.name
                : template.shape == TemplateShape.Cylinder ? $"{template.shape}:{template.contact}:mesh" : $"{template.shape}:{template.contact}";

        /// <summary>Whether an element was made from what a template describes now: a prefab by reference, or by name for an element saved before the reference was kept.</summary>
        public static bool IsMadeFrom(PitchedElement element, ElementTemplate template) =>
            template != null && template.IsPrefab && element.MadeFromPrefab != null
                ? element.MadeFromPrefab == template.prefab
                : element.MadeFrom == MadeFrom(template);

        /// <summary>The scale that gives an element the size its slot is made at, from the size of what it was made of.</summary>
        public static Vector3 ScaleOf(ElementTemplate template, in LayoutSlot slot)
        {
            Vector3 natural = template == null ? Vector3.one : template.IsPrefab ? template.prefabSize : NaturalSize(template.shape);
            Vector3 size = slot.MadeSize;
            return new Vector3(Divide(size.x, natural.x), Divide(size.y, natural.y), Divide(size.z, natural.z));
        }

        /// <summary>Whether an element is as its slot and template would make it: nothing for <see cref="Apply"/> to move, size, retune or colour.</summary>
        public static bool Matches(PitchedElement element, ElementTemplate template, in LayoutSlot slot, Color color)
        {
            Transform t = element.transform;
            return IsMadeFrom(element, template) && !element.Differs(slot, color) && IsPlaced(t, slot, ScaleOf(template, slot));
        }

        private static bool IsPlaced(Transform t, in LayoutSlot slot, Vector3 scale) =>
            Near(t.localPosition, slot.Position) && Near(t.localRotation, slot.Rotation) && Near(t.localScale, scale);

        /// <summary>The material a primitive is made with, for a template whose own was taken away.</summary>
        private static Material PlainMaterial()
        {
            GameObject made = GameObject.CreatePrimitive(PrimitiveType.Quad);
            made.hideFlags = HideFlags.HideAndDontSave;
            Material plain = made.GetComponent<Renderer>().sharedMaterial;
            if (Application.isPlaying)
            {
                made.SetActive(false);
                Object.Destroy(made);
            }
            else Object.DestroyImmediate(made);
            return plain;
        }

        public static string NameOf(ElementTemplate template, in LayoutSlot slot) =>
            $"{(template != null ? template.name : "element")} {slot.Id} ({slot.Label})";

        /// <summary>Brings an element in step with its slot; true if anything changed.</summary>
        public static bool Apply(PitchedLayout layout, PitchedElement element, ElementTemplate template, in LayoutSlot slot, Color color, IElementFactory factory)
        {
            bool changed = false;
            GameObject target = element.gameObject;
            Transform t = element.transform;
            // Inactive: made in Play Mode and waiting for its channel, or put away by a factory that
            // could not remove it (a child of a prefab instance) and its slot is back. Switched on
            // last, once its sources are set: a source binds to its channel when it is enabled.
            bool inactive = !target.activeSelf;

            string name = NameOf(template, slot);
            if (target.name != name)
            {
                factory.Record(target);
                target.name = name;
                changed = true;
            }

            Vector3 scale = ScaleOf(template, slot);
            if (!IsPlaced(t, slot, scale))
            {
                factory.Record(t);
                t.SetLocalPositionAndRotation(slot.Position, slot.Rotation);
                t.localScale = scale;
                changed = true;
            }

            if (template != null && template.IsPrefab && element.MadeFromPrefab != template.prefab)
            {
                factory.Record(element);
                element.SetMadeFrom(MadeFrom(template), template.prefab);
                changed = true;
            }

            if (element.Differs(slot, color))
            {
                factory.Record(element);
                element.Assign(slot, color);
                changed = true;
            }

            if (target.TryGetComponent(out ContactPitch contactPitch) && contactPitch.Pitch != ContactPitch.Clamp(slot.Pitch))
            {
                factory.Record(contactPitch);
                contactPitch.Configure(slot.Pitch);
                changed = true;
            }

            if (template != null && !template.IsPrefab)
            {
                if (target.TryGetComponent(out ContactProfile profile) && (profile.Sharpness != template.sharpness || profile.Hardness != template.hardness))
                {
                    factory.Record(profile);
                    profile.Configure(template.sharpness, template.hardness, profile.Mass);
                    changed = true;
                }
                if (target.TryGetComponent(out Renderer renderer) && renderer.sharedMaterial != template.material)
                {
                    // With no material in the template, an object keeps the one it has, unless the layout gave it that one.
                    Material material = template.material != null ? template.material : layout.WasMadeWith(renderer.sharedMaterial) ? PlainMaterial() : null;
                    if (material != null)
                    {
                        factory.Record(renderer);
                        renderer.sharedMaterial = material;
                        changed = true;
                    }
                }
            }

            bool writes = slot.WritesChannel;
            if (target.TryGetComponent(out TouchSource touch))
            {
                string channel = layout.Definition.channels.touch;
                if (touch.ChannelName != channel)
                {
                    factory.Record(touch);
                    touch.Configure(channel, touch.Volume, touch.DistanceMode, touch.MaximumLength);
                    changed = true;
                }
                if (touch.enabled != writes)
                {
                    factory.Record(touch);
                    touch.enabled = writes;
                    changed = true;
                }
            }
            if (target.TryGetComponent(out CollisionChannelSource collision))
            {
                string channel = layout.Definition.channels.collision;
                if (collision.ChannelName != channel)
                {
                    factory.Record(collision);
                    collision.Configure(channel, collision.MinimumImpulse, collision.MaximumLength, collision.HoldTime, collision.HoldDistance);
                    changed = true;
                }
                if (collision.enabled != writes)
                {
                    factory.Record(collision);
                    collision.enabled = writes;
                    changed = true;
                }
            }
            if (inactive)
            {
                factory.Record(target);
                target.SetActive(true);
                changed = true;
            }
            return changed;
        }

        /// <summary>The kind of contact an element writes, from its source; false for none.</summary>
        public static bool TryContactOf(GameObject target, out ContactKind kind)
        {
            kind = ContactKind.Touch;
            if (target.TryGetComponent(out TouchSource _)) return true;
            kind = ContactKind.Collision;
            return target.TryGetComponent(out CollisionChannelSource _);
        }

        private static float Divide(float a, float b) => Mathf.Abs(b) < 1e-6f ? a : a / b;
        private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-12f;
        private static bool Near(Quaternion a, Quaternion b) => Mathf.Abs(Quaternion.Dot(a, b)) > 1f - 1e-7f;
    }
}
