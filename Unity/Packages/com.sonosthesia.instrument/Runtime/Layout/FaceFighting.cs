using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// The last pass of the solver (Phase 3 §5.4): no two objects show faces that lie in one
    /// plane, which flicker as the view moves. Two faces fight when they face the same way, overlap
    /// and are nowhere further apart than an inset; each object that fights is made smaller by a
    /// whole number of insets on every side, about its centre, so that nothing moves. The number,
    /// its layer, is the lowest that leaves it clear of the objects before it, in the order of
    /// their identifiers: the same layout always gets the same layers.
    /// </summary>
    public static class FaceFighting
    {
        /// <summary>
        /// One layer, in metres on every side. A hundredth of a millimetre was enough in
        /// the images of spike S2, at every distance and near plane tried; this leaves room for a
        /// coarser depth buffer.
        /// </summary>
        public const float Inset = 0.00025f;
        /// <summary>The most an object is made smaller on a side, as a part of its thinnest side.</summary>
        public const float Most = 0.1f;
        /// <summary>The pairs of objects that meet which are looked at; a layout with more has objects piled on each other.</summary>
        public const int MaximumPairs = 20000;

        /// <summary>Faces closer than this part of an inset over all that they share fight.</summary>
        private const float Clear = 0.9f;
        private const float LeastArea = 1e-7f;
        private const int MaximumLayers = 32;

        /// <summary>An object as a box: a cylinder's is around it, which may inset one needlessly and never misses one.</summary>
        private struct Box
        {
            public Vector3 Centre, X, Y, Z, Half, Reach;
            /// <summary>A sphere or a capsule: it has no flat face.</summary>
            public bool Round;
            public int Layers;

            public readonly Vector3 Axis(int i) => i == 0 ? X : i == 1 ? Y : Z;
        }

        /// <summary>Two faces of a pair that share an area: how far the second lies beyond the first, at the least and the most over it.</summary>
        private readonly struct Shared
        {
            public readonly int A, B;
            public readonly float Low, High;

            public Shared(int a, int b, float low, float high)
            {
                A = a;
                B = b;
                Low = low;
                High = high;
            }

            /// <summary>Whether they fight when the two objects are at these layers.</summary>
            public bool Fights(int layerA, int layerB)
            {
                float by = (layerB - layerA) * Inset;
                return Mathf.Max(Mathf.Abs(Low - by), Mathf.Abs(High - by)) < Clear * Inset;
            }
        }

        /// <summary>Gives each slot its inset; what cannot be told apart is a problem that names it.</summary>
        internal static void Settle(LayoutDefinition d, List<LayoutSlot> slots, List<string> problems)
        {
            Box[] boxes = Boxes(d, slots);
            List<(int a, int b)> pairs = Meeting(boxes, 0f, out bool all);
            if (!all) problems?.Add($"More than {MaximumPairs} pairs of objects meet: only that many were kept from flickering where they share a plane.");
            List<Shared> shared = new();
            foreach ((int a, int b) in pairs) CollectShared(boxes, a, b, shared);
            if (shared.Count == 0) return;

            int count = slots.Count;
            int[] order = new int[count], place = new int[count], layers = new int[count];
            for (int i = 0; i < count; i++) order[i] = i;
            Array.Sort(order, (a, b) => slots[a].Id.CompareTo(slots[b].Id));
            for (int i = 0; i < count; i++) place[order[i]] = i;
            // Each pair is settled by the later of its two objects.
            List<Shared>[] of = new List<Shared>[count];
            foreach (Shared s in shared) (of[place[s.A] > place[s.B] ? s.A : s.B] ??= new List<Shared>()).Add(s);

            HashSet<(int, int)> left = new();
            foreach (int i in order)
            {
                if (of[i] == null) continue;
                int best = 0, fewest = int.MaxValue;
                for (int layer = 0; layer <= boxes[i].Layers && fewest > 0; layer++)
                {
                    int fighting = 0;
                    foreach (Shared s in of[i])
                        if (s.Fights(s.A == i ? layer : layers[s.A], s.B == i ? layer : layers[s.B])) fighting++;
                    if (fighting >= fewest) continue;
                    fewest = fighting;
                    best = layer;
                }
                layers[i] = best;
                if (fewest > 0)
                    foreach (Shared s in of[i])
                        if (s.Fights(layers[s.A], layers[s.B])) left.Add((Math.Min(slots[s.A].Id, slots[s.B].Id), Math.Max(slots[s.A].Id, slots[s.B].Id)));
            }
            for (int i = 0; i < count; i++)
            {
                if (layers[i] == 0) continue;
                LayoutSlot slot = slots[i];
                slot.Inset = layers[i] * Inset;
                slots[i] = slot;
            }
            if (left.Count == 0 || problems == null) return;
            List<(int, int)> named = new(left);
            named.Sort();
            string names = string.Join(", ", named.GetRange(0, Math.Min(3, named.Count)).ConvertAll(p => $"{p.Item1} and {p.Item2}"));
            problems.Add($"{named.Count} pair{(named.Count == 1 ? "" : "s")} of objects share a plane and may flicker: slots {names}{(named.Count > 3 ? ", …" : "")}. They are too thin or too many in one place to be told apart; space them, or raise one.");
        }

        /// <summary>
        /// The pairs of objects that overlap and both play: one finger would play two notes. The
        /// rows of a keyboard overlap by design and are not counted.
        /// </summary>
        public static int CountOverlaps(LayoutDefinition d, IReadOnlyList<LayoutSlot> slots)
        {
            Box[] boxes = Boxes(d, slots);
            int count = 0;
            foreach ((int a, int b) in Meeting(boxes, 0.0001f, out _))
            {
                if (!slots[a].WritesChannel || !slots[b].WritesChannel) continue;
                if (d.arrangement == ArrangementKind.Keyboard && slots[a].Class != slots[b].Class) continue;
                count++;
            }
            return count;
        }

        private static Box[] Boxes(LayoutDefinition d, IReadOnlyList<LayoutSlot> slots)
        {
            Box[] boxes = new Box[slots.Count];
            for (int i = 0; i < boxes.Length; i++)
            {
                LayoutSlot slot = slots[i];
                ElementTemplate template = d.Template(slot.Template);
                Vector3 half = new(Mathf.Abs(slot.Size.x) * 0.5f, Mathf.Abs(slot.Size.y) * 0.5f, Mathf.Abs(slot.Size.z) * 0.5f);
                Vector3 x = slot.Rotation * Vector3.right, y = slot.Rotation * Vector3.up, z = slot.Rotation * Vector3.forward;
                boxes[i] = new Box
                {
                    Centre = slot.Position, X = x, Y = y, Z = z, Half = half,
                    Reach = new Vector3(
                        Mathf.Abs(x.x) * half.x + Mathf.Abs(y.x) * half.y + Mathf.Abs(z.x) * half.z,
                        Mathf.Abs(x.y) * half.x + Mathf.Abs(y.y) * half.y + Mathf.Abs(z.y) * half.z,
                        Mathf.Abs(x.z) * half.x + Mathf.Abs(y.z) * half.y + Mathf.Abs(z.z) * half.z),
                    Round = template != null && !template.IsPrefab && template.shape is TemplateShape.Sphere or TemplateShape.Capsule,
                    Layers = Mathf.Min(MaximumLayers, Mathf.FloorToInt(2f * Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * Most / Inset + 1e-3f)),
                };
            }
            return boxes;
        }

        /// <summary>The pairs whose boxes overlap by more than a depth, by a sweep along x and the separating axes; false in <paramref name="all"/> if there were too many.</summary>
        private static List<(int a, int b)> Meeting(Box[] boxes, float depth, out bool all)
        {
            all = true;
            List<(int, int)> pairs = new();
            int[] order = new int[boxes.Length];
            float[] from = new float[boxes.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
                from[i] = boxes[i].Centre.x - boxes[i].Reach.x;
            }
            Array.Sort(from, order);
            for (int i = 0; i < order.Length; i++)
            {
                ref Box a = ref boxes[order[i]];
                float end = a.Centre.x + a.Reach.x;
                for (int j = i + 1; j < order.Length && from[j] <= end; j++)
                {
                    ref Box b = ref boxes[order[j]];
                    if (Mathf.Abs(a.Centre.y - b.Centre.y) > a.Reach.y + b.Reach.y || Mathf.Abs(a.Centre.z - b.Centre.z) > a.Reach.z + b.Reach.z) continue;
                    if (!Overlap(a, b, depth)) continue;
                    if (pairs.Count == MaximumPairs)
                    {
                        all = false;
                        return pairs;
                    }
                    pairs.Add((order[i], order[j]));
                }
            }
            return pairs;
        }

        private static bool Overlap(in Box a, in Box b, float depth)
        {
            Vector3 between = b.Centre - a.Centre;
            for (int i = 0; i < 3; i++)
                if (Apart(a, b, between, a.Axis(i), depth) || Apart(a, b, between, b.Axis(i), depth)) return false;
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            {
                Vector3 across = Vector3.Cross(a.Axis(i), b.Axis(j));
                float length = across.magnitude;
                if (length > 1e-3f && Apart(a, b, between, across / length, depth)) return false;
            }
            return true;
        }

        private static bool Apart(in Box a, in Box b, Vector3 between, Vector3 axis, float depth) =>
            Mathf.Abs(Vector3.Dot(between, axis)) > Along(a, axis) + Along(b, axis) - depth + 1e-6f;

        private static float Along(in Box box, Vector3 axis) =>
            Mathf.Abs(Vector3.Dot(box.X, axis)) * box.Half.x + Mathf.Abs(Vector3.Dot(box.Y, axis)) * box.Half.y + Mathf.Abs(Vector3.Dot(box.Z, axis)) * box.Half.z;

        /// <summary>The faces of two boxes that face the same way, share an area and lie so near that a layer may bring them together or apart.</summary>
        private static void CollectShared(Box[] boxes, int first, int second, List<Shared> shared)
        {
            ref Box a = ref boxes[first];
            ref Box b = ref boxes[second];
            // A round object lies in a plane with another only when it is in its very place.
            if ((a.Round || b.Round) && (a.Centre - b.Centre).sqrMagnitude > 1e-8f) return;
            float reach = (Mathf.Max(a.Layers, b.Layers) + 1) * Inset;
            Span<Vector3> polygon = stackalloc Vector3[12];
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            {
                float same = Vector3.Dot(a.Axis(i), b.Axis(j));
                if (Mathf.Abs(same) < 0.999f) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 normalA = a.Axis(i) * side, normalB = b.Axis(j) * (same > 0f ? side : -side);
                    Vector3 faceA = a.Centre + normalA * a.Half[i], faceB = b.Centre + normalB * b.Half[j];
                    int corners = Clip(a, i, faceA, b, j, faceB, polygon);
                    if (corners < 3 || Area(polygon.Slice(0, corners)) < LeastArea) continue;
                    float low = float.MaxValue, high = float.MinValue;
                    for (int c = 0; c < corners; c++)
                    {
                        float beyond = Vector3.Dot(faceB - polygon[c], normalB);
                        low = Mathf.Min(low, beyond);
                        high = Mathf.Max(high, beyond);
                    }
                    if (high - low < 2f * Clear * Inset && low <= reach && high >= -reach) shared.Add(new Shared(first, second, low, high));
                }
            }
        }

        /// <summary>The part of a face of one box that lies within a face of another, seen along the second's normal; its corners.</summary>
        private static int Clip(in Box a, int axisA, Vector3 faceA, in Box b, int axisB, Vector3 faceB, Span<Vector3> polygon)
        {
            int u = (axisA + 1) % 3, v = (axisA + 2) % 3;
            Vector3 alongU = a.Axis(u) * a.Half[u], alongV = a.Axis(v) * a.Half[v];
            polygon[0] = faceA + alongU + alongV;
            polygon[1] = faceA - alongU + alongV;
            polygon[2] = faceA - alongU - alongV;
            polygon[3] = faceA + alongU - alongV;
            int count = 4;
            Span<Vector3> cut = stackalloc Vector3[12];
            for (int k = 1; k <= 2; k++)
            {
                int axis = (axisB + k) % 3;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 outwards = b.Axis(axis) * side;
                    float edge = Vector3.Dot(faceB, outwards) + b.Half[axis];
                    int kept = 0;
                    for (int c = 0; c < count; c++)
                    {
                        Vector3 here = polygon[c], next = polygon[(c + 1) % count];
                        float outHere = Vector3.Dot(here, outwards) - edge, outNext = Vector3.Dot(next, outwards) - edge;
                        if (outHere <= 0f) cut[kept++] = here;
                        if (outHere <= 0f != outNext <= 0f) cut[kept++] = Vector3.Lerp(here, next, outHere / (outHere - outNext));
                    }
                    cut.Slice(0, kept).CopyTo(polygon);
                    count = kept;
                    if (count < 3) return 0;
                }
            }
            return count;
        }

        private static float Area(ReadOnlySpan<Vector3> polygon)
        {
            Vector3 twice = Vector3.zero;
            for (int i = 1; i + 1 < polygon.Length; i++) twice += Vector3.Cross(polygon[i] - polygon[0], polygon[i + 1] - polygon[0]);
            return twice.magnitude * 0.5f;
        }
    }
}
