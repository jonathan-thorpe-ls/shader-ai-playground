// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4 plan §5.10, M2 and M4).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.TestTools;
using E = Sonosthesia.Sound.Engine.EffectChainParameters;
using Object = UnityEngine.Object;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using S = Sonosthesia.Sound.Engine.SemiModularParameters;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// The rest value under every shared parameter, and what pulls on it for a while (Virtual
    /// Instrument phase 4 plan §5.2), on the four instruments and the two hosts of effects.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class ContributionTests
    {
        static readonly Type[] Hosts =
        {
            typeof(SubtractiveSynthGenerator), typeof(WavetableSynthGenerator), typeof(SemiModularSynthGenerator), typeof(ResonatorGenerator),
            typeof(SoundEffects), typeof(SoundBus),
        };

        readonly List<GameObject> _objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
                if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        SynthHostBase Make(Type type, bool live = false)
        {
            var go = new GameObject(type.Name);
            _objects.Add(go);
            go.SetActive(false);
            if (type != typeof(SoundBus)) go.AddComponent<AudioSource>().playOnAwake = false;
            // An effect of an AudioSource has an instance only while something plays through it.
            if (live && type == typeof(SoundEffects)) go.AddComponent<SubtractiveSynthGenerator>();
            var host = (SynthHostBase)go.AddComponent(type);
            host.recordEvents = live;
            // Something in the slots, so that they have cells.
            if (host is SemiModularSynthGenerator semi)
            {
                semi.SetModule(0, ModuleType.Wave);
                semi.SetModule(3, ModuleType.Filter);
                semi.SetModule(S.FirstOutputSlot, ModuleType.Delay);
            }
            if (host is EffectHostBase effects)
            {
                effects.SetModule(0, ModuleType.Plate);
                effects.SetModule(1, ModuleType.Equaliser);
            }
            go.SetActive(true);
            return host;
        }

        static int[] Contributable(SynthHostBase h) => Enumerable.Range(0, h.SharedParameterCount).Where(h.CanContribute).ToArray();

        static ParamInfo Info(SynthHostBase h, int p)
        {
            Assert.That(h.TryGetSharedParameter(p, out ParamInfo info), Is.True);
            return info;
        }

        /// <summary>A value within the range that is not its default.</summary>
        static void SetRest(SynthHostBase h, int p, float v)
        {
            switch (h)
            {
                case NoteSynthGeneratorBase n: n.SetParameterIndex(p, v); break;
                case ResonatorGenerator r: r.SetParameter((ResonatorParam)p, v); break;
                case EffectHostBase e: e.SetParameter(p, v); break;
            }
        }

        [Test] // Virtual Instrument phase 4, M2
        public void EveryParameterMovesUnderAContributionAndRestsExactlyWithoutOne([ValueSource(nameof(Hosts))] Type type)
        {
            SynthHostBase h = Make(type);
            int[] all = Contributable(h);
            Assert.That(all.Length, Is.GreaterThan(4));
            foreach (int p in all)
            {
                ParamInfo info = Info(h, p);
                SetRest(h, p, info.FromNormalised(0.37f));
                float rest = h.GetRest(p);
                bool own = h.ContributesInOwnUnit(p);
                float amount = own ? 0.25f * (info.spec.max - info.spec.min) : 0.25f;
                foreach (float sign in new[] { 1f, -1f })
                {
                    Assert.That(h.StreamContribution(p, sign * amount), Is.True, info.id);
                    float v = h.GetSoundingValue(p);
                    Assert.That(sign * (v - rest), Is.GreaterThan(0f), info.id);
                    if (own) Assert.That(v - rest, Is.EqualTo(sign * amount).Within(1e-3f * (info.spec.max - info.spec.min)), info.id);
                    else Assert.That(info.ToNormalised(v), Is.EqualTo(info.ToNormalised(rest) + sign * amount).Within(2e-3f), info.id);
                    Assert.That(h.GetRest(p), Is.EqualTo(rest), info.id + ": the rest stays");
                }
                h.StreamContribution(p, 1e6f);
                Assert.That(h.GetSoundingValue(p), Is.EqualTo(info.spec.max), info.id + ": held in the range");
                h.StreamContribution(p, float.NaN);
                Assert.That(h.GetSoundingValue(p), Is.EqualTo(rest), info.id + ": no number is no contribution");
                h.StreamContribution(p, amount);
                h.StreamContribution(p, 0f);
                Assert.That(h.GetSoundingValue(p), Is.EqualTo(rest), info.id);
            }
        }

        [Test] // Virtual Instrument phase 4, D6
        public void SwitchesChoicesAndCountsTakeNone([ValueSource(nameof(Hosts))] Type type)
        {
            SynthHostBase h = Make(type);
            int refused = 0;
            for (int p = 0; p < h.SharedParameterCount; p++)
            {
                ParamInfo info = Info(h, p);
                if (info.kind == ParamKind.Continuous && info.steps == 0) continue;
                refused++;
                Assert.That(h.StreamContribution(p, 1f), Is.False, info.id);
                Assert.That(h.GetSoundingValue(p), Is.EqualTo(h.GetRest(p)), info.id);
            }
            Assert.That(refused, Is.GreaterThan(0));
            Assert.That(h.StreamContribution(-1, 1f), Is.False);
            Assert.That(h.StreamContribution(h.SharedParameterCount, 1f), Is.False);
        }

        [Test] // Virtual Instrument phase 4, rule 6
        public void APatchNeverHoldsAContribution([ValueSource(nameof(Hosts))] Type type)
        {
            SynthHostBase h = Make(type);
            string before = h.CapturePatch("Now").ToJson(), current = h.CurrentPatch.ToJson();
            int raised = 0;
            h.StoredParameterChanged += () => raised++;
            foreach (int p in Contributable(h)) h.StreamContribution(p, 0.3f);
            Assert.That(h.CapturePatch("Now").ToJson(), Is.EqualTo(before));
            Assert.That(h.CurrentPatch.ToJson(), Is.EqualTo(current));
            Assert.That(raised, Is.Zero, "no panel is told");
            h.ClearContributions();
            foreach (int p in Contributable(h))
            {
                Assert.That(h.GetContribution(p), Is.Zero);
                Assert.That(h.GetSoundingValue(p), Is.EqualTo(h.GetRest(p)));
            }
        }

        [Test] // Virtual Instrument phase 4, rule 6
        public void TwoPatchesRestAtTheirOwnValuesAndAContributionRidesOnEither([ValueSource(nameof(Hosts))] Type type)
        {
            SynthHostBase h = Make(type);
            int p = Contributable(h).First(k => Info(h, k).persist && !h.ContributesInOwnUnit(k));
            ParamInfo info = Info(h, p);
            float low = info.FromNormalised(0.2f), high = info.FromNormalised(0.6f);
            SetRest(h, p, low);
            SynthPatch a = h.CapturePatch("Low");
            SetRest(h, p, high);
            SynthPatch b = h.CapturePatch("High");
            h.ApplyPatch(a);
            float restA = h.GetRest(p);
            h.StreamContribution(p, 0.25f);
            Assert.That(info.ToNormalised(h.GetSoundingValue(p)), Is.EqualTo(0.45f).Within(1e-3f));
            int names = h.NamesVersion;
            h.ApplyPatch(b);
            Assert.That(h.NamesVersion, Is.GreaterThan(names), "names are read again");
            float restB = h.GetRest(p);
            Assert.That(restB, Is.EqualTo(high).Within(1e-4f * info.spec.max));
            Assert.That(info.ToNormalised(h.GetSoundingValue(p)), Is.EqualTo(0.85f).Within(1e-3f), "it rides on the second's");
            h.StreamContribution(p, 0f);
            Assert.That(h.GetSoundingValue(p), Is.EqualTo(restB), "and leaves the second's, not the first's");
            h.ApplyPatch(a);
            Assert.That(h.GetSoundingValue(p), Is.EqualTo(restA));
            // A patch that says nothing of it rests at the parameter's default.
            SynthPatch silent = h.CapturePatch("Silent");
            silent.entries.RemoveAll(e => e.id == info.id);
            h.ApplyPatch(silent);
            Assert.That(h.GetSoundingValue(p), Is.EqualTo(info.spec.defaultValue));
        }

        [Test] // Virtual Instrument phase 4, M2
        public void AKnobMovesTheRestUnderAContribution([ValueSource(nameof(Hosts))] Type type)
        {
            SynthHostBase h = Make(type);
            foreach (int p in Contributable(h))
            {
                ParamInfo info = Info(h, p);
                SetRest(h, p, info.FromNormalised(0.3f));
                h.StreamContribution(p, h.ContributesInOwnUnit(p) ? 0.1f * (info.spec.max - info.spec.min) : 0.1f);
                float under = h.GetSoundingValue(p);
                SetRest(h, p, info.FromNormalised(0.5f));
                Assert.That(h.GetSoundingValue(p), Is.GreaterThan(under), info.id);
                h.StreamContribution(p, 0f);
                Assert.That(h.GetSoundingValue(p), Is.EqualTo(h.GetRest(p)), info.id);
            }
        }

        [Test] // Virtual Instrument phase 4, M2
        public void AnotherModuleDropsWhatPulledOnTheCellsOfTheOne()
        {
            var semi = (SemiModularSynthGenerator)Make(typeof(SemiModularSynthGenerator));
            int cell = S.Cell(3, 0), mix = S.Of(3, S.Mix);
            Assert.That(semi.StreamContribution(cell, 0.3f) && semi.StreamContribution(mix, -0.3f), Is.True);
            semi.SetModule(3, ModuleType.Drive);
            Assert.That(semi.GetContribution(cell), Is.Zero);
            Assert.That(semi.GetContribution(mix), Is.EqualTo(-0.3f), "what the slot has beside its module stays");
            semi.StreamContribution(cell, 0.3f);
            semi.ApplyPatch(new SynthPatch { instrument = SynthPatch.SemiModularInstrument });
            Assert.That(semi.GetContribution(cell), Is.Zero, "a patch with another module there");
            foreach (Type type in new[] { typeof(SoundEffects), typeof(SoundBus) })
            {
                var effects = (EffectHostBase)Make(type);
                cell = E.Cell(0, 0);
                mix = E.Of(0, E.Mix);
                effects.StreamContribution(cell, 0.3f);
                effects.StreamContribution(mix, -0.3f);
                effects.SetModule(0, ModuleType.Delay);
                Assert.That((effects.GetContribution(cell), effects.GetContribution(mix)), Is.EqualTo((0f, -0.3f)));
            }
        }

        [Test] // Virtual Instrument phase 4, M2
        public void TheBendAddsToAHeldWheelInSemitones()
        {
            foreach (Type type in new[] { typeof(SubtractiveSynthGenerator), typeof(WavetableSynthGenerator), typeof(SemiModularSynthGenerator) })
            {
                var synth = (NoteSynthGeneratorBase)Make(type);
                if (synth is WavetableSynthGenerator w) w.SetParameter(W.BendRange, 12f);
                if (synth is SemiModularSynthGenerator m) m.SetParameter(S.BendRange, 12f);
                synth.SetPerformance(PerformanceControl.Bend, 0.5f, 12f);
                Assert.That(synth.TryGetSharedBend(out int p, out float perSemitone), Is.True);
                float held = synth.GetSoundingValue(p) / perSemitone;
                Assert.That(held, Is.EqualTo(6f).Within(1e-3f), type.Name);
                synth.StreamContribution(p, -2f * perSemitone);
                Assert.That(synth.GetSoundingValue(p) / perSemitone, Is.EqualTo(4f).Within(1e-3f), type.Name);
                synth.StreamContribution(p, 0f);
                Assert.That(synth.GetSoundingValue(p) / perSemitone, Is.EqualTo(held));
            }
            var none = (WavetableSynthGenerator)Make(typeof(WavetableSynthGenerator));
            none.SetParameter(W.BendRange, 0f);
            Assert.That(none.TryGetSharedBend(out _, out _), Is.False, "a patch whose bend goes nowhere");
        }

        [Test] // Virtual Instrument phase 4, M3
        public void MacrosAreSignedNamedAndInTheirOwnUnit()
        {
            foreach (Type type in Hosts)
            {
                SynthHostBase h = Make(type);
                int expected = h is SubtractiveSynthGenerator ? 4 : h is WavetableSynthGenerator || h is SemiModularSynthGenerator ? 8 : 0;
                Assert.That(h.MacroCount, Is.EqualTo(expected), type.Name);
                Assert.That(h.MacroParameter(expected), Is.EqualTo(-1), type.Name);
                for (int m = 0; m < expected; m++)
                {
                    ParamInfo info = Info(h, h.MacroParameter(m));
                    Assert.That((info.id, info.spec.min, info.spec.max, info.spec.defaultValue, info.Bipolar), Is.EqualTo(("Macro" + (m + 1), -1f, 1f, 0f, true)));
                    Assert.That(h.ContributesInOwnUnit(h.MacroParameter(m)), Is.True);
                    Assert.That(h.GetMacroName(m), Is.Null);
                }
            }
            var synth = (SubtractiveSynthGenerator)Make(typeof(SubtractiveSynthGenerator));
            int names = synth.NamesVersion;
            synth.SetMacroName(1, "grit");
            Assert.That(synth.NamesVersion, Is.GreaterThan(names));
            var other = (SubtractiveSynthGenerator)Make(typeof(SubtractiveSynthGenerator));
            other.ApplyPatch(SynthPatch.FromJson(synth.CapturePatch("Named").ToJson()));
            Assert.That(other.GetMacroName(1), Is.EqualTo("grit"), "the subtractive synth stores its names too");
            other.ApplyPatch(SynthPatch.CreateDefault());
            Assert.That(other.GetMacroName(1), Is.Null);
        }

        [Test] // Virtual Instrument phase 4, M4
        public void ANotesMacroIsRememberedBesideItsOffsets()
        {
            foreach (Type type in new[] { typeof(SubtractiveSynthGenerator), typeof(WavetableSynthGenerator), typeof(SemiModularSynthGenerator) })
            {
                var synth = (NoteSynthGeneratorBase)Make(type);
                Assert.That(synth.VoiceMacroDestination(synth.MacroCount), Is.Zero);
                synth.SetVoiceMacro(5, 2, 0.5f);
                synth.SetVoiceMacro(5, 1, -9f);
                synth.SetVoiceMacro(5, 99, 1f);
                Assert.That(synth.TryGetVoiceMacro(5, 2, out float a) && a == 0.5f, Is.True, type.Name);
                Assert.That(synth.TryGetVoiceMacro(5, 1, out a) && a == -VoiceMacros.Limit, Is.True, type.Name);
                Assert.That(synth.TryGetVoiceMacro(5, 0, out _), Is.False, type.Name);
                for (int d = 1; d <= synth.VoiceDestinationCount; d++) Assert.That(synth.TryGetVoiceOffset(5, d, out _), Is.False, "no destination took it");
            }
        }

        /// <summary>
        /// On live instances: what is sent under a contribution, the rest to the bit when it ends, a
        /// knob, a patch and another thread's setter under it, and a new instance that starts with it.
        /// </summary>
        [UnityTest, Category("SoundLive")] // Virtual Instrument phase 4, M2
        public IEnumerator LiveTheEngineIsSentTheSumThenTheRest()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var listener = new GameObject("Listener", typeof(AudioListener));
            _objects.Add(listener);
            var failures = new List<string>();
            foreach (Type type in Hosts)
            {
                SynthHostBase h = Make(type, true);
                float start = Time.realtimeSinceStartup;
                while (h.StreamFrame < 0 && Time.realtimeSinceStartup - start < 5f) yield return null;
                if (h.StreamFrame < 0)
                {
                    failures.Add(type.Name + ": no instance");
                    continue;
                }
                void Check(bool holds, string what)
                {
                    if (!holds) failures.Add(type.Name + ": " + what);
                }
                SynthEvent Last(int p) => h.RecordedEvents.LastOrDefault(e => e.parameter == p && (e.kind == SynthEventKind.RampParameter || e.kind == SynthEventKind.SetParameter));

                int done = 0;
                foreach (int p in Contributable(h))
                {
                    ParamInfo info = Info(h, p);
                    float rest = h.GetRest(p), amount = info.ToNormalised(rest) > 0.5f ? -0.2f : 0.2f;
                    if (h.ContributesInOwnUnit(p)) amount *= info.spec.max - info.spec.min;
                    h.StreamContribution(p, amount);
                    SynthEvent sent = Last(p);
                    Check(sent.kind == SynthEventKind.RampParameter && sent.value0 != rest && sent.value0 == h.GetSoundingValue(p), info.id + " under it");
                    h.StreamContribution(p, 0f);
                    Check(Last(p).value0 == rest, info.id + " after it");
                    if (++done % 40 == 0) yield return null;
                }
                int q = Contributable(h).First(k => Info(h, k).persist && !h.ContributesInOwnUnit(k));
                ParamInfo knob = Info(h, q);
                h.StreamContribution(q, 0.2f);
                SetRest(h, q, knob.FromNormalised(0.3f));
                Check(Mathf.Abs(knob.ToNormalised(Last(q).value0) - 0.5f) < 1e-3f, "a knob under it: " + Last(q).value0);
                if (h is NoteSynthGeneratorBase n)
                {
                    n.NotifyParameterIndexSet(q, knob.FromNormalised(0.4f));
                    Check(Mathf.Abs(knob.ToNormalised(Last(q).value0) - 0.6f) < 1e-3f, "another thread's setter under it: " + Last(q).value0);
                }
                SynthPatch patch = h.CapturePatch("Other");
                patch.SetEntry(knob.id, knob.FromNormalised(0.1f));
                h.ApplyPatch(patch);
                Check(Mathf.Abs(knob.ToNormalised(Last(q).value0) - 0.3f) < 1e-3f, "a patch under it: " + Last(q).value0);
                // A new instance starts with the sum, and nothing is sent for it.
                float sum = h.GetSoundingValue(q);
                IReadOnlyList<float> initial = null;
                h.gameObject.SetActive(false);
                yield return null;
                h.gameObject.SetActive(true);
                yield return null;
                if (h is SubtractiveSynthGenerator a) initial = a.InitialValues;
                if (h is WavetableSynthGenerator b) initial = b.InitialValues;
                if (h is ResonatorGenerator c) initial = c.InitialValues;
                if (initial != null) Check(initial[q] == sum, "a new instance: " + initial[q] + " for " + sum);
                h.StreamContribution(q, 0f);
                Check(h.GetSoundingValue(q) == h.GetRest(q), "back at rest on it");
                Object.Destroy(h.gameObject);
                yield return null;
            }
            yield return new ExitPlayMode();
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }
    }
}
