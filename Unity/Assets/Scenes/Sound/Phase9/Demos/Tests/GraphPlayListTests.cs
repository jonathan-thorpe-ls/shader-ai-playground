// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 9, M13).

using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Graph.UI;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.Demos.Tests
{
    /// <summary>The list of the GraphPlay scene: every graph is heard, with what belongs to its kind.</summary>
    public class GraphPlayListTests
    {
        const string ScenePath = "Assets/Scenes/Sound/Phase9/GraphPlay.unity";

        static void Open()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) Assert.Ignore("the scene is not built");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("a scene with changes is open");
            EditorSceneManager.OpenScene(ScenePath);
        }

        static void Press(VisualElement root, string row)
        {
            var button = root.Q<Button>(row);
            Assert.That(button, Is.Not.Null, row);
            using var e = new NavigationSubmitEvent { target = button };
            button.SendEvent(e);
        }

        static bool Shown(VisualElement root, string part) => root.Q(part).resolvedStyle.display == DisplayStyle.Flex;

        /// <summary>What a player does when it is started with <c>-graphCheck</c>; about half a minute.</summary>
        [UnityTest, Category("SoundLive")]
        public IEnumerator EveryGraphIsHeard()
        {
            Open();
            var edited = Object.FindAnyObjectByType<GraphPlay>();
            edited.synth.captureBlocks = edited.effect.captureBlocks = GraphPlayCheck.Blocks;
            yield return new EnterPlayMode();
            var scene = Object.FindAnyObjectByType<GraphPlay>();
            var check = scene.gameObject.AddComponent<GraphPlayCheck>();
            check.StartCoroutine(check.Run(scene));
            float start = Time.realtimeSinceStartup;
            while (!check.Finished && Time.realtimeSinceStartup - start < 90f) yield return null;
            bool finished = check.Finished;
            string[] lines = check.Result.lines.Select(GraphPlayCheck.Text).ToArray();
            string[] failed = check.Result.lines.Where(l => l.failure.Length > 0).Select(GraphPlayCheck.Text).ToArray();
            int patched = check.Result.lines.Count(l => !string.IsNullOrEmpty(l.patch));
            yield return new ExitPlayMode();
            EditorSceneManager.OpenScene(ScenePath);
            Directory.CreateDirectory("Temp/SoundGraph");
            File.WriteAllLines("Temp/SoundGraph/m13_list.txt", lines);
            Assert.That(finished, Is.True, "it did not finish");
            Assert.That(lines.Length, Is.EqualTo(13));
            Assert.That(patched, Is.EqualTo(12), "each factory graph has patches");
            Assert.That(failed, Is.Empty);
        }

        [UnityTest, Category("SoundLive")]
        public IEnumerator EachKindHasItsControls()
        {
            Open();
            yield return new EnterPlayMode();
            for (int i = 0; i < 20; i++) yield return null;
            var scene = Object.FindAnyObjectByType<GraphPlay>();
            SoundGraphPanel panel = scene.panel;
            VisualElement root = panel.Root;
            (bool, bool, bool, string) Now() => (Shown(root, "keyboardArea"), Shown(root, SoundGraphPad.AreaName), Shown(root, "effectSources"), scene.Current.name);

            Press(root, "Touch Fm");
            for (int i = 0; i < 3; i++) yield return null;
            var instrument = Now();
            bool next = panel.PresetBar.Presets.Next();
            string patch = panel.PresetBar.Presets.CurrentName;

            Press(root, "Slow Network");
            for (int i = 0; i < 3; i++) yield return null;
            var drone = Now();
            string left = panel.PresetBar.Presets.CurrentName;
            int across = panel.Pad.Across, up = panel.Pad.Up;
            // A finger at three quarters across and a quarter up.
            panel.Pad.Pad.Press(1, new Vector2(panel.Pad.Pad.contentRect.width * 0.75f, panel.Pad.Pad.contentRect.height * 0.75f));
            yield return null;
            var host = scene.synth.Host;
            Vector2 at = new Vector2(host.Table[across].ToNormalised(host.Target(across)), host.Table[up].ToNormalised(host.Target(up)));
            panel.Pad.Pad.Release(1);

            Press(root, "Spiral Shift");
            for (int i = 0; i < 3; i++) yield return null;
            var effect = Now();
            bool onLoop = scene.OnLoop && scene.synth.Source.isPlaying;
            Press(root, "The instrument");
            yield return null;
            bool onInstrument = !scene.OnLoop && scene.synth.Source.isPlaying;
            // The drone chosen before plays under the effect now.
            for (float start = Time.realtimeSinceStartup; Time.realtimeSinceStartup - start < 1f;) yield return null;
            long cursor = 0;
            scene.effect.ReadPeaks(ref cursor, out _, out _, out _);
            float through = 0f;
            for (float start = Time.realtimeSinceStartup; Time.realtimeSinceStartup - start < 0.5f;)
            {
                yield return null;
                if (scene.effect.ReadPeaks(ref cursor, out float l, out float r, out _)) through = Mathf.Max(through, l, r);
            }
            Press(root, "First Instrument");
            for (int i = 0; i < 3; i++) yield return null;
            var back = Now();
            string text = root.Q<Label>("graphText").text;
            yield return new ExitPlayMode();
            EditorSceneManager.OpenScene(ScenePath);

            Assert.That(instrument, Is.EqualTo((true, false, false, "TouchFm")));
            Assert.That(next && patch.Length > 0 && patch != "Init", Is.True, "a patch of the graph: " + patch);
            Assert.That(drone, Is.EqualTo((false, true, false, "SlowNetwork")));
            Assert.That(left, Is.EqualTo("Init"), "the patch of the graph before is not the next one's");
            Assert.That((across >= 0, up >= 0, across != up), Is.EqualTo((true, true, true)));
            Assert.That(at.x, Is.EqualTo(0.75f).Within(0.02f));
            Assert.That(at.y, Is.EqualTo(0.25f).Within(0.02f));
            Assert.That(effect, Is.EqualTo((false, true, true, "SpiralShift")));
            Assert.That((onLoop, onInstrument), Is.EqualTo((true, true)));
            Assert.That(through, Is.GreaterThan(GraphPlayCheck.Heard), "the instrument through the effect");
            Assert.That(back, Is.EqualTo((true, false, false, "FirstInstrument")));
            Assert.That(text, Is.Not.Empty);
        }
    }
}
