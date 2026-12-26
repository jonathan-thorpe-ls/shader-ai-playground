using System.IO;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using F = Sonosthesia.Sound.Channels.SoundVoiceSchema.Fields;

namespace Sonosthesia.Sound.Channels.Tests
{
    /// <summary>
    /// What a scene needs to play a channel with one patch or several: the added fields of a
    /// mapping, a patch and its mapping exchanged together, and the voice of an input stream
    /// (Virtual Instrument Design §7, §8, §15.4).
    /// </summary>
    public sealed class SoundSwitchTests : SoundChannelFixture
    {
        private SoundMapping Mapping(params SoundMappingRow[] rows)
        {
            SoundMapping mapping = Keep(ScriptableObject.CreateInstance<SoundMapping>());
            mapping.Configure(SoundVoiceSchema.Name, SoundVoiceSchema.Name, "", rows);
            return mapping;
        }

        private TextAsset Patch(string path) => Keep(new TextAsset(File.ReadAllText(Patches + path + ".json")) { name = Path.GetFileName(path) });

        [Test]
        public void AddedFieldsAreThoseTheSchemaLacksWithTheirModes()
        {
            SoundMapping one = Mapping(
                new SoundMappingRow(F.Velocity, F.AttackTime, 1f),
                new SoundMappingRow(F.Velocity, "Env1Attack", 1f),
                new SoundMappingRow(F.Level, "Position", 1f),
                new SoundMappingRow(F.ReleaseTime, "Env4Release", 1f));
            Assert.That(SoundMapping.AddedFields(one), Is.EqualTo("Env1Attack:fixed, Position, Env4Release:final"), "the common field is not added");
            Assert.That(SoundMapping.AddedFields(), Is.Empty);
            Assert.That(SoundMapping.AddedFields((SoundMapping)null), Is.Empty);

            SoundMapping two = Mapping(new SoundMappingRow(F.Level, "Env1Attack", 1f), new SoundMappingRow(F.Velocity, "Position", 1f), new SoundMappingRow(F.Velocity, "NoiseLevel", 1f));
            Assert.That(SoundMapping.AddedFields(one, two), Is.EqualTo("Env1Attack, Position, Env4Release:final, NoiseLevel:fixed"),
                "each once, and one that changes in either changes");
        }

        [Test]
        public void AHubRowWithTheAddedFieldsRunsTheMapping()
        {
            SoundMapping mapping = Mapping(new SoundMappingRow(F.Velocity, "Env1Attack", 1f), new SoundMappingRow(F.Level, "Position", 1f));
            MakeHub(Row("in", "", schema: SoundVoiceSchema.Name), Row(Voices, SoundMapping.AddedFields(mapping), schema: SoundVoiceSchema.Name));
            SoundMap map = Add<SoundMap>("map");
            map.Configure("in", Voices, mapping);
            Enable(map);
            Hub.ManualTime = Now + Frame;
            Begin(Writer("in"), (F.Velocity, 1f), (F.Level, 0.5f));
            NextFrame();
            Assert.That(map.Problems, Is.Empty);
            Assert.That(Get(Only(Channel(Voices)), "Position"), Is.EqualTo(0.5f).Within(1e-6f));
        }

        [Test]
        public void ASwitchChangesThePatchAndItsMappingTogether()
        {
            MakeHub(Row("in", "", schema: SoundVoiceSchema.Name), Row(Voices, "", schema: SoundVoiceSchema.Name));
            SoundMapping first = Mapping(), second = Mapping();
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/SoftPluck");
            SoundMap map = Add<SoundMap>("map");
            map.Configure("in", Voices, first);
            SoundSwitch sounds = Add<SoundSwitch>("switch");
            sounds.Configure(map, synth, new PlayedSound(Patch("Wavetable/SoftPluck"), first), new PlayedSound(Patch("Wavetable/GlassChoir"), second), new PlayedSound(Patch("SlowPad"), first));
            Assert.That((sounds.Count, sounds.Current, sounds.CurrentName), Is.EqualTo((3, 0, "SoftPluck")));

            Assert.That(sounds.Use(1), Is.True);
            Assert.That(map.Mapping, Is.SameAs(second));
            Assert.That(synth.CurrentPatch.name, Is.EqualTo(Load("Wavetable/GlassChoir").name));
            Assert.That((sounds.Current, sounds.CurrentName), Is.EqualTo((1, "GlassChoir")));

            Assert.That(sounds.Use(3), Is.False, "there is none there");
            Assert.That(sounds.Use(-1), Is.False);
            Assert.That(sounds.Use(2), Is.False, "a patch of another instrument");
            Assert.That(map.Mapping, Is.SameAs(second), "nothing changed");
            Assert.That(sounds.Current, Is.EqualTo(1));
        }

        [Test]
        public void TheVoiceOfAnInputStreamIsFound()
        {
            MakeHub(Row("in", "", schema: SoundVoiceSchema.Name), Row(Voices, "", schema: SoundVoiceSchema.Name));
            SoundMap map = Add<SoundMap>("map");
            map.Configure("in", Voices, Mapping());
            VoicePlayer player = Add<VoicePlayer>("player");
            player.Configure(Voices, Host<WavetableSynthGenerator>());
            VoiceLog log = new();
            player.TargetOverride = log;
            Enable(map);
            Enable(player);
            player.Refresh();
            ChannelWriter writer = Writer("in");
            Hub.ManualTime = Now + Frame;
            StreamId low = Begin(writer, (F.Pitch, 50f)), high = Begin(writer, (F.Pitch, 70f));
            Assert.That(player.VoiceOfParent(low), Is.EqualTo(-1), "not begun yet");
            NextFrame();
            foreach ((StreamId id, float pitch) in new[] { (low, 50f), (high, 70f) })
                Assert.That(log.Notes.Find(n => n.voice == player.VoiceOfParent(id)).pitch, Is.EqualTo(pitch));
            Assert.That(player.VoiceOfParent(default), Is.EqualTo(-1));
            writer.End(low);
            NextFrame();
            NextFrame();
            Assert.That(player.VoiceOfParent(high), Is.GreaterThan(0), "the other goes on");
        }
    }
}
