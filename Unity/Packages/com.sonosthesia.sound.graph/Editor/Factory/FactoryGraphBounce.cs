// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M12), on the pattern of PatchBounce.cs.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// Renders every factory graph, as it is and with each of its patches: WAV files in
    /// <c>Builds/Audition/Graphs/&lt;graph&gt;</c> and what was measured of them in <c>descriptors.txt</c>.
    /// </summary>
    public static class FactoryGraphBounce
    {
        public static string DefaultRoot => Path.Combine(PatchBounce.DefaultRoot, "Graphs");

        [MenuItem("Sonosthesia/Sound/Graphs/Bounce Factory Graphs")]
        static void BounceFromMenu()
        {
            Debug.Log("Bounce Factory Graphs: " + Bounce(DefaultRoot).Count + " files");
            EditorUtility.RevealInFinder(DefaultRoot);
        }

        /// <summary>What a graph is played: a held note, a chord, a line and a low note, or a minute of a drone, or a beat through an effect.</summary>
        public static Phrase[] Phrases(SoundGraphKind kind)
        {
            switch (kind)
            {
                case SoundGraphKind.Instrument: return new[] { StandardPhrases.P1(), StandardPhrases.P2(), StandardPhrases.P3(), StandardPhrases.P4() };
                case SoundGraphKind.Effect: return new[] { new Phrase { name = "Beat", frames = 16 * StandardPhrases.Sr } };
                default: return new[] { new Phrase { name = "Minute", frames = 60 * StandardPhrases.Sr } };
            }
        }

        /// <summary>Writes the files of the graphs named, or of all, and gives a line for each.</summary>
        public static List<string> Bounce(string root, params string[] only)
        {
            var lines = new List<string>();
            WavetableSet tables = FactoryWavetables.CreateInMemory();
            SampleSet samples = FactorySamples.CreateInMemory();
            try
            {
                foreach (string name in only.Length > 0 ? only : FactoryGraphs.Names.ToArray())
                {
                    SoundGraphBuild build = SoundGraphBuilder.Build(FactoryGraphs.Draw(name));
                    if (!build.Succeeded) throw new InvalidDataException(name + ": " + build.Text);
                    var of = new List<string>();
                    foreach (SynthPatch patch in new[] { new SynthPatch { name = name } }.Concat(FactoryGraphs.PatchesOf(name)))
                        foreach (Phrase phrase in Phrases(build.program.kind))
                        {
                            PatchRender r = SoundGraphPlayer.Play(build.program, patch, tables, samples, phrase);
                            WavWriter.WriteStereoFloat(Path.Combine(root, name, SynthPresetLibrary.SanitiseName(patch.name) + "-" + r.phrase + ".wav"), r.left, r.right, PatchRenderer.SampleRate);
                            of.Add(name + " | " + patch.name + " [" + string.Join(", ", patch.tags) + "] " + r.phrase + ": " + r.description);
                        }
                    File.WriteAllLines(Path.Combine(root, name, "descriptors.txt"), of);
                    lines.AddRange(of);
                }
            }
            finally
            {
                Object.DestroyImmediate(tables);
                Object.DestroyImmediate(samples);
            }
            return lines;
        }
    }
}
