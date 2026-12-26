using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using F = Sonosthesia.Sound.Channels.SoundVoiceSchema.Fields;
using K = Sonosthesia.Sound.Channels.Tests.VoiceLog.Kind;
using W = Sonosthesia.Sound.Engine.WavetableDestination;

namespace Sonosthesia.Sound.Channels.Tests
{
    /// <summary>
    /// The voice schema and the voice player (Virtual Instrument phase 4 plan §5.5, M7): what each
    /// field reaches on each instrument and each factory patch, and a stream's life as a voice, against
    /// a log in place of the synth.
    /// </summary>
    public sealed class VoicePlayerTests : SoundChannelFixture
    {
        private VoicePlayer _player;
        private VoiceLog _log;
        private ChannelWriter _writer;

        private void Build(SynthHostBase host, string extras = "", int maximum = 8, ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse)
        {
            MakeHub(Row(Voices, extras, 4, maximum, whenFull, 0f, SoundVoiceSchema.Name));
            _player = Add<VoicePlayer>("player");
            _player.Configure(Voices, host);
            _player.TargetOverride = _log = new VoiceLog();
            Enable(_player);
            _player.Refresh();
            _writer = Writer(Voices);
            Hub.ManualTime = Now + Frame;
        }

        private StreamId Note(params (string field, float value)[] values) =>
            Begin(_writer, values.Concat(new[] { (F.Pitch, 64f), (F.Velocity, 0.5f) }).ToArray());

        private static int MacroOf(NoteSynthGeneratorBase synth, string word) =>
            synth.VoiceMacroDestination(SoundWords.Find(word, synth.MacroCount, synth.GetMacroName));

        // ------------------------------------------------------------------ names

        [Test]
        public void TheSchemaIsRegisteredAndItsModesAreThePlans()
        {
            Assert.That(ChannelSchemas.TryGet(SoundVoiceSchema.Name, out ChannelSchema schema), Is.True);
            string fixedOnes = string.Join(",", schema.Fields.ToArray().Where(f => f.Mode == ChannelFieldMode.Fixed).Select(f => f.Name));
            string finals = string.Join(",", schema.Fields.ToArray().Where(f => f.Mode == ChannelFieldMode.Final).Select(f => f.Name));
            Assert.That(fixedOnes, Is.EqualTo("pitch,velocity,attackTime"));
            Assert.That(finals, Is.EqualTo("releaseTime"));
            Assert.That(SoundWords.All.Where(w => !schema.HasField(w)), Is.EqualTo(new[] { SoundWords.Space }), "the room is shared");
        }

        [Test]
        public void EveryFactoryPatchOffersItsWordsToAVoice([Values("Wavetable", "SemiModular")] string folder)
        {
            NoteSynthGeneratorBase synth = folder == "Wavetable" ? Host<WavetableSynthGenerator>() : (NoteSynthGeneratorBase)Host<SemiModularSynthGenerator>();
            Build(synth);
            foreach (string file in Files(folder))
            {
                Assert.That(synth.ApplyPatch(Load(file)), Is.True, file);
                Assert.That(_player.Problems, Is.Empty, file);
                string[] missing = SoundWords.All.Where(w => w != SoundWords.Space && SoundWords.Find(w, synth.MacroCount, synth.GetMacroName) < 0).ToArray();
                Assert.That(_player.Lacks.Count, Is.EqualTo(missing.Length), $"{file}: {string.Join(" ", _player.Lacks)}");
                foreach (string word in missing)
                    Assert.That(_player.Lacks.Any(l => l.StartsWith($"'{word}'", StringComparison.Ordinal) && l.Contains(synth.CurrentPatch.name)), Is.True, $"{file} says that '{word}' is missing");
                Assert.That(missing, Does.Not.Contain(SoundWords.Brightness), file);
            }
        }

