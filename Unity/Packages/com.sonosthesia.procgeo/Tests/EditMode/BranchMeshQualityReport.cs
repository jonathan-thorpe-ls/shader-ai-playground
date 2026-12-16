using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Measures the branch mesh without asserting (Phase 7 M2; Docs/ReactiveGeometry/Design.md
    /// section 16.9): for each case of <see cref="BranchMeshQualityTests"/>, and for the presets
    /// over the 30 seeds of <c>BranchPerformanceTests.PresetMeshes</c>, the mean and worst
    /// triangle quality, the worst neighbouring area ratio and face angle, the smallest
    /// triangle, and where each worst is. Writes a table to the log and to
    /// <c>Temp/ProcGeoMeshQuality/report.md</c>. Run with
    /// <c>--filter ProcGeoReport --filter-type Category --include-explicit true</c>.
    /// </summary>
    public sealed class BranchMeshQualityReport
    {
        public const string Category = "ProcGeoReport";
        private const string Folder = "Temp/ProcGeoMeshQuality";

        [Test, Explicit("A report, not a check."), Category(Category), Timeout(3600000)]
        public void Write()
        {
            StringBuilder table = new();
            table.AppendLine($"Branch mesh quality report, {DateTime.Now:yyyy-MM-dd HH:mm}; {PerformanceProbe.Conditions}");
            table.AppendLine();
            table.AppendLine("| Case | Seeds | Vertices | Mesh ms | Mean quality | Worst quality | Worst area ratio | Worst face angle | Smallest area / cell² | Patches at budget | Off surface |");
            table.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach ((string name, BranchGenerationSettings settings) in Cases())
                Row(table, name, settings, null);
            Row(table, "Small", BranchTreePresets.Small, 30);
            Row(table, "Medium", BranchTreePresets.Medium, 30);
            Row(table, "Large", BranchTreePresets.Large, 30);
            Row(table, "Default", BranchGenerationSettings.Default, 30);

            string text = table.ToString();
            Debug.Log(text);
            TestContext.WriteLine(text);
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, "report.md"), text);
        }

        /// <summary>The quality cases, and the settings of the Phase 6 test with four children.</summary>
        private static IEnumerable<(string, BranchGenerationSettings)> Cases()
        {
            foreach ((string, BranchGenerationSettings) entry in BranchMeshQualityTests.Cases())
                yield return entry;
            BranchGenerationSettings phase6 = BranchGenerationSettings.Default;
            phase6.maximumDepth = 2;
            phase6.branchesPerNode = 4;
            phase6.minimumSamples = 3;
            phase6.samplesPerUnitLength = 3;
            phase6.maximumSamplesPerBranch = 10;
            phase6.maximumBranches = 64;
            phase6.maximumPathSamples = 256;
            phase6.meshCellSize = 0.09f;
            phase6.seed = 90210;
            yield return ("Phase6_FourChildren", phase6);
        }

        // One row: a single settings case (seeds null) or the worst over seeds 7919 * (1..n).
        private static void Row(StringBuilder table, string name, BranchGenerationSettings settings, int? seeds)
        {
            int count = seeds ?? 1;
            int vertices = 0;
            int atBudget = 0;
            (float value, string at) offSurface = (0f, "");
            double milliseconds = 0.0;
            (float value, string at) meanQuality = (float.MaxValue, "");
            (float value, string at) worstQuality = (float.MaxValue, "");
            (float value, string at) areaRatio = (0f, "");
            (float value, string at) angle = (0f, "");
            (float value, string at) area = (float.MaxValue, "");
            List<string> failures = new();
            for (int i = 1; i <= count; i++)
            {
                if (seeds.HasValue)
                    settings.seed = i * 7919;
                string seed = seeds.HasValue ? $"seed {settings.seed}: " : "";
                BranchMeshMetrics metrics;
                Stopwatch watch = Stopwatch.StartNew();
                try
                {
                    using BranchGeometryGenerator generator = new(
                        new TreeBranchGenerator().Plan(settings), settings.meshCellSize);
                    milliseconds += watch.Elapsed.TotalMilliseconds;
                    metrics = BranchMeshMetrics.Measure(generator, settings.meshCellSize);
                    atBudget += generator.DebugPatchesAtVertexBudget;
                    if (generator.DebugWorstPatchSurfaceOffset > offSurface.value)
                        offSurface = (generator.DebugWorstPatchSurfaceOffset, seed.TrimEnd(':', ' '));
                }
                catch (GeometryGenerationException exception)
                {
                    failures.Add(seed + exception.Message);
                    continue;
                }
                vertices = Math.Max(vertices, metrics.Vertices);
                if (metrics.MeanQuality < meanQuality.value) meanQuality = (metrics.MeanQuality, seed);
                if (metrics.WorstQuality < worstQuality.value) worstQuality = (metrics.WorstQuality, seed + metrics.WorstQualityAt);
                if (metrics.WorstAreaRatio > areaRatio.value) areaRatio = (metrics.WorstAreaRatio, seed + metrics.WorstAreaRatioAt);
                if (metrics.WorstAngle > angle.value) angle = (metrics.WorstAngle, seed + metrics.WorstAngleAt);
                if (metrics.MinimumArea < area.value) area = (metrics.MinimumArea, seed + metrics.MinimumAreaAt);
            }
            int meshed = count - failures.Count;
            table.AppendLine(
                $"| {name} | {(seeds.HasValue ? $"{meshed} of {count}" : "-")} | {vertices:N0}{(seeds.HasValue ? " (most)" : "")} | " +
                $"{(meshed > 0 ? milliseconds / meshed : 0):F0} | {meanQuality.value:F3} {meanQuality.at.TrimEnd(':', ' ')} | " +
                $"{worstQuality.value:F4} ({worstQuality.at}) | {areaRatio.value:F2} ({areaRatio.at}) | " +
                $"{angle.value:F1}° ({angle.at}) | {area.value:G3} ({area.at}) | {atBudget} | {offSurface.value:F3} {offSurface.at} |");
            foreach (string failure in failures)
                table.AppendLine($"|   {name} failed | {failure} | | | | | | | | | |");
        }
    }
}
