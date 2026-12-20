using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// How a layout makes, changes and removes its objects (plan §5.8): in a player by plain
    /// calls; in the Editor through an implementation of the Editor assembly that keeps a prefab
    /// linked and records every step for undo (rule 4). The layout's logic is the same for both.
    /// </summary>
    public interface IElementFactory
    {
        /// <summary>An instance of a prefab under a parent.</summary>
        GameObject Instantiate(GameObject prefab, Transform parent);

        /// <summary>Told of an object the layout made itself (a primitive).</summary>
        void Created(GameObject made);

        T AddComponent<T>(GameObject target) where T : Component;

        /// <summary>Called before the layout changes an object or component.</summary>
        void Record(Object target);

        void Destroy(GameObject target);
    }

    /// <summary>The factory of a player, and of the Editor when no other is given: no undo.</summary>
    [NoAutoStaticsCleanup]
    public sealed class RuntimeElementFactory : IElementFactory
    {
        public static readonly RuntimeElementFactory Instance = new();

        public GameObject Instantiate(GameObject prefab, Transform parent) => Object.Instantiate(prefab, parent, false);

        public void Created(GameObject made) { }

        public T AddComponent<T>(GameObject target) where T : Component => target.AddComponent<T>();

        public void Record(Object target) { }

        public void Destroy(GameObject target)
        {
            if (target == null) return;
            if (Application.isPlaying)
            {
                // Out of the layout at once, gone at the end of the frame.
                target.SetActive(false);
                target.transform.SetParent(null, false);
                Object.Destroy(target);
            }
            else Object.DestroyImmediate(target);
        }
    }
}
