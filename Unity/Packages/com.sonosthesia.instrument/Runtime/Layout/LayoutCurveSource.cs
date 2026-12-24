using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// Gives the arrangements on curves their curves from other objects of the scene (splines), and
    /// takes back what a tool of the layout did to them. It stands beside the layout, whose
    /// definition keeps a copy: a preset, a player and a project without the source's package
    /// have the curves too.
    /// <para>
    /// The Editor looks at every source in each of its updates and makes a layout again when its
    /// curves moved, in Edit Mode and in Play Mode. A script that moves them in a player calls
    /// <see cref="Follow"/>. There is no Update here.
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PitchedLayout))]
    public abstract class LayoutCurveSource : MonoBehaviour
    {
        /// <summary>How far a point must have moved, in metres, for the layout to follow: more than the arithmetic of two frames gives.</summary>
        public const float Tolerance = 1e-5f;

        private static readonly List<LayoutCurveSource> InUse = new();

        /// <summary>The sources enabled in the open scenes.</summary>
        public static IReadOnlyList<LayoutCurveSource> Enabled => InUse;

        [NonSerialized] private PitchedLayout _layout;

        public PitchedLayout Layout => _layout != null ? _layout : _layout = GetComponent<PitchedLayout>();

        protected virtual void OnEnable()
        {
            if (!InUse.Contains(this)) InUse.Add(this);
        }

        protected virtual void OnDisable() => InUse.Remove(this);

        /// <summary>Whether the definition's curves are the source's, as they are now.</summary>
        public bool IsFollowed => Layout == null || Layout.Definition == null || Read(Layout.Definition, false);

        /// <summary>Copies the source's curves into a definition.</summary>
        public void Read(LayoutDefinition d) => Read(d, true);

        /// <summary>Compares the definition's curves with the source's: true when they are the same. With <paramref name="write"/>, makes them so.</summary>
        protected abstract bool Read(LayoutDefinition d, bool write);

        /// <summary>Gives the source the definition's curves, after a tool changed them; <paramref name="record"/> is called for each object before it is written.</summary>
        public abstract void Write(LayoutDefinition d, Action<Object> record = null);

        /// <summary>Whether the source gives a curve: 0 for the first, 1 for the second.</summary>
        public abstract bool Gives(int curve);

        /// <summary>Takes a curve the other way round, leaving the object it comes from as it is.</summary>
        public abstract void Reverse(int curve);

        /// <summary>Makes the layout again if its curves moved; false if they did not.</summary>
        public bool Follow(IElementFactory factory = null)
        {
            if (IsFollowed) return false;
            Layout.Change(Read, factory);
            return true;
        }
    }
}
