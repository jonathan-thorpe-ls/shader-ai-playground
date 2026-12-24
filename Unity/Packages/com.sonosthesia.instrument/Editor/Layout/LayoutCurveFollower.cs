using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// Makes the layouts whose curves come from elsewhere (<see cref="LayoutCurveSource"/>) follow
    /// them: looks at each in every Editor update, which costs a comparison of a few points, and
    /// makes again those whose curves moved. It looks rather than waits to be told, so an undo, a
    /// move of either object and a spline changed by any tool are all followed.
    /// <para>
    /// What it does is not an undo step of its own: undoing the change of the spline brings the
    /// layout back with it. One recorded after that change would have to be undone first, and would
    /// at once be made again.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    [NoAutoStaticsCleanup]
    public static class LayoutCurveFollower
    {
        private static readonly FollowingFactory Factory = new();

        static LayoutCurveFollower() => EditorApplication.update += Follow;

        /// <summary>Looks at every layout now: what the next Editor update does. Returns how many were made again.</summary>
        public static int FollowNow()
        {
            int followed = 0;
            for (int i = LayoutCurveSource.Enabled.Count - 1; i >= 0; i--)
            {
                LayoutCurveSource source = LayoutCurveSource.Enabled[i];
                if (source == null || source.IsFollowed) continue;
                if (EditorApplication.isPlaying) source.Follow(RuntimeElementFactory.Instance);
                else
                {
                    source.Follow(Factory);
                    EditorUtility.SetDirty(source.Layout);
                    Factory.Finish(source.Layout);
                }
                followed++;
            }
            return followed;
        }

        private static void Follow()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying) return;
            FollowNow();
        }

        /// <summary>Changes the objects without recording them for undo, and marks them as changed; one made or removed is recorded as ever.</summary>
        private sealed class FollowingFactory : IElementFactory
        {
            private readonly HashSet<Object> _changed = new();

            public GameObject Instantiate(GameObject prefab, Transform parent) => LayoutEditorHooks.Factory.Instantiate(prefab, parent);
            public void Created(GameObject made) => LayoutEditorHooks.Factory.Created(made);
            public T AddComponent<T>(GameObject target) where T : Component => LayoutEditorHooks.Factory.AddComponent<T>(target);
            public void Record(Object target) => _changed.Add(target);
            public void Destroy(GameObject target) => LayoutEditorHooks.Factory.Destroy(target);

            public void Finish(PitchedLayout layout)
            {
                _changed.Add(layout);
                foreach (Object changed in _changed)
                {
                    if (changed == null) continue;
                    EditorUtility.SetDirty(changed);
                    if (PrefabUtility.IsPartOfPrefabInstance(changed)) PrefabUtility.RecordPrefabInstancePropertyModifications(changed);
                }
                _changed.Clear();
            }
        }
    }
}
