// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9).

using System.IO;
using NUnit.Framework;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>What a test measured, in <c>Temp/SoundGraph</c> as well as in its output.</summary>
    public static class Report
    {
        public static void Line(string file, string line)
        {
            TestContext.WriteLine(line);
            Directory.CreateDirectory("Temp/SoundGraph");
            File.AppendAllText("Temp/SoundGraph/" + file + ".txt", line + "\n");
        }
    }
}
