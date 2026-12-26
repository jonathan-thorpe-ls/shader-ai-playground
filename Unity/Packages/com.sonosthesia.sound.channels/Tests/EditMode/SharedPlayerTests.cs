using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using F = Sonosthesia.Sound.Channels.SoundSharedSchema.Fields;

namespace Sonosthesia.Sound.Channels.Tests
{
    /// <summary>
    /// The shared schema and the shared player (Virtual Instrument phase 4 plan §5.6, M8): streams
    /// that add up on every kind of host, cancel, fade and leave nothing behind.
    /// </summary>
    public sealed class SharedPlayerTests : SoundChannelFixture
    {
        private SharedPlayer _player;
        private ChannelWriter _writer;

        private void Build(SynthHostBase host, string extras = "", float fadeIn = 0f, float fadeOut = 0f, int maximum = 256)
        {
            MakeHub(Row(Shared, extras, 8, maximum, schema: SoundSharedSchema.Name));
            _player = Add<SharedPlayer>("player");
            _player.Configure(Shared, host, fadeIn, fadeOut);
            Enable(_player);
            _player.Refresh();
            _writer = Writer(Shared);
            Hub.ManualTime = Now + Frame;
        }

        private static int MacroOf(SynthHostBase host, string word) => host.MacroParameter(SoundWords.Find(word, host.MacroCount, host.GetMacroName));

        private static float[] Sounding(SynthHostBase host) => Enumerable.Range(0, host.SharedParameterCount).Select(host.GetSoundingValue).ToArray();
        private static float[] Rests(SynthHostBase host) => Enumerable.Range(0, host.SharedParameterCount).Select(host.GetRest).ToArray();

        private SoundEffects Chain(params ModuleType[] modules)
        {
            SoundEffects effects = Host<SoundEffects>();
            for (int i = 0; i < modules.Length; i++) effects.SetModule(i, modules[i]);
            return effects;
        }

        private SynthHostBase MakeHost(string kind) => kind switch
        {
            "Subtractive" => Host<SubtractiveSynthGenerator>("SlowPad"),
            "SubtractiveWithReverb" => Host<SubtractiveSynthGenerator>("WidePad"),
            "Wavetable" => Host<WavetableSynthGenerator>("Wavetable/GlassLead"),
            "SemiModular" => Host<SemiModularSynthGenerator>("SemiModular/FarHarbour"),
            "Resonator" => Host<ResonatorGenerator>("BrightChime"),
            "SoundBus" => Bus(),
            _ => Chain(ModuleType.Equaliser, ModuleType.Phaser, ModuleType.CombBank, ModuleType.Reverb),
        };

        private SoundBus Bus()
        {
            SoundBus bus = Host<SoundBus>();
            bus.SetModule(0, ModuleType.Equaliser);
            bus.SetModule(1, ModuleType.Plate);
            // A bus starts a module fully wet, where nothing can be added.
            bus.SetMix(1, 0.5f);
            return bus;
        }

        // ------------------------------------------------------------------ names

        [TestCase("Subtractive", "grit,body,space")]
        [TestCase("SubtractiveWithReverb", "grit,body")]
        [TestCase("Resonator", "bend,motion,air")]
        [TestCase("SoundEffects", "bend,grit,air")]
        [TestCase("SoundBus", "bend,grit,motion,air")]
        public void WhatASimpleHostLacksIsThePlansTable(string kind, string lacks)
        {
            Build(MakeHost(kind));
            Assert.That(_player.Problems, Is.Empty);
            Assert.That(string.Join(",", _player.Lacks.Select(l => l.Split('\'')[1])), Is.EqualTo(lacks), string.Join(" ", _player.Lacks));
        }

        [Test]
        public void EveryFactoryPatchOffersItsWords([Values("Wavetable", "SemiModular")] string folder)
        {
            NoteSynthGeneratorBase synth = folder == "Wavetable" ? Host<WavetableSynthGenerator>() : (NoteSynthGeneratorBase)Host<SemiModularSynthGenerator>();
            Build(synth);
            foreach (string file in Files(folder))
            {
                synth.ApplyPatch(Load(file));
                Assert.That(_player.Problems, Is.Empty, file);
                IEnumerable<string> missing = SoundWords.All.Where(w => SoundWords.Find(w, synth.MacroCount, synth.GetMacroName) < 0);
                Assert.That(_player.Lacks.Select(l => l.Split('\'')[1]), Is.EquivalentTo(missing), file);
            }
        }

        [Test]
        public void AWordOnAnEffectThatIsSwitchedOffIsSaidAndComesBackWithTheSwitch()
        {
            SoundEffects effects = Chain(ModuleType.Equaliser, ModuleType.Reverb);
            effects.SetSlotOn(1, false);
            Build(effects);
            Assert.That(_player.Lacks.Any(l => l.StartsWith("'space'", StringComparison.Ordinal) && l.Contains("switched off")), Is.True, string.Join(" ", _player.Lacks));
            int mix = EffectChainParameters.Of(1, EffectChainParameters.Mix);
            effects.SetMix(1, 0.5f);
            Begin(_writer, (SoundWords.Space, 1f));
            NextFrame();
            Assert.That(effects.GetContribution(mix), Is.EqualTo(0f));
            effects.SetSlotOn(1, true);
            NextFrame();
            Assert.That(effects.GetContribution(mix), Is.EqualTo(0.25f), "the player saw the switch");
        }

