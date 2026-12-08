using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    public static class BranchPathSetExtensions
    {
        /// <summary>The plan's branches as a parent-first path set, one path per branch.</summary>
        public static PathSetData ToPathSetData(this BranchGraphPlan plan, PathFlags extraFlags = PathFlags.None)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            int sampleCount = plan.SampleCount;
            Vector3[] positions = new Vector3[sampleCount];
            Vector3[] tangents = new Vector3[sampleCount];
            Vector3[] normals = new Vector3[sampleCount];
            Vector3[] binormals = new Vector3[sampleCount];
            float[] distances = new float[sampleCount];
            float[] responses = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                BranchSample sample = plan.Samples[i];
                positions[i] = sample.Position;
                tangents[i] = sample.Tangent;
                normals[i] = sample.Normal;
                binormals[i] = sample.Binormal;
                distances[i] = sample.LocalDistance;
                responses[i] = sample.Flexibility;
            }
            PathRecord[] records = new PathRecord[plan.BranchCount];
            for (int i = 0; i < plan.BranchCount; i++)
            {
                BranchRecord branch = plan.Branches[i];
                records[i] = new PathRecord(
                    branch.SampleOffset,
                    branch.SampleCount,
                    branch.ParentId,
                    branch.ParentSample,
                    branch.GenerationDepth,
                    extraFlags & ~PathFlags.Closed,
                    branch.RestLength);
            }
            return new PathSetData(records, positions, tangents, normals, binormals, distances, responses);
        }
    }
}
