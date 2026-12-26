// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M10).

using System.Collections;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Graph.Editor;
using Sonosthesia.Sound.Graph.UI;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.PlayTests
{
    /// <summary>The scene the window's Listen button plays: an instrument with its panel, then an effect given to it while it plays.</summary>
    public class GraphPlaySceneTests
    {
        const string ScenePath = "Assets/Scenes/Sound/Phase9/" + SoundGraphListen.SceneName + ".unity";

        static double Level(SynthHostBase host)
        {
            Assert.That(host.TryQuery(out SynthQuery q), Is.True, "no instance");
            return SignalAnalysis.Rms(LiveSynth.ReadStereo(q).left.Reverse().Take(9600).ToArray());
        }

        [UnityTest, Category("SoundLive")]
        public IEnumerator GraphPlayWorks()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) Assert.Ignore("the scene is not built");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("a scene with changes is open");
            EditorSceneManager.OpenScene(ScenePath);
            var synth = Object.FindAnyObjectByType<GraphSynthGenerator>();
            var effect = synth.GetComponent<SoundGraphEffect>();
            Assert.That((synth.graph != null, synth.tables != null, synth.samples != null, effect.enabled, synth.GetComponent<ComputerKeyboardInput>() != null), Is.EqualTo((true, true, true, false, true)));
            synth.captureFrames = effect.captureFrames = 48000 * 2;
            yield return new EnterPlayMode();
            synth = Object.FindAnyObjectByType<GraphSynthGenerator>();
            effect = synth.GetComponent<SoundGraphEffect>();
            var panel = Object.FindAnyObjectByType<SoundGraphPanel>();
            yield return LiveSynth.WaitRealtime(0.5f);
            synth.NoteOn(50f, 0.8f);
            yield return LiveSynth.WaitRealtime(0.4f);
            double played = Level(synth);
            bool keys = panel.Root.Q("keyboardArea").resolvedStyle.display == DisplayStyle.Flex, bound = panel.Binding != null;

            // Nothing passes this effect: the instrument plays on, and is not heard.
            SoundGraphAsset mute = SoundGraphAsset.Create(HostGraphs.Gain(0f));
            bool given = SoundGraphListen.GiveTo(mute, SoundGraphKind.Effect);
            yield return LiveSynth.WaitRealtime(0.5f);
            double through = Level(effect), under = Level(synth);
            bool shown = panel.source == effect, noKeys = panel.Root.Q("keyboardArea").resolvedStyle.display == DisplayStyle.None;

            // Back to an instrument: the effect lets the sound pass again.
            SoundGraphListen.GiveTo(SoundGraphAsset.Create(HostGraphs.Instrument()), SoundGraphKind.Instrument);
            yield return LiveSynth.WaitRealtime(0.5f);
            double again = Level(effect);
            long late = synth.TryQuery(out SynthQuery query) ? query.latest.eventsLate : -1;
            yield return new ExitPlayMode();
            // The capture above was set on the scene, which is left as it was saved.
            EditorSceneManager.OpenScene(ScenePath);

            Debug.Log($"P9M10 GraphPlay: played {played:E2}, through a mute {through:E2} from {under:E2}, again {again:E2}; late {late}");
            Assert.That((keys, bound, given, shown, noKeys), Is.EqualTo((true, true, true, true, true)));
            Assert.That(played, Is.GreaterThan(1e-3));
            Assert.That(under, Is.GreaterThan(1e-3));
            Assert.That(through, Is.LessThan(1e-6));
            Assert.That(again, Is.GreaterThan(1e-4));
            Assert.That(late, Is.Zero);
        }
    }
}
