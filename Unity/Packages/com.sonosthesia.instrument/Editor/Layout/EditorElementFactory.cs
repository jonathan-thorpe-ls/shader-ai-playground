using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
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
        /// when its slot comes back. An element that is itself an instance of a prefab (made from a
        /// prefab template) is removed as any other.
        /// </summary>
        public void Destroy(GameObject target)
        {
            if (target == null) return;
            if (PrefabUtility.IsPartOfPrefabInstance(target) && !PrefabUtility.IsOutermostPrefabInstanceRoot(target) && !PrefabUtility.IsAddedGameObjectOverride(target))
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
    /// outside the calls below (a field bound in the Inspector, a paste, a reset), in the next
    /// Editor update. In Edit Mode it is folded into the undo group of that change, so that it is
    /// one undo step; in Play Mode it is made as a player would, with no undo. The requests of a
    /// layout between two updates are one rebuild.
    /// </summary>
    [NoAutoStaticsCleanup]
    [InitializeOnLoad]
    public static class LayoutEditorHooks
    {
        public static readonly EditorElementFactory Factory = new();

        static LayoutEditorHooks()
        {
            PitchedLayout.EditorFactory = Factory;
            PitchedLayout.EditorRebuildRequest = Request;
        }

        /// <summary>The layouts that wait for the next Editor update: the undo group of their last change, and whether they are made again even if nothing of theirs changed.</summary>
        private static readonly Dictionary<PitchedLayout, (int group, bool force)> Pending = new();

        private static void Request(PitchedLayout layout) => Request(layout, false);

        /// <summary>Asks for a layout to be made again in the next Editor update; with <paramref name="force"/> also when its definition did not change (its library did).</summary>
        public static void Request(PitchedLayout layout, bool force)
        {
            if (Pending.Count == 0) EditorApplication.delayCall += Flush;
            Pending[layout] = (Undo.GetCurrentGroup(), force || Pending.TryGetValue(layout, out var asked) && asked.force);
        }

        /// <summary>Makes the layouts that wait again now, each once: what the next Editor update does.</summary>
        public static void Flush()
        {
            if (Pending.Count == 0) return;
            KeyValuePair<PitchedLayout, (int group, bool force)>[] asked = new KeyValuePair<PitchedLayout, (int, bool)>[Pending.Count];
            ((ICollection<KeyValuePair<PitchedLayout, (int, bool)>>)Pending).CopyTo(asked, 0);
            Pending.Clear();
            foreach (var one in asked) RebuildNow(one.Key, one.Value.group, one.Value.force);
        }

        /// <summary>Makes a layout again if its definition changed since it was last made, or if told to, in an undo group.</summary>
        public static void RebuildNow(PitchedLayout layout, int group = -1, bool force = false)
        {
            if (layout == null || !force && !layout.NeedsRebuild) return;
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

        /// <summary>Makes a layout again as its library and its own rules now give it (the Inspector's button): one undo step.</summary>
        public static void Rebuild(PitchedLayout layout) => Change(layout, "Rebuild Pitched Layout", _ => { });

        /// <summary>
        /// Asks for the layouts of the open scenes whose pitches are not what the library gives
        /// now to be made again. One whose pitches did not change is left alone, whatever was
        /// imported, so that importing the project again changes no scene.
        /// </summary>
        public static void RequestLayoutsBehindTheirLibrary()
        {
            foreach (PitchedLayout layout in Resources.FindObjectsOfTypeAll<PitchedLayout>())
                if (!EditorUtility.IsPersistent(layout) && layout.gameObject.scene.isLoaded && layout.CountBehind(pitchesOnly: true) > 0)
                    Request(layout, force: true);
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

        /// <summary>
        /// An element moved by Unity's own Move tool, to where it now is: the arrangement goes with
        /// it. It moves alone, pinned, when asked to, when it is pinned already, and when no
        /// parameter of the arrangement follows from it (a key of a keyboard).
        /// </summary>
        public static void MoveElement(PitchedLayout layout, PitchedElement element, bool thisOnly)
        {
            Vector3 position = element.transform.localPosition;
            if (layout.Slots.Count == 0) layout.Solve();
            foreach (LayoutSlot slot in layout.Slots)
            {
                if (slot.Id != element.Id) continue;
                bool moved = false;
                if (!thisOnly && !slot.Pinned)
                    Change(layout, "Move Pitched Layout", d =>
                    {
                        moved = Arrangements.MoveSlot(d, slot, position);
                        // A curve taken from a spline is that spline: the pull goes into it, and what it made of it comes back.
                        if (!moved || !layout.TryGetComponent(out LayoutCurveSource source) || !source.isActiveAndEnabled) return;
                        source.Write(d, o => Undo.RecordObject(o, "Move Pitched Layout"));
                        source.Read(d);
                    }, newGroup: false);
                if (!moved) SetPose(layout, slot.Id, position, slot.Rotation, newGroup: false);
                return;
            }
        }

        /// <summary>Runs curve b the other way: the curve itself, or how the layout takes it from its source.</summary>
        public static void ReverseCurveB(PitchedLayout layout) => Change(layout, "Reverse Curve B", d =>
        {
            if (layout.TryGetComponent(out LayoutCurveSource source) && source.Gives(1))
            {
                Undo.RecordObject(source, "Reverse Curve B");
                source.Reverse(1);
                EditorUtility.SetDirty(source);
                source.Read(d);
            }
            else d.twoCurves.b.Reverse();
        });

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
