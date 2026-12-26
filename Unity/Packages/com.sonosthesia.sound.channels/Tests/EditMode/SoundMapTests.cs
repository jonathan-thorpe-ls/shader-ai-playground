using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using F = Sonosthesia.Sound.Channels.SoundVoiceSchema.Fields;

namespace Sonosthesia.Sound.Channels.Tests
{
    /// <summary>
    /// The mapping and its operation (Virtual Instrument phase 4 plan §5.8, M9): rows, what is
    /// copied and what is not, everything a row can get wrong, and that a touch reaches both players in
    /// the step it is written in (spike S5).
    /// </summary>
    public sealed class SoundMapTests : SoundChannelFixture
    {
        private const string In = "in";
        private const string Input = "pitch:fixed, energy:fixed, brightness:fixed, pressure, spot:vector2, lift:final";

        private SoundMap _map;
        private ChannelWriter _writer;

        private SoundMapping Mapping(string output, params SoundMappingRow[] rows)
        {
            SoundMapping mapping = Keep(ScriptableObject.CreateInstance<SoundMapping>());
            mapping.Configure("", output, "", rows);
            return mapping;
        }

        private void Build(SoundMapping mapping, string input = Input, string output = SoundVoiceSchema.Name, string extras = "", string inputSchema = ChannelSchemas.EmptyName)
        {
            MakeHub(Row(In, input, schema: inputSchema), Row(Voices, extras, schema: output));
            _map = Add<SoundMap>("map");
            _map.Configure(In, Voices, mapping);
            Enable(_map);
            _writer = Writer(In);
            Hub.ManualTime = Now + Frame;
        }

        private StreamView Out => Only(Channel(Voices));

        // ------------------------------------------------------------------ rows