        [Test]
        public void TheSubtractiveSynthHasThreeWordsOnAVoice()
        {
            SubtractiveSynthGenerator synth = Host<SubtractiveSynthGenerator>("SlowPad");
            Build(synth);
            Assert.That(_player.Problems, Is.Empty);
            Assert.That(_player.Lacks.Select(l => l.Split('\'')[1]), Is.EquivalentTo(new[] { "grit", "motion", "body" }));
            StreamId up = Note((SoundWords.Brightness, 1f), (SoundWords.Ring, 1f), (SoundWords.Air, 0.5f));
            NextFrame();
            float release = synth.GetRest((int)SubtractiveParam.AmpRelease);
            float octaves = _log.Sent(K.On, (int)ModDestination.AmpRelease).Single();
            Assert.That(_log.Sent(K.On, (int)ModDestination.Cutoff).Single(), Is.EqualTo(2f).Within(0.02f), "two octaves");
            Assert.That(_log.Sent(K.On, (int)ModDestination.NoiseLevel).Single(), Is.EqualTo(0.125f).Within(1e-5f));
            Assert.That(_log.Sent(K.On, (int)ModDestination.Resonance).Single(), Is.EqualTo(0.15f).Within(1e-5f));
            // The same release as the word gives all voices.
            synth.TryGetSharedParameter((int)SubtractiveParam.AmpRelease, out ParamInfo info);
            Assert.That(release * Mathf.Pow(2f, octaves), Is.EqualTo(info.FromNormalised(info.ToNormalised(release) + 0.25f)).Within(release * 0.01f));
            Set(_writer, up, (SoundWords.Ring, -1f));
            NextFrame();
            Assert.That(_log.Sent(K.Stream, (int)ModDestination.AmpRelease).Single(), Is.LessThan(0f), "and shorter the other way");
            Assert.That(_log.Sent(K.Stream, (int)ModDestination.Resonance).Single(), Is.EqualTo(-0.15f).Within(1e-5f));
        }

        [Test]
        public void TheResonatorTakesAStrikeAndAContact()
        {
            Build(Host<ResonatorGenerator>("WoodenBar"), "Pressure, Speed, Position:fixed");
            Assert.That(_player.Problems, Is.Empty);
            Assert.That(_player.Lacks.Count, Is.EqualTo(SoundVoiceSchema.Schema.FieldCount - 1), "all but the velocity");
            Note(("Pressure", 0.4f));
            NextFrame();
            Assert.That(_log.Sent(K.On, ResonatorVoiceTarget.DestinationOf(ContactParam.Pressure)), Is.EqualTo(new[] { 0.4f }));
            Assert.That(_log.Sent(K.On, ResonatorVoiceTarget.DestinationOf(ContactParam.Speed)), Is.EqualTo(new[] { 0f }), "its own value, so 0 is sent too");
            Assert.That(_log.Sent(K.On, ResonatorVoiceTarget.DestinationOf(ContactParam.Position)), Is.EqualTo(new[] { 0f }));
        }

        [Test]
        public void AnAddedFieldIsADestinationOrAProblem()
        {
            Build(Host<WavetableSynthGenerator>("Wavetable/GlassLead"), "Osc1Position, Env2Attack:fixed, Osc1Positon, spot:vector2, 7up:fixed".Replace(", 7up:fixed", ""));
            Assert.That(_player.Problems.Count, Is.EqualTo(2), string.Join(" ", _player.Problems));
            Assert.That(_player.Problems.Any(p => p.Contains("'Osc1Positon'")) && _player.Problems.Any(p => p.Contains("'spot'")), Is.True);
            Note(("Osc1Position", 0f), ("Env2Attack", -1f));
            NextFrame();
            NextFrame();
            Assert.That(_log.Sent(K.On, (int)W.Env2Attack), Is.EqualTo(new[] { -1f }));
            Assert.That(_log.Sent(K.On, (int)W.Osc1Position), Is.EqualTo(new[] { 0f }), "a field that a scene adds is sent from the start");
            Assert.That(_log.Sent(K.Stream, (int)W.Osc1Position), Is.EqualTo(new[] { 0f }));
            Assert.That(_log.Sent(K.Stream, (int)W.Env2Attack), Is.Empty, "a fixed one once");
        }

        [Test]
        public void PanMovesAllThreeChannelsOfTheSemiModularInstrument()
        {
            Build(Host<SemiModularSynthGenerator>("SemiModular/BellJar"), "B1Cell2");
            Assert.That(_player.Problems, Is.Empty);
            Note((F.Pan, -0.5f), ("B1Cell2", 0.25f));
            NextFrame();
            for (int c = 0; c < 3; c++)
                Assert.That(_log.Sent(K.On, (int)SemiModularDestination.PanA + c), Is.EqualTo(new[] { -0.5f }));
            Assert.That(_log.Sent(K.On, (int)SemiModularDestination.B1Cell2), Is.EqualTo(new[] { 0.25f }));
        }

        [Test]
        public void AChainOfEffectsAndAWrongSchemaAreRefusedInWords()
        {
            Build(Host<SoundEffects>());
            _player.TargetOverride = null;
            Assert.That(_player.Problems.Single(), Does.Contain("no voices"));
            Assert.DoesNotThrow(() => { Note(); NextFrame(); });
            MakeHub(Row(Voices, "level", schema: ChannelSchemas.EmptyName));
            VoicePlayer player = Add<VoicePlayer>("wrong");
            player.Configure(Voices, Host<WavetableSynthGenerator>());
            Enable(player);
            Assert.That(player.Problems.Single(), Does.Contain(SoundVoiceSchema.Name));
            player.Configure(Voices, null);
            Assert.That(player.Problems, Does.Contain("No synth to play."));
        }

