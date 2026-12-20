using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Orders components as the Hierarchy window lists them: by scene (its path), then depth-first by sibling
    /// index. <see cref="ContactSurface"/> lays out its sets and probes in this order (Reactive
    /// Geometry Phase 9), so a set's group index, which the touches carry, is its place in the
    /// hierarchy rather than the order in which the objects happened to be enabled, which a loaded
    /// scene does not fix. Allocates nothing within a scene.
    /// </summary>
    [NoAutoStaticsCleanup]
    internal static class HierarchyOrder
    {
        public static readonly Comparison<Component> Compare = CompareComponents;

        private static int CompareComponents(Component a, Component b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;
            return CompareTransforms(a.transform, b.transform);
        }

        public static int CompareTransforms(Transform a, Transform b)
        {
            if (a == b) return 0;
            if (a.gameObject.scene != b.gameObject.scene)
                return string.CompareOrdinal(a.gameObject.scene.path, b.gameObject.scene.path);
            int depthA = Depth(a), depthB = Depth(b);
            Transform x = a, y = b;
            // An ancestor comes before what is below it.
            while (depthA > depthB) { x = x.parent; depthA--; }
            while (depthB > depthA) { y = y.parent; depthB--; }
            if (x == y) return Depth(a) < Depth(b) ? -1 : 1;
            while (x.parent != y.parent)
            {
                x = x.parent;
                y = y.parent;
            }
            return x.GetSiblingIndex().CompareTo(y.GetSiblingIndex());
        }

        private static int Depth(Transform t)
        {
            int depth = 0;
            for (Transform p = t.parent; p != null; p = p.parent) depth++;
            return depth;
        }
    }
}
