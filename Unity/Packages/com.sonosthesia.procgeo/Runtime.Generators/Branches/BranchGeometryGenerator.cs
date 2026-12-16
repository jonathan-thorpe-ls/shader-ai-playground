using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Which step of the ring-hull mesher made a triangle.</summary>
    public enum BranchTriangleKind : byte
    {
        /// <summary>Stitched between two rings of one branch.</summary>
        Tube = 0,
        /// <summary>The dome that closes the root or a tip.</summary>
        Cap = 1,
        /// <summary>The patch that joins the rings meeting at a junction.</summary>
        Junction = 2
    }

    /// <summary>
    /// Closed branch-graph mesh built on the CPU by <see cref="BranchRingHullMesher"/> and
    /// uploaded through <see cref="CpuGeometryUpload"/>, plus the path set and skin binding
    /// for the shared path pipeline.
    /// </summary>
    public sealed class BranchGeometryGenerator : CpuGeometryGenerator
    {
        private readonly BranchGraphPlan _plan;
        private readonly BranchMeshData _data;
        private readonly CpuGeometryData _geometry;

        /// <param name="plan">Branch graph; children must attach at their parent's last sample.</param>
        /// <param name="meshCellSize">Target edge length around each ring.</param>
        /// <param name="meshSmoothingRadius">Unused since the ring-hull mesher; kept for settings compatibility.</param>
        public BranchGeometryGenerator(
            BranchGraphPlan plan,
            float meshCellSize = 0.08f,
            float meshSmoothingRadius = 0.12f)
            : this(plan, BranchMeshSettings.FromEdgeLength(meshCellSize))
        {
        }

        public BranchGeometryGenerator(BranchGraphPlan plan, BranchMeshSettings settings)
        {
            _plan = plan ?? throw new ArgumentNullException(nameof(plan));
            _data = BranchRingHullMesher.Build(plan, settings);
            _geometry = CreateGeometry(plan, _data);
        }

        public BranchGraphPlan GraphPlan => _plan;
        public Vector3[] DebugPositions => _data.Positions;
        public Vector3[] DebugNormals => _data.Normals;
        public Vector3Int[] DebugTriangles => _data.Triangles;
        /// <summary>Per vertex: the parent branch of its junction for junction vertices, otherwise -1.</summary>
        public int[] DebugJunctions => _data.Junctions;
        /// <summary>Per triangle: the step of the mesher that made it (for quality reports).</summary>
        public BranchTriangleKind[] DebugTriangleKinds => _data.TriangleKinds;
        /// <summary>Junction and cap patches whose remeshing stopped at its vertex budget; 0 when all is well.</summary>
        public int DebugPatchesAtVertexBudget => _data.PatchesAtVertexBudget;
        public float DebugWorstPatchSurfaceOffset => _data.WorstPatchSurfaceOffset;
        public int VertexCount => _data.Positions.Length;
        public int PrimitiveCount => _data.Triangles.Length;
        public override CpuGeometryData Geometry => _geometry;

        /// <summary>
        /// Path set and skin binding for the shared path pipeline. Each vertex binds to the
        /// two samples either side of its ring; offsets are expressed in the blended rest
        /// frame, so identity skinning reproduces the generated surface.
        /// </summary>
        public PathSkinningData CreatePathSkinning(PathFlags pathFlags = PathFlags.None)
        {
            PathSetData paths = _plan.ToPathSetData(pathFlags);
            SkinBindingData skin = SkinBindingData.FromRestPose(
                paths, _data.Positions, _data.Normals, _data.SkinIndices, _data.SkinWeights);
            return new PathSkinningData(paths, skin);
        }

        private static CpuGeometryData CreateGeometry(BranchGraphPlan plan, BranchMeshData data)
        {
            float[] masses = new float[data.Radii.Length];
            for (int i = 0; i < masses.Length; i++)
                masses[i] = Mathf.Max(0.001f, data.Radii[i]);
            Bounds bounds = new(data.Positions[0], Vector3.zero);
            foreach (Vector3 position in data.Positions)
                bounds.Encapsulate(position);
            return new CpuGeometryData(
                    "BranchGraph",
                    data.Positions,
                    data.Normals,
                    data.Tangents,
                    data.Coordinates,
                    data.Triangles,
                    data.Regions,
                    data.EdgeCount,
                    plan.BranchCount,
                    1,
                    bounds,
                    closed: true)
                .WithMasses(masses)
                .WithDeformationWeights(data.Flexibilities)
                .AddVertexAttribute(AttributeIds.BranchId, data.BranchIds)
                .AddVertexAttribute(AttributeIds.DistanceFromRoot, data.RootDistances)
                .AddVertexAttribute(AttributeIds.DistanceToTip, data.TipDistances)
                .AddVertexAttribute(AttributeIds.LocalBranchDistance, data.LocalDistances)
                .AddVertexAttribute(AttributeIds.LocalBranchPosition, data.LocalPositions)
                .AddVertexAttribute(AttributeIds.GenerationDepth, data.Depths)
                .AddVertexAttribute(AttributeIds.BranchRadius, data.Radii)
                .AddVertexAttribute(AttributeIds.TipWeight, data.TipWeights)
                .AddVertexAttribute(AttributeIds.BranchFlexibility, data.Flexibilities)
                .AddVertexAttribute(AttributeIds.BranchStiffness, data.Stiffnesses);
        }
    }
}
