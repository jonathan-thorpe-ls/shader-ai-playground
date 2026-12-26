using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Channels.Tests
{
    /// <summary>What the Inspectors say (Phase 4 plan M12): what each field reaches on the patch of now, the values, the button that adds a field, a mapping's mistakes.</summary>
    public sealed class SoundInspectorTests : SoundChannelFixture
    {
        private readonly List<UnityEditor.Editor> _editors = new();

        [TearDown]
        public void TearDownEditors()
        {
            foreach (UnityEditor.Editor editor in _editors) Object.DestroyImmediate(editor);
            _editors.Clear();
        }

        private VisualElement Inspect(Object target)
        {
            UnityEditor.Editor editor = UnityEditor.Editor.CreateEditor(target);
            _editors.Add(editor);
            return editor.CreateInspectorGUI();
        }

        private static List<SoundFieldRow> VoiceRows(SynthHostBase host) => SoundFieldRows.Build(SoundVoiceSchema.Schema, SoundTargets.For(host), true);
        private static List<SoundFieldRow> SharedRows(SynthHostBase host) => SoundFieldRows.Build(SoundSharedSchema.Schema, SoundTargets.For(host), false);
        private static SoundFieldRow Of(List<SoundFieldRow> rows, string field) => rows.Single(r => r.Field == field);

        private VoicePlayer Player(SynthHostBase host)
        {
            MakeHub(new ChannelDeclaration(Voices, SoundVoiceSchema.Name));
            VoicePlayer player = Add<VoicePlayer>("player");
            player.Configure(Voices, host);
            Enable(player).Refresh();
            Hub.ManualTime = Now + Frame;
            return player;
        }

        // ------------------------------------------------------------------ what a field moves

        [Test]
        public void AVoiceFieldSaysWhatItMovesOnThisPatch()
        {
            List<SoundFieldRow> rows = VoiceRows(Host<WavetableSynthGenerator>("Wavetable/HollowLead"));
            Assert.That(rows.Select(r => r.Field), Is.EqualTo(SoundVoiceSchema.Schema.Fields.ToArray().Select(f => f.Name)));
            Assert.That(Of(rows, "pitch").What, Is.EqualTo("the note's"));
            Assert.That(Of(rows, "bend").What, Is.EqualTo("Pitch"));
            Assert.That(Of(rows, "brightness").What, Is.EqualTo("macro 'Brightness'"));
            Assert.That(Of(rows, "grit").Reached, Is.False);
            Assert.That(Of(rows, "grit").What, Does.StartWith("the patch 'Hollow Lead' has no macro"), "the field's name is not said twice");
        }

        [Test]
        public void AWordOfASimpleSynthSaysHowFarItGoes()
        {
            SubtractiveSynthGenerator synth = Host<SubtractiveSynthGenerator>("TouchLead");
            Assert.That(Of(VoiceRows(synth), "brightness").What, Does.StartWith("Cutoff +"));
            Assert.That(Of(VoiceRows(synth), "ring").What, Does.Contain("AmpRelease").And.Contain(" / −").And.Contain("Resonance"));
            Assert.That(Of(SharedRows(synth), "brightness").What, Does.EndWith("(CutoffHz) +20 % of its travel"));
            Assert.That(Of(SharedRows(synth), "level").What, Does.EndWith("(MasterGainDb)"));
        }

        [Test]
        public void EveryHostHasNamesForWhatItsFieldsMove()
        {
            SynthHostBase[] hosts =
            {
                Host<SubtractiveSynthGenerator>("TouchLead"), Host<WavetableSynthGenerator>("Wavetable/HollowLead"),
                Host<SemiModularSynthGenerator>("SemiModular/WireAndWater"), Host<ResonatorGenerator>("BronzePlate"), Host<SoundBus>(),
            };
            foreach (SynthHostBase host in hosts)
            {
                foreach (SoundFieldRow row in VoiceRows(host).Concat(SharedRows(host)))
                {
                    Assert.That(row.What, Is.Not.Empty, $"{host.name}: {row.Field}");
                    Assert.That(row.What, Does.Not.Contain("destination ").And.Not.Contain("parameter "), $"{host.name}: {row.Field}");
                }
            }
        }

        [Test]
        public void WithoutAHostEveryRowSaysSo() =>
            Assert.That(SoundFieldRows.Build(SoundVoiceSchema.Schema, null, true).Select(r => r.What), Is.All.EqualTo("no host"));

        // ------------------------------------------------------------------ adding a field

        [Test]
        public void WhatCanBeAddedIsFoundOnTheHost([Values] bool voice)
        {
            foreach (SynthHostBase host in new SynthHostBase[]
                     {
                         Host<SubtractiveSynthGenerator>("TouchLead"), Host<WavetableSynthGenerator>("Wavetable/HollowLead"),
                         Host<SemiModularSynthGenerator>("SemiModular/WireAndWater"), Host<ResonatorGenerator>("BronzePlate"),
                     })
            {
                ISoundTarget target = SoundTargets.For(host);
                ChannelSchema schema = voice ? SoundVoiceSchema.Schema : SoundSharedSchema.Schema;
                List<(string heading, string field)> found = SoundFieldRows.Addable(schema, target, voice);
                Assert.That(found, Is.Not.Empty, host.name);
                List<SoundReach> reach = new();
                foreach ((string _, string field) in found)
                {
                    reach.Clear();
                    string lack;
                    Assert.That(voice ? target.TryReachVoice(field, reach, out lack) : target.TryReachShared(field, reach, out lack), Is.True, $"{host.name}: {field}: {lack}");
                    Assert.That(ChannelSchema.TryExtend(schema, field, out _, out string error), Is.True, error);
                }
            }
        }

        [Test]
        public void AddingAFieldWritesTheHubRowAndThePlayerTakesIt()
        {
            VoicePlayer player = Player(Host<WavetableSynthGenerator>("Wavetable/HollowLead"));
            SoundPlayerView view = Inspect(player).Q<SoundPlayerView>();
            Assert.That(view.Q<Button>(SoundPlayerView.AddName).enabledSelf, Is.True);
            Assert.That(view.AddField("Osc1Position", ChannelFieldMode.Changing), Is.True);
            Assert.That(view.AddField("Env2Attack", ChannelFieldMode.Fixed), Is.True);
            Assert.That(Hub.Declarations.Single().addedFields, Is.EqualTo("Osc1Position, Env2Attack:fixed"));
            Assert.That(player.Problems, Is.Empty);
            view.RefreshNow();
            SoundFieldRow row = view.Rows.Single(r => r.Field == "Env2Attack");
            Assert.That((row.Added, row.Reached, row.Mode), Is.EqualTo((true, true, ChannelFieldMode.Fixed)));
            Assert.That(SoundFieldRows.Addable(player.Channel.Schema, SoundTargets.For(player.Synth), true).Select(f => f.field), Has.None.EqualTo("Osc1Position"));
            Undo.PerformUndo();
        }

        [Test]
        public void AFieldThatIsThereIsRefusedInWords()
        {
            Player(Host<WavetableSynthGenerator>("Wavetable/HollowLead"));
            Assert.That(SoundFieldRows.TryAdd(Hub, Voices, "brightness", ChannelFieldMode.Changing, out string error), Is.False);
            Assert.That(error, Does.Contain("already"));
            Assert.That(SoundFieldRows.TryAdd(Hub, "other", "Osc1Position", ChannelFieldMode.Changing, out error), Is.False);
            Assert.That(error, Does.Contain("no row 'other'"));
            Assert.That(Hub.Declarations.Single().addedFields, Is.Empty);
        }

        // ------------------------------------------------------------------ the elements

        [Test]
        public void TheVoiceInspectorShowsTheLatestVoice()
        {
            VoicePlayer player = Player(Host<WavetableSynthGenerator>("Wavetable/HollowLead"));
            player.TargetOverride = new VoiceLog();
            SoundPlayerView view = Inspect(player).Q<SoundPlayerView>();
            string Value(string field) => ((Label)view.Q(field)[1]).text;
            Assert.That(Value("brightness"), Is.EqualTo("–"));
            Assert.That(view.Q("grit").style.opacity.value, Is.LessThan(1f), "what the patch lacks is dimmed");
            Assert.That(view.Q("brightness").style.opacity.keyword, Is.EqualTo(StyleKeyword.Null));
            ChannelWriter writer = Writer(Voices);
            Begin(writer, ("pitch", 50f), ("brightness", -0.5f));
            NextFrame();
            Begin(writer, ("pitch", 62f), ("brightness", 0.25f));
            NextFrame();
            view.RefreshNow();
            Assert.That((Value("pitch"), Value("brightness")), Is.EqualTo(("62.00", "0.25")));
        }

        [Test]
        public void TheSharedInspectorShowsRestAndSum()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/HollowLead");
            SoundFieldRow row = Of(SharedRows(synth), "brightness");
            string rest = SoundFieldRows.SharedNow(synth, row);
            Assert.That(rest, Is.Not.Empty.And.Not.Contain("→"));
            synth.StreamContribution(row.Reach[0].Target, 0.5f);
            Assert.That(SoundFieldRows.SharedNow(synth, row), Does.StartWith(rest + " → "));
        }

        [Test]
        public void ThePatchChangesAndTheRowsFollow()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/HollowLead");
            SoundPlayerView view = Inspect(Player(synth)).Q<SoundPlayerView>();
            Assert.That(view.Rows.Single(r => r.Field == "grit").Reached, Is.False);
            Assert.That(synth.ApplyPatch(Load("Wavetable/SoftPluck")), Is.True);
            view.RefreshNow();
            Assert.That(view.Rows.Single(r => r.Field == "grit").Reached, Is.True);
        }

        // ------------------------------------------------------------------ a mapping

        private SoundMapping Mapping(string input, string output, params SoundMappingRow[] rows)
        {
            SoundMapping made = Keep(ScriptableObject.CreateInstance<SoundMapping>());
            made.Configure(input, output, "", rows);
            return made;
        }

        [Test]
        public void AMappingsMistakesAreSaidWithoutAScene()
        {
            List<string> problems = new(), notes = new();
            SoundMappingEditor.Check(Mapping("pointer", SoundVoiceSchema.Name,
                new SoundMappingRow("position.x", "brightness", 1f), new SoundMappingRow("nothing", "level", 1f),
                new SoundMappingRow("pressure", "Osc1Position", 1f), new SoundMappingRow("pressure", "attackTime", 1f)), problems, notes);
            Assert.That(problems.Count, Is.EqualTo(2), string.Join("\n", problems));
            Assert.That(problems[0], Does.StartWith("Row 2: 'nothing'"));
            Assert.That(problems[1], Does.StartWith("Row 4: 'attackTime' is fixed"));
            Assert.That(notes[0], Does.Contain("Osc1Position").And.Contain("hub row"));
        }

        [Test]
        public void ASchemaThatIsNotOneIsSaid()
        {
            List<string> problems = new(), notes = new();
            SoundMappingEditor.Check(Mapping("gestur", "voice"), problems, notes);
            Assert.That(problems.Count, Is.EqualTo(2));
        }

        [Test]
        public void TheMappingThatShipsIsClean()
        {
            // 'note' is registered by the MIDI bridge, which this package does not know.
            VisualElement inspector = Inspect(AssetDatabase.LoadAssetAtPath<SoundMapping>(SoundMappings.NoteToVoicePath));
            Assert.That(inspector.Q(SoundMappingEditor.ReportName).Query<HelpBox>().ToList().Where(b => b.messageType == HelpBoxMessageType.Warning && !b.text.Contains("No schema is named")), Is.Empty);
        }
    }
}
