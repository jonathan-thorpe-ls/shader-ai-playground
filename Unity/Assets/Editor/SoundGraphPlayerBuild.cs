// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 9 plan §6, M13), after SynthPlayWindowsBuild.cs.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Sonosthesia.Sound.Builds
{
    /// <summary>
    /// Builds the scene <c>GraphPlay</c> alone as a development player for the Mac. A player holds the
    /// programs the graphs were compiled to, and no drawing. Started with <c>-graphCheck &lt;file&gt;</c>
    /// it plays every graph, writes what it found and quits (<c>GraphPlayCheck</c>). What a build
    /// changes in the project is put back: the XR packages add to the assets a player loads
    /// first, and the render pipeline marks what the build left out.
    /// </summary>
    public static class SoundGraphPlayerBuild
    {
        public const string Output = "Builds/GraphPlay/GraphPlay.app";

        [MenuItem("Sonosthesia/Sound/Build GraphPlay for macOS (development)")]
        static void BuildFromMenu()
        {
            BuildReport report = Build();
            if (report.summary.result == BuildResult.Succeeded) Debug.Log(Describe(report));
            else Debug.LogError(Describe(report));
        }

        const string PipelineAsset = "Assets/Settings/PC_RPAsset.asset";

        /// <summary>Builds the player. The active target and the project's settings are put back.</summary>
        public static BuildReport Build()
        {
            BuildTarget previous = EditorUserBuildSettings.activeBuildTarget;
            UnityEngine.Object[] preloaded = PlayerSettings.GetPreloadedAssets();
            string pipeline = File.ReadAllText(PipelineAsset);
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            try
            {
                return BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { SoundSceneBuilders.GraphPlayPath },
                    locationPathName = Output,
                    target = BuildTarget.StandaloneOSX,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.Development,
                });
            }
            finally
            {
                PlayerSettings.SetPreloadedAssets(preloaded);
                AssetDatabase.SaveAssets();
                if (File.ReadAllText(PipelineAsset) != pipeline)
                {
                    File.WriteAllText(PipelineAsset, pipeline);
                    AssetDatabase.ImportAsset(PipelineAsset, ImportAssetOptions.ForceUpdate);
                }
                if (EditorUserBuildSettings.activeBuildTarget != previous)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(previous), previous);
            }
        }

        public static string Describe(BuildReport report)
        {
            BuildSummary s = report.summary;
            return FormattableString.Invariant($"GraphPlay macOS build: {s.result}, {s.totalSize / 1048576.0:F0} MB, {s.totalTime.TotalSeconds:F0} s, {s.totalErrors} errors, {s.totalWarnings} warnings, at {s.outputPath}\n") +
                   string.Join("\n", report.steps.SelectMany(step => step.messages).Where(m => m.type != LogType.Log).Select(m => m.type + ": " + m.content));
        }
    }
}
