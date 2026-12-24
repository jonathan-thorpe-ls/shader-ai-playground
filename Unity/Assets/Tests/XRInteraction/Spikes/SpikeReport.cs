using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Sonosthesia.XR.Tests;
using UnityEditorInternal;
using UnityEngine;

namespace Sonosthesia.XRInteraction.Spikes
{
    /// <summary>What a spike found, a line at a time, in the test's output and in a file outside git.</summary>
    internal static class SpikeReport
    {
        public const string FilePath = "Temp/XRInteractionSpikes.txt";

        /// <summary>Whether the Editor is the application in front, and what Unity says of its own focus.</summary>
        public static string Where =>
            $"{(InternalEditorUtility.isApplicationActive ? "in front" : "behind")}, isFocused {Application.isFocused}";

        /// <summary>
        /// Puts the Editor in front of the other applications, or behind the Finder (macOS).
        /// </summary>
        public static IEnumerator PutEditor(bool behind)
        {
            // In front first in both cases: Unity loses its own focus, which is what stops its input,
            // only if its Game view had it.
            yield return EditorFocus.Send(false);
            if (behind) yield return EditorFocus.Send(true);
            Assert.AreNotEqual(behind, InternalEditorUtility.isApplicationActive, "The Editor did not go where it was sent.");
            Assert.AreNotEqual(behind, Application.isFocused, "Unity's focus did not follow.");
        }

        public static void Write(string line)
        {
            line = $"{line} [Editor {Where}]";
            TestContext.WriteLine(line);
            Debug.Log(line);
            File.AppendAllText(FilePath, $"{DateTime.Now:HH:mm:ss} {line}\n");
        }
    }
}
