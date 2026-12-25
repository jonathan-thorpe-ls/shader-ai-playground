// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 8 plan §5.7, M7: the EffectBench scene's checks).

using System.Collections;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Demos.Tests
{
    public partial class SceneTests
    {
        [UnityTest, Category("SoundLive"), Timeout(180000)] // Phase 8, M7
        public IEnumerator EffectBenchWorks()
        {
            Open("EffectBench");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckEffectBench);
            yield return new ExitPlayMode();
            Close("EffectBench");
        }

        static IEnumerator CheckEffectBench()
        {
            var bench = Object.FindAnyObjectByType<EffectBench>();
            Assert.That(bench, Is.Not.Null, "no EffectBench");
            var effects = bench.effects;
            Assert.That(effects, Is.Not.Null, "no effects");
            Assert.That(effects.ModuleIn(0), Is.Not.EqualTo(ModuleType.Off), "the scene opens with an effect");
            Assert.That(bench.sources.Count, Is.EqualTo(6));
            var panel = bench.GetComponent<EffectsPanel>();
            VisualElement root = panel.Root;
            Assert.That(root, Is.Not.Null, "no panel");
            Assert.That(root.Query(className: "effect-bench__source").ToList().Count, Is.EqualTo(6), "a button for each source");
            Assert.That(root.panel.visualTree.Q(className: SceneMenu.MenuUssClassName).resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "the list of scenes is closed");

            // Every source is heard after the effects.
            long cursor = 0;
            for (int i = 0; i < bench.sources.Count; i++)
            {
                bench.Choose(i);
                Assert.That(bench.Current, Is.EqualTo(i));
                Assert.That(effects.Source.isPlaying, Is.True, bench.sources[i].label);
                float loudest = 0f;
                for (float t = 0f; t < 2.5f; t += 0.1f)
                {
                    yield return LiveSynth.WaitRealtime(0.1f);
                    if (effects.ReadPeaks(ref cursor, out float left, out float right, out _)) loudest = Mathf.Max(loudest, left, right);
                }
                Debug.Log($"P8M7 EffectBench {bench.sources[i].label}: peak {loudest:0.000}");
                Assert.That(loudest, Is.InRange(0.01f, 1.0001f), bench.sources[i].label);
            }

            // Every factory patch, chosen as its button does, while the track plays.
            bench.Choose(0);
            var presets = effects.GetComponents<SynthPresets>().Single(p => p.Generator == effects);
            Assert.That(presets.Library.Entries.Count, Is.GreaterThanOrEqualTo(12));
            for (int i = 0; i < 12; i++)
            {
                Assert.That(presets.Select(i), Is.True, "patch " + i);
                float loudest = 0f;
                for (float t = 0f; t < 1f; t += 0.1f)
                {
                    yield return LiveSynth.WaitRealtime(0.1f);
                    if (effects.ReadPeaks(ref cursor, out float left, out float right, out _)) loudest = Mathf.Max(loudest, left, right);
                }
                Assert.That(loudest, Is.InRange(0.01f, 1.0001f), presets.Library.Entries[i].name);
                Assert.That(PanelLayoutChecks.Problems(root, false), Is.Empty, presets.Library.Entries[i].name);
            }

            bench.Bypass = true;
            Assert.That(effects.enabled, Is.False);
            yield return LiveSynth.WaitRealtime(0.3f);
            bench.Bypass = false;
            Assert.That(effects.enabled, Is.True);
        }
    }
}
