using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// A face of an object that can be dragged to size it (Phase 3): its place and direction in
    /// the layout's frame. The Editor draws each as a handle; a VR tool could draw the same list
    /// as things to grab.
    /// </summary>
    public readonly struct SizePoint
    {
        /// <summary>The axis of the element: 0 its width, 1 its height, 2 its length.</summary>
        public readonly int Axis;
        /// <summary>1 or −1: the face on the axis' side, or the one across.</summary>
        public readonly int Side;
        public readonly Vector3 Position;
        public readonly Vector3 Direction;

        public SizePoint(int axis, int side, Vector3 position, Vector3 direction)
        {
            Axis = axis;
            Side = side;
            Position = position;
            Direction = direction;
        }
    }

    /// <summary>
    /// The size and shape of the objects, changed by one of them (Phase 3): which faces of a slot
    /// can be dragged, what a face dragged writes in the definition, and a shape chosen, for every
    /// object of a template or for one slot only. Pure: a definition and a slot as last solved.
    /// </summary>
    public static class ElementSizes
    {
        /// <summary>The least side of an object, in metres.</summary>
        public const float Least = 0.001f;

        private static TemplateShape? ShapeOf(LayoutDefinition d, in LayoutSlot slot)
        {
            ElementTemplate template = d.Template(slot.Template);
            return template == null || template.IsPrefab ? null : template.shape;
        }

        /// <summary>
        /// Whether a change of a slot's size is written in its own override: asked for, or because
        /// it has one, which hides the template's, or a template of its own, which gives it its
        /// shape and not its size.
        /// </summary>
        private static bool WritesOverride(in LayoutSlot slot, bool thisOnly) => thisOnly || (slot.Overridden & (OverrideParts.Size | OverrideParts.Template)) != 0;

        /// <summary>
        /// The slot whose object shows the handles when none was chosen: the middle one of those
        /// that play, in rising pitch, or the next that no point of the arrangement lies on (the
        /// bend of an arc is at its middle), so that the two sets of handles are apart; -1 for none.
        /// </summary>
        public static int Middle(LayoutDefinition d, IReadOnlyList<LayoutSlot> slots)
        {
            List<int> order = new();
            for (int i = 0; i < slots.Count; i++)
                if (slots[i].WritesChannel) order.Add(i);
            if (order.Count == 0) return -1;
            order.Sort((a, b) => slots[a].Pitch != slots[b].Pitch ? slots[a].Pitch.CompareTo(slots[b].Pitch) : slots[a].Id.CompareTo(slots[b].Id));
            List<ControlPoint> points = new();
            Arrangements.ControlPoints(d, points);
            int middle = (order.Count - 1) / 2;
            // Each piece placed by hand has a point of its own.
            if (d.arrangement == ArrangementKind.Free) return order[middle];
            for (int i = middle; i < order.Count; i++)
            {
                LayoutSlot slot = slots[order[i]];
                float near = Mathf.Max(0.01f, Mathf.Min(slot.Size.x, Mathf.Min(slot.Size.y, slot.Size.z)) * 0.5f);
                if (!points.Exists(p => (p.Position - slot.Position).magnitude < near)) return order[i];
            }
            return order[middle];
        }

        /// <summary>An upper key of a keyboard keeps its far end where it is: its length is counted from there and not from its centre.</summary>
        private static bool KeepsItsFarEnd(LayoutDefinition d, in LayoutSlot slot, int axis, bool thisOnly) =>
            d.arrangement == ArrangementKind.Keyboard && slot.Class == 1 && axis == 2 && !slot.Pinned && !WritesOverride(slot, thisOnly) && !IsByPitch(d, axis);

        private static bool IsByPitch(LayoutDefinition d, int axis) => d.sizeByPitch.mode != SizeMode.None && (int)d.sizeByPitch.axis == axis && !IsByCurves(d, axis);

        /// <summary>Whether two curves decide the length along an axis: it has no handle, and no size by pitch.</summary>
        public static bool IsByCurves(LayoutDefinition d, int axis) => d.arrangement == ArrangementKind.TwoCurves && (int)d.twoCurves.longAxis == axis;

        private static bool Fills(LayoutDefinition d, in LayoutSlot slot, int axis) =>
            d.arrangement == ArrangementKind.TwoCurves && d.twoCurves.width == SpanWidth.Fill && slot.Room > 0f && axis == Arrangements.WidthAxis(d.twoCurves.longAxis) && !IsByPitch(d, axis);

        /// <summary>The faces of a slot's object that can be dragged, in the layout's frame.</summary>
        public static void Points(LayoutDefinition d, in LayoutSlot slot, bool thisOnly, List<SizePoint> points)
        {
            points.Clear();
            for (int axis = 0; axis < 3; axis++)
            for (int side = 1; side >= -1; side -= 2)
            {
                if (IsByCurves(d, axis) && !slot.Pinned) continue;
                if (side == 1 && KeepsItsFarEnd(d, slot, axis, thisOnly)) continue;
                Vector3 direction = Vector3.zero;
                direction[axis] = side;
                direction = slot.Rotation * direction;
                points.Add(new SizePoint(axis, side, slot.Position + direction * (slot.Size[axis] * 0.5f), direction));
            }
        }

        /// <summary>
        /// Applies a face dragged to a position (in the layout's frame): the size changes on both
        /// sides, because the arrangement decides the centre. The slot is the one of the press, for
        /// the whole drag: a size may move the object, and a size counted from where it moved to
        /// would run away. False when the length cannot be given. <paramref name="limit"/> says why
        /// the face stopped, or is null.
        /// </summary>
        public static bool Apply(LayoutDefinition d, in LayoutSlot slot, int axis, int side, Vector3 position, bool thisOnly, out string limit)
        {
            Vector3 direction = Vector3.zero;
            direction[axis] = side;
            direction = slot.Rotation * direction;
            float fromCentre = Vector3.Dot(position - slot.Position, direction);
            float length = KeepsItsFarEnd(d, slot, axis, thisOnly) ? slot.Size[axis] * 0.5f + fromCentre : 2f * fromCentre;
            return SetLength(d, slot, axis, length, thisOnly, out limit);
        }

        /// <summary>
        /// Gives a slot's object a length along one of its axes, by what decides that length: the
        /// slot's override, the length of the lowest pitch, the keyboard's keys, the gap two curves
        /// are filled with, or its template.
        /// A sphere takes it on its three axes and a capsule on both sides of its width, since
        /// their colliders follow no other size.
        /// </summary>
        public static bool SetLength(LayoutDefinition d, in LayoutSlot slot, int axis, float length, bool thisOnly, out string limit)
        {
            limit = null;
            if (length < Least)
            {
                length = Least;
                limit = "at the least";
            }
            TemplateShape? shape = ShapeOf(d, slot);
            bool every = shape == TemplateShape.Sphere, width = shape == TemplateShape.Capsule && axis != 1;
            if (shape == TemplateShape.Capsule)
            {
                float other = axis == 1 ? Mathf.Max(slot.Size.x, slot.Size.z) : slot.Size.y;
                if (axis == 1 ? length < other : length > other)
                {
                    length = other;
                    limit = "a capsule is no shorter than it is wide";
                }
            }
            bool own = WritesOverride(slot, thisOnly);
            bool Takes(int a) => a == axis || every || width && a != 1;
            if (!own)
                for (int a = 0; a < 3; a++)
                {
                    if (!Takes(a) || !IsByPitch(d, a)) continue;
                    if (slot.LengthFactor < 1e-4f)
                    {
                        limit = "the curve gives this pitch no length";
                        return false;
                    }
                    float least = Mathf.Min(d.sizeByPitch.least, d.sizeByPitch.greatest), greatest = Mathf.Max(d.sizeByPitch.least, d.sizeByPitch.greatest);
                    if (length <= least || length >= greatest) limit = length <= least ? "at its least" : "at its greatest";
                    length = Mathf.Clamp(length, least, greatest);
                }

            Vector3 size = slot.Size;
            for (int a = 0; a < 3; a++)
                if (Takes(a)) size[a] = length;
            if (own)
            {
                SlotOverride entry = d.OverrideOrNew(slot.Id);
                entry.parts |= OverrideParts.Size;
                entry.size = size;
                return true;
            }
            ElementTemplate template = d.Template(slot.Template);
            for (int a = 0; a < 3; a++)
            {
                if (!Takes(a)) continue;
                if (IsByPitch(d, a)) d.sizeByPitch.lengthAtLowest = Mathf.Max(Least, length / slot.LengthFactor);
                else if (Fills(d, slot, a))
                {
                    float gap = 1f - length / slot.Room;
                    if (gap <= 0f || gap >= Arrangements.MostGap) limit = gap <= 0f ? "no gap is left" : "at the greatest gap";
                    d.twoCurves.fillGap = Mathf.Clamp(gap, 0f, Arrangements.MostGap);
                }
                else if (d.arrangement == ArrangementKind.Keyboard)
                {
                    KeyboardParameters k = d.keyboard;
                    if (slot.Class == 0 || a == 1) k.keySize[a] = length;
                    else if (a == 0) k.upperScale.x = length / Mathf.Max(Least, k.keySize.x);
                    else k.upperScale.y = length / Mathf.Max(Least, k.keySize.z);
                }
                else if (template != null) template.size[a] = length;
            }
            return true;
        }

        /// <summary>A side of a slot's object as it is shown while it is dragged: "width 24 mm".</summary>
        public static string Describe(LayoutDefinition d, in LayoutSlot slot, int axis)
        {
            TemplateShape? shape = ShapeOf(d, slot);
            string name = shape == TemplateShape.Sphere || shape == TemplateShape.Capsule && axis != 1 ? "diameter" :
                shape == TemplateShape.Capsule ? "length" : axis == 0 ? "width" : axis == 1 ? "height" : "length";
            return $"{name} {Arrangements.Millimetres(slot.Size[axis])}";
        }

        /// <summary>
        /// Gives a slot's object another shape: its template's, for every object of it, or for this
        /// one only a template of its own, copied from the one it had. False for a prefab, which
        /// has the shape it has, and when nothing changed.
        /// </summary>
        public static bool SetShape(LayoutDefinition d, in LayoutSlot slot, TemplateShape shape, bool thisOnly)
        {
            ElementTemplate template = d.Template(slot.Template);
            if (template == null || template.IsPrefab || template.shape == shape) return false;
            if (thisOnly && !IsItsOwn(d, slot))
            {
                ElementTemplate copy = template.Clone();
                string name = $"{template.name} {slot.Id}";
                copy.name = name;
                for (int n = 2; d.Template(copy.name) != null; n++) copy.name = $"{name} ({n})";
                d.templates.Add(copy);
                SlotOverride entry = d.OverrideOrNew(slot.Id);
                entry.parts |= OverrideParts.Template;
                entry.template = copy.name;
                // The slot keeps the size it had, which its first template gave it.
                Vector3 size = Followable(shape, slot.Size);
                if (size != slot.Size)
                {
                    entry.parts |= OverrideParts.Size;
                    entry.size = size;
                }
                template = copy;
            }
            template.shape = shape;
            template.size = Followable(shape, template.size);
            SlotOverride sized = d.Override(slot.Id);
            if (sized != null && sized.Has(OverrideParts.Size)) sized.size = Followable(shape, sized.size);
            return true;
        }

        /// <summary>Whether a slot's template is used by that slot and nothing else.</summary>
        private static bool IsItsOwn(LayoutDefinition d, in LayoutSlot slot)
        {
            if ((slot.Overridden & OverrideParts.Template) == 0 || slot.Template == d.defaultTemplate) return false;
            foreach (ClassTemplate entry in d.classTemplates)
                if (entry != null && entry.template == slot.Template) return false;
            foreach (FreeSlot free in d.free.slots)
                if (free != null && free.template == slot.Template) return false;
            foreach (SlotOverride entry in d.overrides)
                if (entry != null && entry.id != slot.Id && entry.Has(OverrideParts.Template) && entry.template == slot.Template) return false;
            return true;
        }

        /// <summary>A size whose collider is the shape that is drawn: a sphere as wide on every side, a capsule round and no shorter than wide.</summary>
        public static Vector3 Followable(TemplateShape shape, Vector3 size) => shape switch
        {
            TemplateShape.Sphere => Vector3.one * size.x,
            TemplateShape.Capsule => new Vector3(size.x, Mathf.Max(size.x, size.y), size.x),
            _ => size,
        };

        /// <summary>
        /// A problem for each template whose objects are touched away from what is drawn: Unity
        /// scales a sphere's collider by its largest side, and a capsule's by the larger of its two.
        /// </summary>
        internal static void CheckShapes(LayoutDefinition d, List<LayoutSlot> slots, List<string> problems)
        {
            if (problems == null) return;
            foreach (ElementTemplate template in d.templates)
            {
                if (template == null || template.IsPrefab || template.shape is not (TemplateShape.Sphere or TemplateShape.Capsule)) continue;
                foreach (LayoutSlot slot in slots)
                {
                    if (slot.Template != template.name || (Followable(template.shape, slot.Size) - slot.Size).magnitude < 1e-5f) continue;
                    string size = $"{Arrangements.Millimetres(slot.Size.x)} × {Arrangements.Millimetres(slot.Size.y)} × {Arrangements.Millimetres(slot.Size.z)}";
                    problems.Add(template.shape == TemplateShape.Sphere && d.arrangement == ArrangementKind.TwoCurves
                        ? $"The sphere of slot {slot.Id} ('{template.name}') is {size}: two curves stretch it, and it is touched as a ball of its largest side, away from what is drawn. Give the objects another shape."
                        : template.shape == TemplateShape.Sphere
                        ? $"The sphere of slot {slot.Id} ('{template.name}') is {size}: it is touched as a ball of its largest side, away from what is drawn. Give it three equal sides, with no size by pitch."
                        : $"The capsule of slot {slot.Id} ('{template.name}') is {size}: it is touched as one of its larger width, away from what is drawn. Give it equal width and depth, no more than its height.");
                    break;
                }
            }
        }
    }
}