        [Test]
        public void AnAddedFieldIsAParameterWithItsDotWrittenAsALine()
        {
            SemiModularSynthGenerator synth = Host<SemiModularSynthGenerator>("SemiModular/BurningField");
            Build(synth, "O2_Decay, O2_Sparkle, VoiceMode, O1_Mix");
            Assert.That(_player.Problems.Count, Is.EqualTo(2), string.Join(" ", _player.Problems));
            Assert.That(_player.Problems[0], Does.Contain("O2_Sparkle"));
            Assert.That(_player.Problems[1], Does.Contain("VoiceMode").And.Contain("nothing can pull"));
            Begin(_writer, ("O2_Decay", 0.2f));
            NextFrame();
            Assert.That(synth.GetContribution(synth.FindSharedParameter("O2.Decay")), Is.EqualTo(0.2f));
            // Another module in the slot: the field names nothing any more.
            synth.ApplyPatch(Load("SemiModular/BellJar"));
            int problems = _player.Problems.Count;
            bool decays = synth.FindSharedParameter("O2.Decay") >= 0;
            Assert.That(problems, Is.EqualTo(decays ? 2 : 3));
        }

        // ------------------------------------------------------------------ sums

        [Test]
        public void EveryFieldMovesEveryHostAndLeavesNothingBehind(
            [Values("Subtractive", "Wavetable", "SemiModular", "Resonator", "SoundEffects", "SoundBus")] string kind)
        {
            SynthHostBase host = MakeHost(kind);
            Build(host);
            float[] rest = Rests(host);
            string patch = host.CapturePatch("same").ToJson();
            HashSet<string> lacks = _player.Lacks.Select(l => l.Split('\'')[1]).ToHashSet();
            foreach (ChannelField field in SoundSharedSchema.Schema.Fields)
            {
                foreach (float value in new[] { 0.5f, -0.5f })
                {
                    StreamId id = Begin(_writer, (field.Name, value));
                    NextFrame();
                    int moved = Enumerable.Range(0, rest.Length).Count(p => host.GetContribution(p) != 0f);
                    Assert.That(moved > 0, Is.EqualTo(!lacks.Contains(field.Name)), $"{kind} {field.Name} {value}");
                    Assert.That(host.CapturePatch("same").ToJson(), Is.EqualTo(patch), "no patch holds a contribution");
                    _writer.End(id);
                    NextFrame();
                    Assert.That(Sounding(host), Is.EqualTo(rest), $"{kind} {field.Name}: at rest again, to the bit");
                }
            }
        }

