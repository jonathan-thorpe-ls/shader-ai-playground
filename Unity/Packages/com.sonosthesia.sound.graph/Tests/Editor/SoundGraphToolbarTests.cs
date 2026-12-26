// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M14).

using System.Collections;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Sound.Graph.Editor.Tests
{
    /// <summary>A sound graph's window has its toolbars, whatever window was there before it.</summary>
    public sealed class SoundGraphToolbarTests
    {
        const string Main = "gtf-asset-management", Blackboard = "gtf-blackboard";

        static string Path => SoundGraphEditorTests.PathOf("toolbars");
        static EditorWindow Window => Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(w => w is IGraphWindow { Graph: SoundGraphDrawing d } && GraphDatabase.GetGraphAssetPath(d) == Path);

        [SetUp]
        public void SetUp() => TestAssets.Begin();

        [TearDown]
        public void TearDown()
        {
            if (Window != null) Window.Close();
            TestAssets.Clear();
            AssetDatabase.Refresh();
        }

        static bool Shown(EditorWindow window, string id) => window.TryGetOverlay(id, out Overlay overlay) && overlay.displayed;

        [UnityTest]
        public IEnumerator AWindowWithNoneGetsThemBack()
        {
            AssetDatabase.OpenAsset(SoundGraphFiles.Create(Path, SoundGraphTemplates.Instrument()));
            double end = EditorApplication.timeSinceStartup + 2.0;
            while (EditorApplication.timeSinceStartup < end) yield return null;
            EditorWindow window = Window;
            Assert.That(window, Is.Not.Null);
            Assert.That(Shown(window, Main), Is.True, "as it opened");

            // One hidden by hand stays hidden.
            window.TryGetOverlay(Blackboard, out Overlay blackboard);
            blackboard.displayed = false;
            Assert.That(SoundGraphToolbars.Restore(window), Is.False);
            Assert.That(blackboard.displayed, Is.False);

            // All hidden is how Unity leaves a window opened beside an empty one.
            foreach (string id in new[] { Main, "gtf-breadcrumbs", "gtf-panel-toggles-toolbar", "gtf-options", "gtf-inspector", "gtf-error-notifications" })
                if (window.TryGetOverlay(id, out Overlay overlay)) overlay.displayed = false;
            Assert.That(SoundGraphToolbars.Restore(window), Is.True);
            Assert.That(Shown(window, Main) && Shown(window, Blackboard), Is.True, "all of them again");
        }
    }
}
