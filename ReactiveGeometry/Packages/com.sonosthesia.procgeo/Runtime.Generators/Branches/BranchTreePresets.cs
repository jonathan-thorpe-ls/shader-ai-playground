namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Supported branch tree sizes. Budgets and measurements for each are published in
    /// Docs/ReactiveGeometry/Phase6-BranchingGraphs.md (M7) and enforced by
    /// <c>BranchPerformanceTests</c>.
    /// </summary>
    public static class BranchTreePresets
    {
        /// <summary>7 branches: one fork of two, then two more.</summary>
        public static BranchGenerationSettings Small
        {
            get
            {
                BranchGenerationSettings settings = BranchGenerationSettings.Default;
                settings.maximumDepth = 2;
                settings.branchesPerNode = 2;
                settings.meshCellSize = 0.08f;
                return settings;
            }
        }

        /// <summary>
        /// 21 branches: the Phase 6 test scene tree. Four siblings need at least 180 degrees
        /// of azimuth spread to mesh for every seed (120 failed for half of the seeds tested).
        /// </summary>
        public static BranchGenerationSettings Medium
        {
            get
            {
                BranchGenerationSettings settings = BranchGenerationSettings.Default;
                settings.maximumDepth = 2;
                settings.branchesPerNode = 4;
                settings.initialLength = 2.2f;
                settings.initialRadius = 0.22f;
                settings.branchAngle = 28f;
                settings.azimuthSpread = 180f;
                settings.meshCellSize = 0.07f;
                settings.seed = 104729;
                return settings;
            }
        }

        /// <summary>85 branches: four generations of four.</summary>
        public static BranchGenerationSettings Large
        {
            get
            {
                BranchGenerationSettings settings = Medium;
                settings.maximumDepth = 3;
                settings.initialLength = 2.6f;
                settings.initialRadius = 0.26f;
                settings.lengthScale = 0.68f;
                settings.radiusScale = 0.62f;
                settings.branchAngle = 34f;
                settings.azimuthSpread = 240f;
                return settings;
            }
        }
    }
}
