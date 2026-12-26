using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using W = Sonosthesia.Sound.Engine.WavetableDestination;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>
    /// From a gesture to a voice through a sound map and the voice player, against the recording
    /// stand-in for the synth: every begin a note-on at its frame with its shape, streams from the next step,
    /// every end a note-off with its release, the reasons, the steal, a voice the synth lost, the
    /// tail; and against an offline render (spike S3).
    /// </summary>
    public sealed class GestureToVoiceTests : GestureFixture
    {
        public const string ReedLead = "Packages/com.sonosthesia.sound/Factory/Patches/Wavetable/ReedLead.json";
        public const string FactoryTables = "Packages/com.sonosthesia.sound/Factory/Wavetables/FactoryWavetables.asset";

        private RecordingVoiceTarget _target;
        private const string Voices = "voices";
        private VoicePlayer _voices;
        private WavetableSynthGenerator _synth;
        private ChannelWriter _gesture;

        private static readonly W Attack = WavetableParameters.StageDestination(3, StageFactor.Attack);
        private static readonly W Release = WavetableParameters.StageDestination(3, StageFactor.Release);

        public static TextAsset Patch(string path)
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        public static WavetableSet Tables()
        {
            WavetableSet set = AssetDatabase.LoadAssetAtPath<WavetableSet>(FactoryTables);
            Assert.That(set, Is.Not.Null, FactoryTables);
            return set;
        }

        /// <summary>Hardness shortens the attack, pressure raises the level while held, lift lengthens the release; motion opens a cutoff, a field only this instrument has.</summary>
        public static SoundMapping MakeMapping()
        {
            SoundMapping mapping = ScriptableObject.CreateInstance<SoundMapping>();
            mapping.Configure(GestureSchema.Name, SoundVoiceSchema.Name, "test",
                GestureSoundMappings.Velocity(0.2f, 1f),
                GestureSoundMappings.Row(GestureField.Hardness, SoundVoiceSchema.Fields.AttackTime, 2f, -2f),
                GestureSoundMappings.Row(GestureField.Pressure, SoundVoiceSchema.Fields.Level, 0f, 0.5f),
                GestureSoundMappings.Row(GestureField.Motion, nameof(W.Filter1Cutoff), 0f, 2f),
                GestureSoundMappings.Row(GestureField.Lift, SoundVoiceSchema.Fields.ReleaseTime, 0f, 2f));
            return mapping;
        }

        /// <summary>From the gestures to the voices: a hub with both channels, the sound map, an instrument that is silent, and the player.</summary>
        private void BuildVoices(int maximum = 16, ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse, IVoiceTarget target = null)
        {
            SoundVoiceSchema.EnsureRegistered();
            SoundMapping mapping = Keep(MakeMapping());
            MakeHub(Row(Gestures, "", 8, maximum, whenFull, 0f, schema: GestureSchema.Name),
                Row(Voices, SoundMapping.AddedFields(mapping), 8, maximum, whenFull, 0f, schema: SoundVoiceSchema.Name));
            SoundMap map = Add<SoundMap>("sound map");
            map.Configure(Gestures, Voices, mapping);
            Enable(map);
            GameObject silent = Made("synth");
            silent.SetActive(false);
            _synth = silent.AddComponent<WavetableSynthGenerator>();
            _synth.tables = Tables();
            Assert.That(_synth.ApplyPatch(SynthPatch.FromJson(Patch(ReedLead).text)), Is.True);
            _voices = Add<VoicePlayer>("voices");
            _voices.Configure(Voices, _synth);
            _target = new RecordingVoiceTarget();
            _voices.TargetOverride = target ?? _target;
            Enable(_voices);
            _voices.Refresh();
            Assert.That(map.Problems, Is.Empty, string.Join("; ", map.Problems));
            Assert.That(_voices.Problems, Is.Empty, string.Join("; ", _voices.Problems));
            _gesture = Writer(Gestures);
            Hub.ManualTime = Now + Frame;
        }

        private ChannelFieldHandle G(string name) => GestureSchema.Schema.GetHandle(name);

        private StreamId BeginGesture(float energy, float hardness, float pressure = 0f, float pitch = 62f, double offset = 0)
        {
            StreamId id = _gesture.Begin(offset);
            _gesture.Set(id, G("pitch"), pitch);
            _gesture.Set(id, G("energy"), energy);
            _gesture.Set(id, G("hardness"), hardness);
            _gesture.Set(id, G("pressure"), pressure);
            return id;
        }

        private List<SynthEvent> EventsOf(int voice) => _target.Events.Where(e => e.voiceId == voice).ToList();

        [Test]
        public void ABeginIsANoteOnAtItsFrameWithItsShape()
        {
            BuildVoices();
            StartAt(1.0);
            StreamId id = BeginGesture(0.75f, 1f, 0.4f, offset: -0.005);
            NextFrame();
            Assert.That(_target.Notes.Count, Is.EqualTo(1));
            RecordingVoiceTarget.Note note = _target.Notes[0];
            double begin = Now - 0.005;
            Assert.That(note.Start, Is.EqualTo((long)Math.Round(begin * 48000)), "the sample of the stream's time");
            Assert.That(note.Pitch, Is.EqualTo(62f));
            Assert.That(note.Velocity, Is.EqualTo(Mathf.Lerp(0.2f, 1f, 0.75f)).Within(1e-5f), "velocity from energy (D10)");
            Assert.That(note.Shape[(int)Attack], Is.EqualTo(-2f), "hardness 1 at the note-on");
            Assert.That(note.Shape[(int)W.Level], Is.EqualTo(0.2f).Within(1e-5f), "pressure's first value at the note-on");
            List<SynthEvent> events = EventsOf(note.Id);
            Assert.That(events[0].kind, Is.EqualTo(SynthEventKind.NoteOn));
            Assert.That(events.Skip(1).All(e => e.kind == SynthEventKind.VoiceParameter && e.time == note.Start && e.value1 == 0f),
                "the shape at the note-on's frame, with no ramp");
            Assert.That(note.Streamed, Is.Empty, "nothing streamed in the step of the begin");
            Assert.That(_voices.StateOf(StrandOf(id)), Is.EqualTo(SoundVoiceState.Sounding));
        }

        /// <summary>The strand of the voice begun for a gesture.</summary>
        private int StrandOf(StreamId gesture)
        {
            foreach (int strand in Channel(Voices).ActiveStrands)
                if (Channel(Voices).View(strand).Parent == gesture) return strand;
            return -1;
        }

        [Test]
        public void TheChangingFieldsAreStreamedEachStepFromTheNext()
        {
            BuildVoices();
            StreamId id = BeginGesture(0.5f, 0.5f, 0f);
            NextFrame();
            for (int i = 1; i <= 4; i++)
            {
                _gesture.Set(id, G("pressure"), 0.25f * i);
                NextFrame();
            }
            RecordingVoiceTarget.Note note = _target.Notes[0];
            Assert.That(note.Streamed[(int)W.Level], Is.EqualTo(new[] { 0.125f, 0.25f, 0.375f, 0.5f }).Within(1e-5f));
            Assert.That(note.Streamed[(int)W.Filter1Cutoff], Is.EqualTo(new[] { 0f, 0f, 0f, 0f }), "a streamed destination at its neutral");
            Assert.That(note.Streamed.ContainsKey((int)Attack), Is.False, "a fixed field is not streamed");
            SynthEvent second = EventsOf(note.Id).Where(e => e.parameter == (int)W.Level && e.time > note.Start).Skip(1).First();
            Assert.That(second.value1, Is.EqualTo(Math.Round(48000 * Frame)).Within(1), "ramped over the step, as the host does");
        }

        [Test]
        public void AnEndSendsLiftsRowsThenTheNoteOffAtItsTime()
        {
            BuildVoices();
            StreamId id = BeginGesture(0.5f, 0.5f, 0.5f);
            NextFrame();
            _gesture.Set(id, G("lift"), 0.5f);
            _gesture.End(id, StreamEndReason.Released, -0.004);
            NextFrame();
            RecordingVoiceTarget.Note note = _target.Notes[0];
            Assert.That(note.End, Is.EqualTo((long)Math.Round((Now - 0.004) * 48000)));
            Assert.That(note.Release[(int)Release], Is.EqualTo(1f).Within(1e-5f), "lift 0.5 of +2 octaves");
            Assert.That(note.Release[(int)W.Level], Is.EqualTo(0.25f).Within(1e-5f), "the streamed value kept");
            List<SynthEvent> events = EventsOf(note.Id);
            Assert.That(events.Last().kind, Is.EqualTo(SynthEventKind.NoteOff));
            Assert.That(events.Where(e => e.time == note.End).Take(events.Count(e => e.time == note.End) - 1)
                .All(e => e.kind == SynthEventKind.VoiceParameter), "the release's offsets come before the note-off");
            Assert.That(_voices.StateOf(StrandOf(id)), Is.EqualTo(SoundVoiceState.Releasing));
        }

        [TestCase(StreamEndReason.Killed)]
        [TestCase(StreamEndReason.SourceLost)]
        public void AStreamThatIsKilledOrLostIsCutWithTheShortestRelease(StreamEndReason reason)
        {
            BuildVoices();
            StreamId id = BeginGesture(0.5f, 0.5f, 0.5f);
            NextFrame();
            _gesture.Set(id, G("lift"), 1f);
            _gesture.End(id, reason);
            NextFrame();
            RecordingVoiceTarget.Note note = _target.Notes[0];
            Assert.That(note.Release.Keys, Is.EqualTo(new[] { (int)Release }));
            Assert.That(note.Release[(int)Release], Is.EqualTo(VoicePlayer.CutRelease));
            Assert.That(_voices.VoicesCut, Is.EqualTo(1));
        }

        [Test]
        public void AStolenStreamIsCutAndTheChannelAndTheNotesAgree()
        {
            BuildVoices(maximum: 2, ChannelFullPolicy.StealOldest);
            BeginGesture(0.5f, 0.5f);
            NextFrame();
            BeginGesture(0.5f, 0.5f);
            NextFrame();
            BeginGesture(0.5f, 0.5f);
            NextFrame();
            Assert.That(_target.Notes.Count, Is.EqualTo(3));
            Assert.That(_target.Notes[0].End, Is.GreaterThanOrEqualTo(0), "the oldest note ended");
            Assert.That(_target.Notes[0].Release[(int)Release], Is.EqualTo(VoicePlayer.CutRelease));
            Assert.That(_target.Notes[1].End, Is.EqualTo(-1));
            Assert.That(_target.Notes[2].End, Is.EqualTo(-1));
        }

        [Test]
        public void AVoiceTheSynthLostIsForgotten()
        {
            BuildVoices();
            StreamId id = BeginGesture(0.5f, 0.5f);
            NextFrame();
            NextFrame();
            int voice = _target.Notes[0].Id;
            int streamed = _target.Notes[0].Streamed[(int)W.Filter1Cutoff].Count;
            _target.Lose(voice);
            NextFrame();
            NextFrame();
            Assert.That(_voices.StateOf(StrandOf(id)), Is.EqualTo(SoundVoiceState.Forgotten));
            Assert.That(_target.Notes[0].Streamed[(int)W.Filter1Cutoff].Count, Is.EqualTo(streamed), "nothing more is streamed");
            _gesture.End(id);
            NextFrame();
            Assert.That(_target.Notes[0].End, Is.GreaterThanOrEqualTo(0), "its note-off is still sent: the instrument counts the note as held");
            Assert.That(_voices.VoicesForgotten, Is.EqualTo(1));
        }

        [Test]
        public void TheStrandLastsAsLongAsItsRelease()
        {
            BuildVoices();
            StreamId id = BeginGesture(0.5f, 0.5f);
            NextFrame();
            _gesture.Set(id, G("lift"), 1f);
            _gesture.End(id);
            NextFrame();
            int strand = StrandOf(id);
            float envelope = SoundTargets.For(_synth).ReleaseSeconds;
            Assert.That(envelope, Is.GreaterThan(0.4f));
            Assert.That(Channel(Voices).View(strand).Tail, Is.GreaterThanOrEqualTo(envelope * 4f), "lift 1 is +2 octaves of release");
        }

        [Test]
        public void ANeutralGestureSendsNoShapeButTheStreamedDestinations()
        {
            BuildVoices();
            StreamId id = _gesture.Begin();
            foreach (GestureField f in Enum.GetValues(typeof(GestureField)))
            {
                string name = GestureSchema.FieldName(f, out int c);
                if (c >= 0 || GestureSchema.ModeOf(f) == ChannelFieldMode.Final) continue;
                _gesture.Set(id, G(name), GestureSchema.NeutralOf(f));
            }
            NextFrame();
            RecordingVoiceTarget.Note note = _target.Notes[0];
            Assert.That(note.Shape.Where(kv => kv.Value != 0f), Is.Empty, "a neutral gesture plays the patch as it is");
        }

        [Test]
        public void TheMapAndThePlayerAllocateNothingInSteadyState()
        {
            BuildVoices(target: new NullTarget());
            for (int i = 0; i < 6; i++) BeginGesture(0.5f, 0.1f * i, 0.1f * i);
            double time = Now;
            long bytes = SteadyBytes(ref time, 60, 200);
            Assert.That(bytes, Is.EqualTo(0));
        }

        private sealed class NullTarget : IVoiceTarget
        {
            private int _next;
            public bool IsReady => true;
            public void BeginStep(double previousStepTime, double stepTime) { }
            public int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape) => ++_next;
            public void Stream(int voice, int destination, float value) { }
            public void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release) { }
            public bool TryTakeLost(out int voice) { voice = -1; return false; }
        }

        // ------------------------------------------------------------------ offline: spike S3

        /// <summary>
        /// S3: a note sent with its shape from a stream's begin has that shape from its first sample,
        /// and a release factor sent in the frame of the note-off shapes that release.
        /// </summary>
        [Test]
        public void S3_TheShapeIsHeardFromTheFirstSampleAndTheReleaseFromTheNoteOff()
        {
            BuildVoices();
            // Four notes, 1.5 s apart: soft and hard onsets, then a quick and a slow lift.
            (float hardness, float lift)[] notes = { (0f, 0f), (1f, 0f), (0.5f, 0f), (0.5f, 1f) };
            foreach (var (hardness, lift) in notes)
            {
                StreamId id = BeginGesture(0.6f, hardness, 0f);
                for (int f = 0; f < 30; f++) NextFrame(); // held 0.5 s
                _gesture.Set(id, G("lift"), lift);
                _gesture.End(id);
                for (int f = 0; f < 60; f++) NextFrame();
            }
            int frames = (int)Math.Round((Now + 0.5) * 48000);
            var (left, right) = GestureRender.Render(SynthPatch.FromJson(Patch(ReedLead).text), Tables(), _target.Events, frames);
            List<GestureNoteMeasure> m = GestureRender.Measure(left, right, _target.Phrase(frames));
            InstrumentReport.Write("S3", "S3: soft onset, hard onset, quick lift, slow lift (ReedLead)\n" + string.Join("\n", m));
            Assert.That(m.Count, Is.EqualTo(4));
            Assert.That(m[1].RiseMs, Is.LessThan(m[0].RiseMs * 0.5), "a hard onset rises faster from its first sample");
            Assert.That(m[0].RiseMs, Is.GreaterThan(40), "a soft onset: 20 ms × 2^2 = 80 ms of attack");
            Assert.That(m[3].FallMs, Is.GreaterThan(m[2].FallMs * 2.5), "lift 1 releases 4 times slower");
            Assert.That(m.All(x => x.LevelDb > -60), Is.True, "every note sounds");
        }
    }
}
