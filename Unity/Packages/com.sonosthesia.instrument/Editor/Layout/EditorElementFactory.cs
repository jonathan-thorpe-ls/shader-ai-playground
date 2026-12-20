using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// The layout's factory in the Editor (plan §5.8, rule 4): a prefab is instantiated with its
    /// link kept, and every object made, changed or removed is recorded for undo, in the current
    /// undo group. It holds no layout logic.
    /// </summary>
    public sealed class EditorElementFactory : IElementFactory
    {
        public const string UndoName = "Pitched Layout";

        public GameObject Instantiate(GameObject prefab, Transform parent)
        {
            GameObject made = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Undo.RegisterCreatedObjectUndo(made, UndoName);
            return made;
        }

        public void Created(GameObject made) => Undo.RegisterCreatedObjectUndo(made, UndoName);

        public T AddComponent<T>(GameObject target) where T : Component => Undo.AddComponent<T>(target);

        public void Record(Object target) => Undo.RecordObject(target, UndoName);

        /// <summary>
        /// Removes an object, or, for one that belongs to the prefab of a prefab instance (which
        /// cannot be removed from the instance), deactivates it: the layout turns it on again
        /// when its slot comes back.
        /// </summary>
        public void Destroy(GameObject target)
        {
            if (target == null) return;
            if (PrefabUtility.IsPartOfPrefabInstance(target) && !PrefabUtility.IsAddedGameObjectOverride(target))
            {
                if (!target.activeSelf) return;
                Undo.RecordObject(target, UndoName);
                target.SetActive(false);
                return;
            }
            Undo.DestroyObjectImmediate(target);
        }
    }

    /// <summary>
    /// Gives the runtime its Editor factory, and makes a layout again when its definition changed
    /// outside the Inspector's own calls (a field bound in the Inspector, a paste, a reset),
    /// folded into the undo group of that change, so that it is one undo step (plan §5.13).
    /// </summary>
    [InitializeOnLoad]
    public static class LayoutEditorHooks
    {
        public static readonly EditorElementFactory Factory = new();

        static LayoutEditorHooks()
        {
            PitchedLayout.EditorFactory = Factory;
            PitchedLayout.EditorRebuildRequest = Request;
        }

        private static void Request(PitchedLayout layout)
        {
            int group = Undo.GetCurrentGroup();
            EditorApplication.delayCall += () => RebuildNow(layout, group);
        }

        /// <summary>Makes a layout again if its definition changed since it was last made, in an undo group.</summary>
        public static void RebuildNow(PitchedLayout layout, int group = -1)
        {
            if (layout == null || !layout.NeedsRebuild) return;
            if (PrefabUtility.IsPartOfPrefabAsset(layout)) return;
            if (EditorApplication.isPlaying)
            {
                // Changed in the Inspector while the scene plays: made again as a player would, with no undo.
                layout.Rebuild(RuntimeElementFactory.Instance);
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (group < 0) group = Undo.GetCurrentGroup();
            layout.Rebuild(Factory);
            Undo.CollapseUndoOperations(group);
        }

        /// <summary>
        /// Records the layout, lets a change be made to its definition, and makes it again: one
        /// undo step. A handle being dragged passes <paramref name="newGroup"/> false, so that
        /// the whole drag is one step (the Editor starts a group at the press).
        /// </summary>
        public static void Change(PitchedLayout layout, string what, System.Action<LayoutDefinition> change, bool newGroup = true)
        {
            if (layout == null) return;
            if (newGroup) Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(what);
            Undo.RecordObject(layout, what);
            change(layout.Definition);
            EditorUtility.SetDirty(layout);
            layout.Rebuild(EditorApplication.isPlaying ? RuntimeElementFactory.Instance : Factory);
            Undo.CollapseUndoOperations(group);
        }

        /// <summary>Pins a slot at a pose in the layout's frame (a move handle on an element).</summary>
        public static void SetPose(PitchedLayout layout, int id, Vector3 localPosition, Quaternion localRotation, bool newGroup = true) =>
            Change(layout, "Pin Pitched Element", d =>
            {
                SlotOverride entry = d.OverrideOrNew(id);
                entry.parts |= OverrideParts.Pose;
                entry.position = localPosition;
                entry.rotation = localRotation;
            }, newGroup);

        /// <summary>Clears the overrides of some slots, or of all.</summary>
        public static void ClearOverrides(PitchedLayout layout, System.Collections.Generic.IEnumerable<int> ids = null) =>
            Change(layout, "Clear Overrides", _ => layout.ClearOverrides(ids));

        /// <summary>Adds to the layout's hub the channels it writes and the hub lacks, of the pitched schemas: one undo step.</summary>
        public static bool AddMissingChannels(PitchedLayout layout)
        {
            Sonosthesia.Channels.ControlChannelHub hub = layout != null ? layout.FindHub() : null;
            var rows = layout != null ? layout.WithMissingChannels(hub) : null;
            if (rows == null) return false;
            Undo.RecordObject(hub, "Add Layout Channels");
            hub.SetDeclarations(rows);
            EditorUtility.SetDirty(hub);
            return true;
        }

        /// <summary>
        /// Detach (plan §5.10): the objects stay as they are, with their pitch, source and
        /// profile, and the layout no longer manages them: its component and the elements'
        /// are removed, one undo step. Colours shown by the layout are not kept.
        /// </summary>
        public static int Detach(PitchedLayout layout)
        {
            if (layout == null) return 0;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Detach Pitched Layout");
            System.Collections.Generic.List<PitchedElement> elements = new();
            layout.GetElements(elements);
            foreach (PitchedElement element in elements) Undo.DestroyObjectImmediate(element);
            Undo.DestroyObjectImmediate(layout);
            Undo.CollapseUndoOperations(group);
            return elements.Count;
        }
    }
}
