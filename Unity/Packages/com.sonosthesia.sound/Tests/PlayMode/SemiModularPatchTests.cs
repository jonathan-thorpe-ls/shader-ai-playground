// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8, M13).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using P = Sonosthesia.Sound.Engine.SemiModularParameters;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>How the semi-modular instrument is stored and described (phase 8, M13), with no instance.</summary>
    public class SemiModularPatchTests
    {
        readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void Clean()
        {
            foreach (Object o in _made) Object.DestroyImmediate(o);
            _made.Clear();
        }

        SemiModularSynthGenerator Make(bool sets = true)
        {
            var go = new GameObject("Semi-Modular");
            _made.Add(go);
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<SemiModularSynthGenerator>();
            synth.playOnEnable = false;
            if (sets) synth.tables = WavetableHostTests.FactorySet("Basics", "Vowels", "Bell");
            return synth;
        }

        static int Slot(string name) => SemiModularPatches.SlotNamed(name);

        [Test]
        public void EveryModuleInEverySlotHasNamesOfItsOwn()
        {
            for (int s = 0; s < P.Slots; s++)
                for (int m = 0; m < P.ModuleCount(P.KindOf(s)); m++)
                {
                    float[] values = SemiModularPatches.Defaults();
                    ModuleType module = P.ModuleAt(P.KindOf(s), m);
                    SemiModularPatches.SetModule(values, s, module);
                    ParamTable table = null;
                    Assert.DoesNotThrow(() => table = SemiModularPatches.Table(SemiModularPatches.ModulesIn(values)), $"{SemiModularPatches.SlotName(s)} {module}: a name twice");
                    int cells = ModuleInfo.Of(module).cells.Count;
                    for (int k = 0; k < cells; k++)
                    {
                        ParamInfo i = table[P.Cell(s, k)];
                        Assert.That(i.persist && i.label != "" && i.spec.max > i.spec.min, Is.True, i.id);
                        if (i.kind == ParamKind.Choice) Assert.That(i.choices.Length, Is.EqualTo((int)i.spec.max + 1), i.id);
                    }
                }
        }

        [Test]
        public void DestinationsAreNamedAfterTheModules()
        {
            var modules = new ModuleType[P.Slots];
            modules[0] = ModuleType.Fm;
            modules[Slot("A1")] = ModuleType.Filter;
            modules[Slot("O2")] = ModuleType.Reverb;
            string[] names = SemiModularPatches.Table(modules)[P.Route1 + 2].choices;
            Assert.That(names.Length, Is.EqualTo(P.DestinationCount));
            Assert.That(names[(int)SemiModularDestination.ACell1], Is.EqualTo("A Index"));
            Assert.That(names[(int)SemiModularDestination.A1Cell1], Is.EqualTo("A1 Cutoff"));
            Assert.That(names[(int)SemiModularDestination.A2Cell1], Is.EqualTo("A2 -"));
            Assert.That(names[(int)SemiModularDestination.O2Mix], Is.EqualTo("O2 Mix"));
            Assert.That(names[(int)SemiModularDestination.PanB], Is.EqualTo("B Pan"));
            Assert.That(names[(int)SemiModularDestination.Pitch], Is.EqualTo("Pitch"));
            Assert.That(names[(int)SemiModularDestination.Modulator2Rate], Is.EqualTo("Modulator 2 Rate"));
            Assert.That(names.Take(P.VoiceDestinations).Where(n => !n.EndsWith("-")).GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key), Is.Empty);
        }

        [Test]
        public void APatchComesBackFromItsText()
        {
            SemiModularSynthGenerator synth = Make();
            synth.SetModule(Slot("B"), ModuleType.Fm);
            synth.SetModule(Slot("A1"), ModuleType.Filter);
            synth.SetModule(Slot("O1"), ModuleType.Echoes);
            Assert.That(synth.TrySetParameter("B.Table", 2) && synth.TrySetParameter("A1.Cutoff", 777) && synth.TrySetParameter("O1.Feedback", 0.4f) && synth.TrySetParameter("Macro3", 0.3f), Is.True);
            synth.SetParameter(P.Route(4), (float)SemiModularSource.Velocity);
            synth.SetParameter(P.Route(4) + 2, (float)SemiModularDestination.A1Cell1);
            synth.SetParameter(P.Route(4) + 3, 0.5f);
            synth.SetParameter(P.PitchBend, 0.5f);
            synth.SetMacroName(2, "Glow");
            EnvelopeShape shape = EnvelopeShape.Default();
            shape.beats = true;
            shape.retriggerBeats = 2;
            shape.SetPoint(1, 3f, 0.9f, 0.4f);
            unsafe
            {
                shape.timeMacro[1] = 3;
                shape.timeAmount[1] = -0.5f;
            }
            synth.SetEnvelope(4, shape);
            string json = synth.CapturePatch("Kept").ToJson();

            SemiModularSynthGenerator other = Make();
            // Another order of the same tables: they are found by name.
            other.tables = WavetableHostTests.FactorySet("Bell", "Basics");
            Assert.That(other.ApplyPatch(SynthPatch.FromJson(json)), Is.True);
            Assert.That(other.ModuleIn(Slot("B")), Is.EqualTo(ModuleType.Fm));
            Assert.That(other.GetParameterTarget(other.Find("B.Table")), Is.Zero);
            Assert.That(other.GetParameterTarget(other.Find("A1.Cutoff")), Is.EqualTo(777));
            Assert.That(other.GetParameterTarget(other.Find("O1.Feedback")), Is.EqualTo(0.4f));
            Assert.That(other.GetParameterTarget(other.Find("Route5Amount")), Is.EqualTo(0.5f));
            Assert.That(other.GetParameterTarget(P.PitchBend), Is.Zero, "a bend is not stored");
            Assert.That(other.GetMacroName(2), Is.EqualTo("Glow"));
            EnvelopeShape back = other.GetEnvelope(4);
            unsafe
            {
                Assert.That((back.beats, back.retriggerBeats, back.time[1], back.curve[1], back.timeMacro[1], back.timeAmount[1]), Is.EqualTo((true, 2f, 3f, 0.4f, (byte)3, -0.5f)));
            }
            string again = other.CapturePatch("Kept").ToJson();
            other.tables = synth.tables;
            other.ApplyPatch(SynthPatch.FromJson(again));
            Assert.That(other.CapturePatch("Kept").ToJson(), Is.EqualTo(json), "nothing is lost on the way there and back");
        }

        [Test]
        public void ThePatchOfTheComponentFollowsWhatIsSet()
        {
            SemiModularSynthGenerator synth = Make();
            synth.SetModule(0, ModuleType.Off);
            synth.SetModule(Slot("A1"), ModuleType.Filter);
            synth.TrySetParameter("A1.Cutoff", 500);
            synth.SetModule(Slot("A1"), ModuleType.Comb);
            SynthPatch patch = synth.CurrentPatch;
            Assert.That(patch.entries.Any(e => e.id == "A1.Cutoff"), Is.False, "the module that went took its values with it");
            Assert.That(patch.entries.Any(e => e.id == "A1.Feedback"), Is.True);
            float[] values = SemiModularPatches.Resolve(patch, synth.tables, null, out _, out int unknown, out _);
            Assert.That(unknown, Is.Zero);
            Assert.That(SemiModularPatches.ModuleIn(values, 0), Is.EqualTo(ModuleType.Off), "a silent first channel is written down");
            for (int p = 0; p < values.Length; p++) Assert.That(values[p], Is.EqualTo(synth.GetParameterTarget(p)), synth.ParameterTable[p].id);
        }

        [Test]
        public void WhatAPatchNamesInVainIsCountedOrKept()
        {
            var patch = new SynthPatch { instrument = SynthPatch.SemiModularInstrument, name = "Odd" };
            patch.SetText("A", "Reverb"); // no source
            patch.SetText("A1", "Zither");
            patch.SetText("B", "Wave");
            patch.SetText("B.Table", "Lost");
            patch.SetEntry("A1.Cutoff", 1);
            SemiModularPatches.Resolve(patch, null, null, out _, out int unknown, out string missing);
            Assert.That((unknown, missing), Is.EqualTo((3, "Lost")));
            SemiModularSynthGenerator synth = Make(false);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Lost"));
            Assert.That(synth.ApplyPatch(patch), Is.True);
            Assert.That(synth.CapturePatch("x").TryGetText("B.Table", out string kept) && kept == "Lost", Is.True, "with no tables the name stays");
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("wavetable synth"));
            Assert.That(synth.ApplyPatch(SynthPatch.CreateWavetableDefault()), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => synth.SetModule(0, ModuleType.Reverb));
        }

        [Test]
        public void TheTableOfParametersIsMadeAgainWithAModule()
        {
            SemiModularSynthGenerator synth = Make();
            var told = new List<int>();
            synth.ModuleChanged += told.Add;
            ParamTable before = synth.ParameterTable;
            Assert.That(synth.MapPerformance(PerformanceControl.Brightness, 500, 2, out _, out _), Is.False, "no filter, no brightness");
            synth.SetParameterIndex(P.Of(Slot("C1"), P.Type), P.IndexOf(SlotKind.Insert, ModuleType.Ladder));
            Assert.That(told, Is.EqualTo(new[] { Slot("C1") }));
            Assert.That(synth.ParameterTable, Is.Not.SameAs(before));
            Assert.That(synth.ParameterTable[P.Cell(Slot("C1"), 0)].id, Is.EqualTo("C1.Cutoff"));
            Assert.That(synth.MapPerformance(PerformanceControl.Brightness, 500, 2, out int p, out float v), Is.True);
            Assert.That((p, v), Is.EqualTo((P.Cell(Slot("C1"), 0), 500f)));
            Assert.That(synth.VoiceDestination(ModDestination.Cutoff), Is.EqualTo((int)SemiModularDestination.C1Cell1));
        }

        [Test]
        public void EarlierPatchesHaveNoEnvelopes()
        {
            SynthPatch old = SynthPatch.FromJson("{\"name\":\"Old\",\"formatVersion\":1,\"entries\":[],\"instrument\":\"Wavetable\"}");
            Assert.That(old.envelopes, Is.Not.Null.And.Empty);
            Assert.That(old.Clone().envelopes, Is.Empty);
        }
    }
}