        [Test]
        public void OppositePullsCancelAndThreeBeatOne()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth);
            int bright = MacroOf(synth, SoundWords.Brightness);
            Begin(_writer, (SoundWords.Brightness, 0.6f));
            StreamId against = Begin(_writer, (SoundWords.Brightness, -0.6f));
            NextFrame();
            Assert.That(synth.GetContribution(bright), Is.EqualTo(0f));
            Begin(_writer, (SoundWords.Brightness, 0.25f));
            Begin(_writer, (SoundWords.Brightness, 0.25f));
            NextFrame();
            Assert.That(synth.GetContribution(bright), Is.EqualTo(0.5f).Within(1e-6f));
            _writer.End(against);
            NextFrame();
            Assert.That(synth.GetContribution(bright), Is.EqualTo(1.1f).Within(1e-6f), "the sum is not held");
            Assert.That(synth.GetSoundingValue(bright), Is.EqualTo(1f), "what sounds is");
        }

        [Test]
        public void AHundredStreamsAddUpInAnyOrderAndUnwindAtOnce()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth);
            int bright = MacroOf(synth, SoundWords.Brightness);
            var random = new System.Random(7);
            float[] values = Enumerable.Range(0, 100).Select(_ => (float)(random.NextDouble() * 0.2)).ToArray();
            List<StreamId> ids = values.Select(v => Begin(_writer, (SoundWords.Brightness, v))).ToList();
            NextFrame();
            Assert.That(synth.GetContribution(bright), Is.EqualTo(values.Sum()).Within(1e-4f));
            Assert.That(synth.GetSoundingValue(bright), Is.EqualTo(1f), "far outside the range");
            for (int i = 0; i < 99; i++) _writer.End(ids[i * 37 % 100]);
            NextFrame();
            int left = 99 * 37 % 100;
            Assert.That(synth.GetSoundingValue(bright), Is.EqualTo(synth.GetRest(bright) + values[left]).Within(1e-5f), "no wind-up: it is back in the range in the same step");
        }

        [Test]
        public void AKnobAndANewPatchMoveTheRestUnderAHeldPull()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth);
            Begin(_writer, (SoundWords.Brightness, 0.4f), (F.Level, -6f));
            NextFrame();
            int bright = MacroOf(synth, SoundWords.Brightness), gain = (int)WavetableParam.MasterGainDb;
            Assert.That(synth.GetSoundingValue(gain), Is.EqualTo(synth.GetRest(gain) - 6f).Within(1e-4f), "decibels");
            synth.SetParameterIndex(bright, 0.2f);
            NextFrame();
            Assert.That(synth.GetSoundingValue(bright), Is.EqualTo(0.6f).Within(1e-6f));
            synth.ApplyPatch(Load("Wavetable/BitPluck"));
            NextFrame();
            int now = MacroOf(synth, SoundWords.Brightness);
            Assert.That(synth.GetSoundingValue(now), Is.EqualTo(synth.GetRest(now) + 0.4f).Within(1e-6f), "the word, wherever the new patch has it");
            for (int m = 0; m < synth.MacroCount; m++)
                if (synth.MacroParameter(m) != now) Assert.That(synth.GetContribution(synth.MacroParameter(m)), Is.EqualTo(0f), $"macro {m + 1}");
        }

        [Test]
        public void ABendIsInSemitonesWhateverThePatchsRange()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            synth.SetParameterIndex((int)WavetableParam.BendRange, 12f);
            Build(synth);
            Begin(_writer, (F.Bend, 3f));
            NextFrame();
            Assert.That(synth.GetSoundingValue((int)WavetableParam.PitchBend) * 12f, Is.EqualTo(3f).Within(1e-4f));
        }

        // ------------------------------------------------------------------ arrivals and departures

        [Test]
        public void AStreamFadesInAndOutAndItsTailLastsAsLong()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth, "", 0.05f, 0.5f);
            int bright = MacroOf(synth, SoundWords.Brightness);
            StreamId id = Begin(_writer, (SoundWords.Brightness, 1f));
            var values = new List<float>();
            for (int i = 0; i < 5; i++)
            {
                NextFrame();
                values.Add(synth.GetContribution(bright));
            }
            Assert.That(values, Is.Ordered);
            Assert.That(values[0], Is.LessThan(0.4f));
            Assert.That(values[4], Is.EqualTo(1f));
            _writer.End(id);
            values.Clear();
            for (int i = 0; i < 40; i++)
            {
                NextFrame();
                values.Add(synth.GetContribution(bright));
            }
            Assert.That(values, Is.Ordered.Descending);
            Assert.That(values[15], Is.EqualTo(0.5f).Within(0.04f), "half way after a quarter of a second");
            Assert.That(values[32], Is.EqualTo(0f));
            Assert.That(Channel(Shared).InUse, Is.EqualTo(0));
        }

        [Test]
        public void AShortStreamGoesFromWhereItHadCome()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth, "", 0.5f, 0.5f);
            int bright = MacroOf(synth, SoundWords.Brightness);
            StreamId id = Begin(_writer, (SoundWords.Brightness, 1f));
            Frames(6);
            float reached = synth.GetContribution(bright);
            _writer.End(id);
            NextFrame();
            Assert.That(synth.GetContribution(bright), Is.EqualTo(reached).Within(0.05f), "no jump to the full pull");
        }

        [Test]
        public void DisabledItLetsGoOfItsOwnAndOfNothingElse()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth);
            int cutoff = synth.FindSharedParameter("Filter1Cutoff");
            synth.StreamContribution(cutoff, 0.1f);
            Begin(_writer, (SoundWords.Brightness, 0.4f));
            NextFrame();
            _player.gameObject.SetActive(false);
            Assert.That(synth.GetContribution(MacroOf(synth, SoundWords.Brightness)), Is.EqualTo(0f));
            Assert.That(synth.GetContribution(cutoff), Is.EqualTo(0.1f), "another script's pull stays");
        }

        [Test]
        public void ASecondPlayerOnAHostWaitsForTheFirst()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth);
            SharedPlayer second = Add<SharedPlayer>("second");
            second.Configure(Shared, synth, 0f, 0f);
            Enable(second);
            Assert.That(_player.Runs, Is.True);
            Assert.That(second.Runs, Is.False);
            Assert.That(second.Problems.Single(), Does.Contain("'player'").And.Contain("Merge"));
            Begin(_writer, (SoundWords.Brightness, 0.4f));
            NextFrame();
            int bright = MacroOf(synth, SoundWords.Brightness);
            Assert.That(synth.GetContribution(bright), Is.EqualTo(0.4f), "once, not twice");
            _player.gameObject.SetActive(false);
            NextFrame();
            Assert.That(second.Runs, Is.True);
            Assert.That(second.Problems, Is.Empty);
            Assert.That(synth.GetContribution(bright), Is.EqualTo(0.4f), "it takes over");
        }

        [Test]
        public void AllocatesNothingPerStep()
        {
            Build(Host<WavetableSynthGenerator>("Wavetable/GlassLead"), "Osc1Position", 0.05f, 0.5f);
            for (int i = 0; i < 8; i++) Begin(_writer, (SoundWords.Brightness, 0.1f), (F.Bend, 0.1f), ("Osc1Position", 0.1f));
            double time = Now;
            Assert.That(SteadyBytes(ref time), Is.EqualTo(0));
        }
    }
}