        [Test]
        public void ARowAddsNothingAtNeutralAndItsAmountsAtTheEnds()
        {
            SoundMappingRow row = new("x", 0f, 0.5f, 1f, "y", -2f, 4f);
            Assert.That(new[] { -1f, 0f, 0.25f, 0.5f, 0.75f, 1f, 9f }.Select(row.Amount), Is.EqualTo(new[] { -2f, -2f, -1f, 0f, 2f, 4f, 4f }));
            SoundMappingRow backwards = new("x", 1f, 0f, -1f, "y", 3f, 5f);
            Assert.That(new[] { 1f, 0f, -0.5f, -1f }.Select(backwards.Amount), Is.EqualTo(new[] { 3f, 0f, 2.5f, 5f }), "a range that falls");
            SoundMappingRow oneWay = new("x", "y", 2f);
            Assert.That(new[] { -1f, 0f, 0.5f, 1f }.Select(oneWay.Amount), Is.EqualTo(new[] { 0f, 0f, 1f, 2f }));
            Assert.That(oneWay.Amount(float.NaN), Is.EqualTo(0f));
            SoundMappingRow curved = new("x", 0f, 0f, 1f, "y", 0f, 2f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1f, 0.5f)));
            Assert.That(curved.Amount(1f), Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void ANeutralInputIsANeutralVoiceAndNoNameButThePitchIsCopied()
        {
            Build(Mapping(SoundVoiceSchema.Name, new SoundMappingRow("energy", 0f, 0.5f, 1f, F.Velocity, -0.5f, 0.3f)));
            Assert.That(_map.Problems, Is.Empty);
            StreamId id = Begin(_writer, ("pitch", 67f), ("energy", 0.5f), ("brightness", 0.5f));
            NextFrame();
            StreamView made = Out;
            foreach (ChannelField field in SoundVoiceSchema.Schema.Fields)
                Assert.That(Get(made, field.Name), Is.EqualTo(field.Name == F.Pitch ? 67f : SoundVoiceSchema.NeutralOf(field.Name)), field.Name);
            Assert.That(made.Parent, Is.EqualTo(id));
        }

        [Test]
        public void RowsOnOneFieldAddUpAndEachMomentWritesItsOwn()
        {
            Build(Mapping(SoundVoiceSchema.Name,
                new SoundMappingRow("energy", F.Level, 0.2f),
                new SoundMappingRow("pressure", F.Level, 0.5f),
                new SoundMappingRow("lift", F.Level, 0.1f),
                new SoundMappingRow("spot.y", -1f, 0f, 1f, F.Pan, -1f, 1f),
                new SoundMappingRow("energy", F.AttackTime, -1f),
                new SoundMappingRow("lift", F.ReleaseTime, 2f)));
            Assert.That(_map.Problems, Is.Empty);
            StreamId id = Begin(_writer, ("pitch", 60f), ("energy", 1f), ("pressure", 0.4f));
            NextFrame();
            Assert.That(Get(Out, F.Level), Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(Get(Out, F.AttackTime), Is.EqualTo(-1f));
            Set(_writer, id, ("pressure", 1f));
            _writer.Set(id, _writer.Channel.Schema.GetHandle("spot"), new Vector2(0.9f, -0.5f));
            NextFrame();
            Assert.That(Get(Out, F.Level), Is.EqualTo(0.7f).Within(1e-6f));
            Assert.That(Get(Out, F.Pan), Is.EqualTo(-0.5f));
            Set(_writer, id, ("lift", 1f));
            Channel(Voices).ExtendTail(Out.Id, 1);
            _writer.End(id);
            NextFrame();
            Assert.That(Get(Out, F.ReleaseTime), Is.EqualTo(2f));
            Assert.That(Get(Out, F.Level), Is.EqualTo(0.8f).Within(1e-6f), "what is known at the end counts from the end");
            Assert.That(Get(Out, F.Velocity), Is.EqualTo(SoundVoiceSchema.DefaultVelocity), "nothing maps it, and it is not 0");
        }

        [Test]
        public void APitchThatChangesBendsTheVoice()
        {
            Build(Mapping(SoundVoiceSchema.Name, new SoundMappingRow("bend", -12f, 0f, 12f, F.Bend, -12f, 12f)), "pitch, bend");
            StreamId id = Begin(_writer, ("pitch", 60f), ("bend", 0.5f));
            NextFrame();
            Assert.That(Get(Out, F.Bend), Is.EqualTo(0.5f));
            Set(_writer, id, ("pitch", 63f));
            NextFrame();
            Assert.That(Get(Out, F.Pitch), Is.EqualTo(60f), "fixed at the begin");
            Assert.That(Get(Out, F.Bend), Is.EqualTo(3.5f).Within(1e-5f), "its movement and the row together");
        }

        [Test]
        public void AVoiceWithoutAPitchTakesTheMapsAndASharedStreamHasNone()
        {
            Build(Mapping(SoundVoiceSchema.Name), "pressure");
            _map.Configure(In, Voices, _map.Mapping, 48f);
            Begin(_writer);
            NextFrame();
            Assert.That(Get(Out, F.Pitch), Is.EqualTo(48f));
            Build(Mapping(SoundSharedSchema.Name, new SoundMappingRow("pressure", SoundWords.Space, 0.5f)), "pitch, pressure", SoundSharedSchema.Name);
            StreamId id = Begin(_writer, ("pitch", 50f), ("pressure", 1f));
            NextFrame();
            Set(_writer, id, ("pitch", 80f));
            NextFrame();
            Assert.That(Get(Out, SoundWords.Space), Is.EqualTo(0.5f));
            Assert.That(Get(Out, SoundSharedSchema.Fields.Bend), Is.EqualTo(0f), "one note's glide does not bend them all");
            Assert.That(_map.Problems, Is.Empty);
        }

        [Test]
        public void WhatDoesNotFitIsSaidAndLeftOut()
        {
            Build(Mapping(SoundSharedSchema.Name,
                new SoundMappingRow("nothing", F.Level, 1f),
                new SoundMappingRow("spot", F.Level, 1f),
                new SoundMappingRow("spot.z", F.Level, 1f),
                new SoundMappingRow("pressure", F.AttackTime, 1f),
                new SoundMappingRow("lift", F.Velocity, 1f),
                new SoundMappingRow("energy", F.Pitch, 1f),
                new SoundMappingRow("energy", "Osc1Position", 1f),
                new SoundMappingRow("energy", 0f, 2f, 1f, F.Level, 0f, 1f),
                new SoundMappingRow("energy", 1f, 1f, 1f, F.Level, 0f, 1f),
                new SoundMappingRow("energy", F.Level, 0.25f)));
            string[] problems = _map.Problems.ToArray();
            string[] expected =
            {
                "written for 'soundShared'", "'nothing' is not a field", "name one component", "'z' is not a component", "still changing", "known at the end",
                "'bend' moves it", "added in the hub row", "Neutral lies between", "are the same",
            };
            Assert.That(problems.Length, Is.EqualTo(expected.Length), string.Join("\n", problems));
            for (int i = 0; i < expected.Length; i++) Assert.That(problems[i], Does.Contain(expected[i]));
            Begin(_writer, ("pitch", 60f), ("energy", 1f));
            NextFrame();
            Assert.That(Get(Out, F.Level), Is.EqualTo(0.25f), "the row that fits runs");
        }

        [Test]
        public void AnEditIsTakenWhileItRuns()
        {
            SoundMapping mapping = Mapping(SoundVoiceSchema.Name, new SoundMappingRow("pressure", F.Level, 0.2f));
            Build(mapping);
            Begin(_writer, ("pressure", 1f));
            NextFrame();
            mapping.Configure("", SoundVoiceSchema.Name, "", new SoundMappingRow("pressure", F.Level, 0.6f));
            Frames(2);
            Assert.That(Get(Out, F.Level), Is.EqualTo(0.6f).Within(1e-6f));
        }

        // ------------------------------------------------------------------ the default, and the whole chain

        [Test]
        public void TheAssetIsTheCodesMappingAndFitsANote()
        {
            SoundMapping asset = AssetDatabase.LoadAssetAtPath<SoundMapping>(SoundMappings.NoteToVoicePath);
            Assert.That(asset, Is.Not.Null, SoundMappings.NoteToVoicePath);
            Assert.That(EditorJsonUtility.ToJson(asset), Is.EqualTo(EditorJsonUtility.ToJson(Keep(SoundMappings.NoteToVoice()))));
            Build(asset, "", inputSchema: "note");
            Assert.That(_map.Problems, Is.Empty);
            StreamId id = Begin(_writer, ("pitch", 62f), ("velocity", 0.7f));
            NextFrame();
            foreach (ChannelField field in SoundVoiceSchema.Schema.Fields)
                Assert.That(Get(Out, field.Name), Is.EqualTo(field.Name == F.Pitch ? 62f : SoundVoiceSchema.NeutralOf(field.Name)).Within(1e-6f), field.Name);
            Set(_writer, id, ("bend", 2f), ("pressure", 1f), ("releaseVelocity", 0.5f));
            NextFrame();
            Assert.That(Get(Out, F.Bend), Is.EqualTo(2f).Within(1e-5f));
            Assert.That(Get(Out, SoundWords.Brightness), Is.EqualTo(0.6f).Within(1e-6f));
        }

        [Test]
        public void VelocityPassesThroughTheNoteMapping([Values(0f, 0.1f, 0.5f, 0.9f, 1f)] float velocity)
        {
            SoundMappingRow row = Keep(SoundMappings.NoteToVoice()).Rows[0];
            Assert.That(SoundVoiceSchema.DefaultVelocity + row.Amount(velocity), Is.EqualTo(velocity).Within(1e-6f));
        }

        [Test]
        public void OneTouchReachesBothPlayersInTheStepItIsWrittenIn()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            SoundBus bus = Host<SoundBus>();
            bus.SetModule(0, ModuleType.Reverb);
            bus.SetMix(0, 0.4f);
            MakeHub(Row(In, Input), Row(Voices, "", schema: SoundVoiceSchema.Name), Row(Shared, "", schema: SoundSharedSchema.Name));
            // The players first and the maps last, so that no order of components helps.
            VoicePlayer voices = Add<VoicePlayer>("voices");
            voices.Configure(Voices, synth);
            VoiceLog log = new();
            voices.TargetOverride = log;
            Enable(voices);
            SharedPlayer shared = Add<SharedPlayer>("shared");
            shared.Configure(Shared, bus, 0f, 0f);
            Enable(shared);
            SoundMap room = Add<SoundMap>("to shared");
            room.Configure(In, Shared, Mapping(SoundSharedSchema.Name, new SoundMappingRow("pressure", SoundWords.Space, 1f)));
            Enable(room);
            SoundMap voice = Add<SoundMap>("to voice");
            voice.Configure(In, Voices, Mapping(SoundVoiceSchema.Name, new SoundMappingRow("pressure", F.Level, 1f)));
            Enable(voice);
            NextFrame();
            ChannelWriter writer = Writer(In);
            StreamId id = Begin(writer, ("pitch", 70f), ("pressure", 0.4f));
            NextFrame();
            int mix = EffectChainParameters.Of(0, EffectChainParameters.Mix);
            Assert.That(log.Notes.Single().pitch, Is.EqualTo(70f), "played in the step of the touch");
            Assert.That(bus.GetContribution(mix), Is.EqualTo(0.1f).Within(1e-6f), "and the room moved in it");
            Set(writer, id, ("pressure", 1f));
            NextFrame();
            Assert.That(log.Sent(VoiceLog.Kind.Stream, (int)WavetableDestination.Level).Single(), Is.EqualTo(1f));
            Assert.That(bus.GetContribution(mix), Is.EqualTo(0.25f).Within(1e-6f));
            writer.End(id);
            NextFrame();
            Assert.That(log.Ends.Count, Is.EqualTo(1));
            Assert.That(bus.GetContribution(mix), Is.EqualTo(0f));
        }

        [Test]
        public void AllocatesNothingPerStep()
        {
            Build(Mapping(SoundVoiceSchema.Name, new SoundMappingRow("pressure", F.Level, 1f), new SoundMappingRow("spot.x", F.Pan, 1f)));
            for (int i = 0; i < 6; i++) Begin(_writer, ("pressure", 0.3f));
            double time = Now;
            Assert.That(SteadyBytes(ref time), Is.EqualTo(0));
        }
    }
}
