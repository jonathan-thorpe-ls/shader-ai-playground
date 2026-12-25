// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.10, M11, D23).

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>
    /// Renders every factory patch of the four instruments on its phrases and writes WAV files and
    /// the descriptors (phase 5 plan §5.10, D23): <c>Builds/Audition/&lt;instrument&gt;/&lt;patch&gt;-&lt;phrase&gt;.wav</c>
    /// under the project, and <c>descriptors.txt</c> in each instrument's folder, one line a render.
    /// The note instruments play P1 to P4; the wavetable and semi-modular ones also P5 for each named macro, and
    /// the semi-modular one a note held 24 s; the
    /// resonator its three phrases.
    /// </summary>
    public static class PatchBounce
    {
        public const string MenuPath = "Sonosthesia/Sound/Bounce Factory Patches";

        /// <summary>The folder the bounces go to: <c>Builds/Audition</c> beside <c>Assets</c>.</summary>
        public static string DefaultRoot => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Builds", "Audition");

        [MenuItem(MenuPath)]
        static void BounceFromMenu()
        {
            string summary = Bounce(DefaultRoot);
            Debug.Log("Bounce Factory Patches: " + summary);
            EditorUtility.RevealInFinder(DefaultRoot);
        }

        /// <summary>Writes every bounce under <paramref name="root"/>; returns a one-line summary (files per instrument).</summary>
        public static string Bounce(string root)
        {
            var summary = new List<string>();
            WavetableSet set = FactoryWavetables.CreateInMemory();
            SampleSet samples = FactorySamples.CreateInMemory();
            try
            {
                summary.Add(BounceInstrument(root, "Subtractive", SynthPatch.SubtractiveInstrument, (p, lines, folder) =>
                {
                    foreach (Phrase phrase in NotePhrases()) Write(folder, p, PatchRenderer.Subtractive(p, phrase), lines);
                }));
                summary.Add(BounceInstrument(root, "Wavetable", SynthPatch.WavetableInstrument, (p, lines, folder) =>
                {
                    foreach (Phrase phrase in NotePhrases()) Write(folder, p, PatchRenderer.Wavetable(p, set, phrase), lines);
                    for (int m = 0; m < WavetableParameters.Macros; m++)
                        if (p.MacroName(m) != null) Write(folder, p, PatchRenderer.Wavetable(p, set, StandardPhrases.P5(m)), lines);
                }));
                summary.Add(BounceInstrument(root, "SemiModular", SynthPatch.SemiModularInstrument, (p, lines, folder) =>
                {
                    foreach (Phrase phrase in NotePhrases()) Write(folder, p, PatchRenderer.SemiModular(p, set, samples, phrase), lines);
                    // What these patches are for takes longer than P1.
                    Write(folder, p, PatchRenderer.SemiModular(p, set, samples, StandardPhrases.Long()), lines);
                    for (int m = 0; m < SemiModularParameters.Macros; m++)
                        if (p.MacroName(m) != null) Write(folder, p, PatchRenderer.SemiModular(p, set, samples, StandardPhrases.P5(m)), lines);
                }));
                summary.Add(BounceInstrument(root, "Resonator", SynthPatch.ResonatorInstrument, (p, lines, folder) =>
                {
                    foreach (ResonatorPhrase phrase in StandardPhrases.ResonatorPhrases()) Write(folder, p, PatchRenderer.Resonator(p, phrase), lines);
                }));
            }
            finally
            {
                Object.DestroyImmediate(set);
                Object.DestroyImmediate(samples);
            }
            return string.Join("; ", summary);
        }

        static Phrase[] NotePhrases() => new[] { StandardPhrases.P1(), StandardPhrases.P2(), StandardPhrases.P3(), StandardPhrases.P4() };

        static string BounceInstrument(string root, string folderName, string instrument, System.Action<SynthPatch, List<string>, string> render)
        {
            string folder = Path.Combine(root, folderName);
            Directory.CreateDirectory(folder);
            var lines = new List<string>();
            List<(string path, SynthPatch patch)> patches = FactoryWavetables.FactoryPatches(instrument);
            foreach (var (_, patch) in patches) render(patch, lines, folder);
            File.WriteAllLines(Path.Combine(folder, "descriptors.txt"), lines, new UTF8Encoding(false));
            return string.Format(CultureInfo.InvariantCulture, "{0}: {1} patches, {2} files", folderName, patches.Count, lines.Count);
        }

        static void Write(string folder, SynthPatch patch, PatchRender r, List<string> lines)
        {
            string file = SynthPresetLibrary.SanitiseName(patch.name) + "-" + r.phrase + ".wav";
            WavWriter.WriteStereoFloat(Path.Combine(folder, file), r.left, r.right, PatchRenderer.SampleRate);
            string tags = patch.tags != null && patch.tags.Count > 0 ? " [" + string.Join(", ", patch.tags) + "]" : "";
            lines.Add(patch.name + tags + " " + r.phrase + ": " + r.description);
        }
    }
}
