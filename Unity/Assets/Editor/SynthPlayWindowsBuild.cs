// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M6).
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Sonosthesia.Sound.Editor;

namespace Sonosthesia.Sound.Builds
{
    /// <summary>
    /// Builds the demo scenes as a Windows development player (the play scenes of the
    /// scene menu, <c>SynthPlay</c> first: four since phase 4, M16, eight since phase 5, M20, nine since phase 7, ten since phase 8; the file
    /// keeps its name), for measuring outside the Editor (phase 3 plan, M6 and M9): run it with
    /// <c>-soundMeasure 300</c> and it measures <c>SynthPlay</c> for five minutes, writes its result and
    /// quits (<c>SynthMeasurement</c>); add <c>-soundScene &lt;name&gt;</c> to measure another scene's
    /// generators together instead (<c>SceneSoundMeasurement</c>, phase 5, M20).
    /// </summary>
    public static class SynthPlayWindowsBuild
    {
        public static readonly string Scene = SoundFolders.Scene("SynthPlay");
        public const string Output = "Builds/Windows/SynthPlay.exe";

        [MenuItem("Sonosthesia/Sound/Build the Demo Scenes for Windows (development)")]
        static void BuildFromMenu()
        {
            BuildReport report = Build();
            string text = Describe(report);
            if (report.summary.result == BuildResult.Succeeded) Debug.Log(text);
            else Debug.LogError(text);
        }

        /// <summary>Builds the player and returns Unity's report. The active target is put back.</summary>
        public static BuildReport Build()
        {
            BuildTarget previous = EditorUserBuildSettings.activeBuildTarget;
            BuildTargetGroup previousGroup = BuildPipeline.GetBuildTargetGroup(previous);
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            try
            {
                return BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = SoundSceneBuilders.PlayScenePaths(),
                    locationPathName = Output,
                    target = BuildTarget.StandaloneWindows64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.Development,
                });
            }
            finally
            {
                if (EditorUserBuildSettings.activeBuildTarget != previous)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(previousGroup, previous);
            }
        }

        /// <summary>Result, time, errors and every warning and error, numbers in the invariant culture.</summary>
        public static string Describe(BuildReport report)
        {
            BuildSummary s = report.summary;
            var messages = report.steps.SelectMany(step => step.messages)
                .Where(m => m.type != LogType.Log)
                .Select(m => $"{m.type}: {m.content}");
            return FormattableString.Invariant(
                       $"Demo scenes Windows build: {s.result}, {s.totalSize / (1024.0 * 1024.0):F1} MB, {s.totalTime.TotalSeconds:F0} s, ") +
                   FormattableString.Invariant($"{s.totalErrors} errors, {s.totalWarnings} warnings, at {s.outputPath}\n") +
                   string.Join("\n", messages);
        }
    }
}