        // ------------------------------------------------------------------ a stream's life

        [Test]
        public void ABeginIsANoteWithItsShapeAndZeroSaysNothing()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth);
            StreamId id = _writer.Begin(-0.004);
            Set(_writer, id, (F.Pitch, 61.5f), (F.Velocity, 0.8f), (F.AttackTime, -2f), (SoundWords.Brightness, 0.5f));
            NextFrame();
            Assert.That(_log.Notes.Single().pitch, Is.EqualTo(61.5f));
            Assert.That(_log.Notes.Single().velocity, Is.EqualTo(0.8f));
            Assert.That(_log.Notes.Single().time, Is.EqualTo(Now - 0.004).Within(1e-9), "the time of the stream");
            Assert.That(_log.Entries.Select(e => (e.Destination, e.Value)), Is.EquivalentTo(new[] { ((int)W.Env4Attack, -2f), (MacroOf(synth, SoundWords.Brightness), 0.5f) }));
            Assert.That(_player.StateOf(Only(Channel(Voices)).Strand), Is.EqualTo(SoundVoiceState.Sounding));
        }

        [Test]
        public void AChangingFieldIsStreamedFromItsFirstMoveOn()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth);
            StreamId id = Note();
            Frames(3);
            Assert.That(_log.Entries, Is.Empty, "nothing has moved");
            Set(_writer, id, (F.Bend, 1f));
            NextFrame();
            Set(_writer, id, (F.Bend, 0f));
            Frames(2);
            Assert.That(_log.Sent(K.Stream, (int)W.Pitch), Is.EqualTo(new[] { 1f, 0f, 0f }), "back at 0 it goes on being sent");
            Set(_writer, id, (F.Bend, float.NaN));
            NextFrame();
            Assert.That(_log.Sent(K.Stream, (int)W.Pitch).Last(), Is.EqualTo(0f), "what is no number counts as nothing");
        }

        [Test]
        public void AnEndSendsTheReleaseAndKeepsTheStrandAsLongAsTheSound()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth);
            StreamId id = Note((F.Level, 0.3f));
            Frames(2);
            Set(_writer, id, (F.ReleaseTime, 1f), (F.Level, 0.2f));
            _writer.End(id);
            NextFrame();
            Assert.That(_log.Ends.Count, Is.EqualTo(1));
            Assert.That(_log.Sent(K.Off, (int)W.Env4Release), Is.EqualTo(new[] { 1f }));
            Assert.That(_log.Sent(K.Off, (int)W.Level), Is.EqualTo(new[] { 0.2f }), "the last value of what changed");
            StreamView view = Only(Channel(Voices));
            Assert.That(_player.StateOf(view.Strand), Is.EqualTo(SoundVoiceState.Releasing));
            float seconds = SoundTargets.For(synth).ReleaseSeconds;
            Assert.That(seconds, Is.GreaterThan(0f));
            Assert.That(view.Tail, Is.EqualTo(seconds * 2f + 0.1f).Within(1e-3f));
        }

        [Test]
        public void AStreamThatWasTakenAwayIsCut([Values(StreamEndReason.Killed, StreamEndReason.SourceLost, StreamEndReason.Stolen, StreamEndReason.Reset)] StreamEndReason reason)
        {
            Build(Host<WavetableSynthGenerator>("Wavetable/GlassLead"));
            StreamId id = Note((F.ReleaseTime, 3f));
            Frames(2);
            _writer.End(id, reason);
            NextFrame();
            Assert.That(_log.Sent(K.Off, (int)W.Env4Release), Is.EqualTo(new[] { VoicePlayer.CutRelease }));
            Assert.That(_player.VoicesCut, Is.EqualTo(1));
        }

        [Test]
        public void EveryOtherReasonReleases([Values(StreamEndReason.Released, StreamEndReason.TimedOut, StreamEndReason.Gated)] StreamEndReason reason)
        {
            Build(Host<WavetableSynthGenerator>("Wavetable/GlassLead"));
            StreamId id = Note();
            Frames(2);
            _writer.End(id, reason);
            NextFrame();
            Assert.That(_log.Ends.Count, Is.EqualTo(1));
            Assert.That(_player.VoicesCut, Is.EqualTo(0));
        }

        [Test]
        public void AVoiceTheSynthTookIsForgottenAndStillLetGo()
        {
            Build(Host<WavetableSynthGenerator>("Wavetable/GlassLead"));
            StreamId id = Note((F.Bend, 1f));
            NextFrame();
            _log.Lost.Enqueue(_log.Notes[0].voice);
            Frames(2);
            Assert.That(_player.VoicesForgotten, Is.EqualTo(1));
            Assert.That(_log.Sent(K.Stream, (int)W.Pitch), Is.Empty);
            _writer.End(id);
            NextFrame();
            Assert.That(_log.Ends.Single().voice, Is.EqualTo(_log.Notes[0].voice), "a mono patch would come back to a note that is not let go");
        }

        [Test]
        public void AStreamThatBeginsAndEndsInOneFrameIsANote()
        {
            Build(Host<WavetableSynthGenerator>("Wavetable/GlassLead"));
            StreamId id = _writer.Begin(-0.01);
            Set(_writer, id, (F.Pitch, 60f), (F.Velocity, 1f));
            _writer.End(id, StreamEndReason.Released, -0.005);
            NextFrame();
            Assert.That(_log.Ends.Single().time - _log.Notes.Single().time, Is.EqualTo(0.005).Within(1e-6));
        }

        [Test]
        public void AStreamHeldBeforeTheSynthIsReadyBeginsWhenItIs()
        {
            Build(Host<WavetableSynthGenerator>("Wavetable/GlassLead"));
            _log.Refuses = true;
            StreamId brief = Note(), held = Note((F.Bend, 1f));
            NextFrame();
            _writer.End(brief);
            NextFrame();
            Assert.That(_player.VoicesNotPlayed, Is.EqualTo(1), "one that ended before is not played late");
            _log.Refuses = false;
            NextFrame();
            Assert.That(_log.Notes.Single().time, Is.EqualTo(Now).Within(1e-9), "now, not when it was asked for");
            Assert.That(_log.Sent(K.On, (int)W.Pitch), Is.EqualTo(new[] { 1f }));
            NextFrame();
            _writer.End(held);
            NextFrame();
            Assert.That(_log.Ends.Count, Is.EqualTo(1));
            Assert.That((_player.VoicesBegun, _player.VoicesNotPlayed), Is.EqualTo((1L, 1L)));
        }

        [Test]
        public void DisablingLetsGoAndEnablingTakesWhatIsHeld()
        {
            Build(Host<WavetableSynthGenerator>("Wavetable/GlassLead"));
            Note();
            NextFrame();
            _player.gameObject.SetActive(false);
            Assert.That(_log.Ends.Count, Is.EqualTo(1));
            Frames(2);
            Assert.That(_log.Notes.Count, Is.EqualTo(1));
            _player.gameObject.SetActive(true);
            Frames(2);
            Assert.That(_log.Notes.Count, Is.EqualTo(2), "the stream is still a voice, once");
        }

        [Test]
        public void ANewPatchMovesTheWordsOfAVoiceThatSounds()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth);
            SynthPatch other = Load("Wavetable/GlassLead");
            string bright = synth.GetMacroName(SoundWords.Find(SoundWords.Brightness, 8, synth.GetMacroName));
            int was = SoundWords.Find(SoundWords.Brightness, 8, synth.GetMacroName), now = was == 7 ? 6 : 7;
            string displaced = synth.GetMacroName(now);
            other.SetText(SynthPatch.MacroNameId(now), bright);
            other.SetText(SynthPatch.MacroNameId(was), string.IsNullOrEmpty(displaced) ? "Elsewhere" : displaced);
            Note((SoundWords.Brightness, 0.5f));
            Frames(2);
            Assert.That(_log.Sent(K.Stream, synth.VoiceMacroDestination(was)), Is.EqualTo(new[] { 0.5f }));
            _log.Entries.Clear();
            Assert.That(synth.ApplyPatch(other), Is.True);
            NextFrame();
            Assert.That(_log.Sent(K.Stream, synth.VoiceMacroDestination(was)), Is.EqualTo(new[] { 0f }), "the old place is let go");
            Assert.That(_log.Sent(K.Stream, synth.VoiceMacroDestination(now)), Is.EqualTo(new[] { 0.5f }), "the new one takes it");
        }

        [Test]
        public void AFixedFieldFollowsToANewPatchToo()
        {
            WavetableSynthGenerator synth = Host<WavetableSynthGenerator>("Wavetable/GlassLead");
            Build(synth, "Env2Attack:fixed");
            Note(("Env2Attack", -1f));
            Frames(2);
            synth.ApplyPatch(Load("Wavetable/DeepGrowl"));
            Frames(2);
            Assert.That(_log.Sent(K.Stream, (int)W.Env2Attack), Is.EqualTo(new[] { -1f }), "sent once on the new patch");
        }

        [Test]
        public void AllocatesNothingPerStepOrPerStream()
        {
            Build(Host<WavetableSynthGenerator>("Wavetable/GlassLead"));
            _log.Silent = true;
            for (int i = 0; i < 4; i++) Note((F.Bend, 1f), (SoundWords.Brightness, 0.5f), (F.Pan, 0.1f));
            double time = Now;
            Assert.That(SteadyBytes(ref time), Is.EqualTo(0));
        }
    }
}
