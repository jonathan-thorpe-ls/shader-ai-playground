// SPDX-License-Identifier: MIT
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
    /// Builds the demo scenes as an Android development APK, the track for testing multitouch
    /// (phase 2, M15): the play scenes of the scene menu (four since phase 4, M16; eight since phase 5, M20; nine since phase 7, ten since phase 8), <c>SynthPlay</c>
    /// first (<see cref="SoundSceneBuilders.PlayScenePaths"/>); the file keeps its name. The player
    /// settings it relies on (landscape only, the application identifier, the safe area) are stored
    /// in the project; this only chooses the scenes, the options and the path.
    /// The active build target is restored afterwards, so the Editor stays on the desktop target.
    /// </summary>
    public static class SynthPlayAndroidBuild
    {
        public static readonly string Scene = SoundFolders.Scene("SynthPlay");
        public const string Output = "Builds/Android/SynthPlay.apk";

        [MenuItem("Sonosthesia/Sound/Build the Demo Scenes for Android (development)")]
        static void BuildFromMenu()
        {
            BuildReport report = Build();
            string text = Describe(report);
            if (report.summary.result == BuildResult.Succeeded) Debug.Log(text);
            else Debug.LogError(text);
        }

        /// <summary>Builds the APK and returns Unity's report. Also callable with -executeMethod.</summary>
        public static BuildReport Build()
        {
            BuildTarget previous = EditorUserBuildSettings.activeBuildTarget;
            BuildTargetGroup previousGroup = BuildPipeline.GetBuildTargetGroup(previous);
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            try
            {
                if (previous != BuildTarget.Android)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                return BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = SoundSceneBuilders.PlayScenePaths(),
                    locationPathName = Output,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.Development,
                });
            }
            finally
            {
                if (EditorUserBuildSettings.activeBuildTarget != previous)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(previousGroup, previous);
            }
        }

        /// <summary>One line per fact: result, size, time, and every warning and error the build raised.</summary>
        public static string Describe(BuildReport report)
        {
            BuildSummary s = report.summary;
            var messages = report.steps.SelectMany(step => step.messages)
                .Where(m => m.type != LogType.Log)
                .Select(m => $"{m.type}: {m.content}");
            // Numbers in the invariant culture (phase 2 rule). Unity's total size counts the
            // content before compression; the APK's own size is the file's (phase 3, M5).
            long apkBytes = File.Exists(s.outputPath) ? new FileInfo(s.outputPath).Length : -1;
            return FormattableString.Invariant(
                       $"Demo scenes Android build: {s.result}, APK {apkBytes / (1024.0 * 1024.0):F1} MB (content {s.totalSize / (1024.0 * 1024.0):F1} MB), ") +
                   FormattableString.Invariant(
                       $"{s.totalTime.TotalSeconds:F0} s, {s.totalErrors} errors, {s.totalWarnings} warnings, at {s.outputPath}\n") +
                   string.Join("\n", messages);
        }
    }
}
