// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.1, M2).

using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>
    /// The instruments written by hand know nothing of graphs (plan §5.1): the three packages of
    /// before name neither the graph's types nor its assemblies, not even to open what is internal.
    /// The graph uses what is public there, as any other instrument could. What each assembly refers
    /// to is held by <c>DependencyTable</c> of the testing package.
    /// </summary>
    public class GraphIsolationTests
    {
        static readonly string[] Earlier = { "com.sonosthesia.sound", "com.sonosthesia.sound.ui", "com.sonosthesia.sound.midi" };
        static readonly string[] Words = { "Sound.Graph", "SoundGraph", "GraphSynth", "GraphEngine", "GraphPlayer", "GraphVoice", "GraphOp", "GraphToolkit" };

        static IEnumerable<string> Mentions()
        {
            foreach (string package in Earlier)
                foreach (string file in Directory.EnumerateFiles("Packages/" + package, "*", SearchOption.AllDirectories))
                {
                    if (!file.EndsWith(".cs") && !file.EndsWith(".asmdef") && !file.EndsWith("package.json")) continue;
                    foreach (string line in File.ReadLines(file))
                        if (Words.Any(line.Contains)) yield return file + ": " + line.Trim();
                }
        }

        [Test]
        public void TheEarlierPackagesDoNotNameTheGraph() => Assert.That(Mentions(), Is.Empty);
    }
}
