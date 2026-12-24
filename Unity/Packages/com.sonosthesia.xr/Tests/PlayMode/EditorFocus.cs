using System;
using System.Collections;
using System.Diagnostics;
using NUnit.Framework;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Sonosthesia.XR.Tests
{
    /// <summary>
    /// UI Toolkit takes no press from a simulated controller unless Unity has the focus (Design §3):
    /// a test that presses the panel brings the Editor in front, and says so when it does not come.
    /// </summary>
    public static class EditorFocus
    {
        public static bool Has => InternalEditorUtility.isApplicationActive && Application.isFocused;

        /// <summary>In front, or the test is inconclusive: a machine in use may not give way. It moves nothing when it is there.</summary>
        public static IEnumerator Take()
        {
            if (!Has) yield return Send(false);
            if (!Has) Assert.Inconclusive("The Editor did not come to the front, and a panel takes no press without it. Bring it there and run this again.");
            for (int i = 0; i < 10; i++) yield return null;
        }

        /// <summary>
        /// Sends the Editor in front, or behind the Finder (macOS), and waits up to ten seconds.
        /// <c>open</c> and not a script's "activate", which may bring one of Unity's import workers.
        /// </summary>
        public static IEnumerator Send(bool behind)
        {
            string application = behind ? "/System/Library/CoreServices/Finder.app" : EditorApplication.applicationPath;
            if (!behind) EditorWindow.FocusWindowIfItsOpen(Type.GetType("UnityEditor.GameView,UnityEditor"));
            Stopwatch waited = Stopwatch.StartNew();
            for (int tries = 0; waited.Elapsed.TotalSeconds < 10 && (InternalEditorUtility.isApplicationActive == behind || Application.isFocused == behind);)
            {
                if (Application.platform == RuntimePlatform.OSXEditor && waited.Elapsed.TotalSeconds >= tries * 2)
                {
                    tries++;
                    Process.Start("/usr/bin/open", $"-a \"{application}\"");
                }
                yield return null;
            }
        }
    }
}
