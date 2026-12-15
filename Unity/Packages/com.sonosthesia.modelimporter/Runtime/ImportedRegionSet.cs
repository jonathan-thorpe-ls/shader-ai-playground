using System;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter
{
    /// <summary>
    /// The model's regions as the region pipeline takes them: which region each point
    /// moves with, and a centre, an axis and a size for each region. Baked for every
    /// model that carries region ids; empty for one that does not.
    /// </summary>
    [Serializable]
    public sealed class ImportedRegionSet
    {
        /// <summary>The region of each point. A point shared by several regions goes with the lowest.</summary>
        public uint[] pointRegions = Array.Empty<uint>();
        /// <summary>Area-weighted centre of each region's triangles.</summary>
        public Vector3[] centres = Array.Empty<Vector3>();
        /// <summary>Unit direction each region lifts along: the model's RegionAxis, or outward from the model's middle.</summary>
        public Vector3[] axes = Array.Empty<Vector3>();
        /// <summary>Distance from each centre to the farthest point of its region.</summary>
        public float[] radii = Array.Empty<float>();
        /// <summary>Surface area of each region.</summary>
        public float[] areas = Array.Empty<float>();
        /// <summary>Points used by triangles of more than one region. Zero when the regions are separate pieces.</summary>
        public int sharedPoints;
        /// <summary>True when the axes came from the model's RegionAxis attribute.</summary>
        public bool authoredAxes;

        public int RegionCount => centres.Length;

        /// <summary>True when there is more than one region to move.</summary>
        public bool HasRegions => centres.Length > 1 && pointRegions.Length > 0;

        public RegionBindingData CreateBinding()
        {
            if (!HasRegions)
                throw new InvalidOperationException("The model has no regions to bind.");
            return new RegionBindingData(
                (uint[])pointRegions.Clone(), (Vector3[])centres.Clone(),
                (Vector3[])axes.Clone(), (float[])radii.Clone());
        }
    }
}
