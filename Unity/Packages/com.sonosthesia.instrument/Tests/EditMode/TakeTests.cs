using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using C = Sonosthesia.Channels.ChannelSchemas.CollisionFields;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>
    /// Takes and the harness (plan M5, D13): a recorded take plays back as the same streams,
    /// through JSON; a take loops; a take of another schema is refused; the harness plays a take
    /// through two mappings the same way twice, and its measures follow the take.
    /// </summary>
    public sealed class TakeTests : GestureFixture
    {
        private void StepWith(TakePlayer player, double time)
        {
            Hub.ManualTime = time;
            player.Tick();
            Hub.StepManual(time);
        }

        [Test]
        public void ARecordedTakePlaysBackAsTheSameStreams()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()));
            ChannelTakeRecorder recorder = new();
            recorder.Start(Channel(Contacts), Now);
            StreamId a = BeginContact((C.Momentum, 0.4f), (C.Incidence, 0.9f));
            NextFrame();
            StreamId b = BeginContact((C.Momentum, 1.2f));
            for (int i = 1; i <= 6; i++)
            {
                Set(a, (C.SlideSpeed, 0.1f * i), (C.Force, i));
                NextFrame();
            }
            Set(a, (C.PartSpeed, 0.7f));
            Contact.End(a);
            NextFrame();
            Contact.End(b, StreamEndReason.TimedOut);
            NextFrame();
            NextFrame();
            ChannelTake first = ChannelTake.FromJson(recorder.Stop().ToJson());

            Assert.That(first.schema, Is.EqualTo(ChannelSchemas.CollisionName));
            Assert.That(first.streams.Count, Is.EqualTo(2));
            Assert.That(first.streams[0].begin, Is.EqualTo(Frame).Within(1e-9), "the begin at the frame it was written in");
            Assert.That(first.streams[0].rows.Count, Is.EqualTo(8), "a row at the begin, at each step and at the end");
            Assert.That(first.streams[1].reason, Is.EqualTo(StreamEndReason.TimedOut));

            TakePlayer player = Add<TakePlayer>("player");
            Enable(player);
            player.Play(first, Contacts);
            double origin = Now + Frame;
            ChannelTakeRecorder again = new();
            again.Start(Channel(Contacts), origin);
            for (double t = origin; t < origin + first.duration + 0.1; t += Frame) StepWith(player, t);
            ChannelTake second = again.Stop();

            Assert.That(player.Problem, Is.Null);
            Assert.That(second.streams.Count, Is.EqualTo(first.streams.Count));
            for (int s = 0; s < first.streams.Count; s++)
            {
                ChannelTake.Stream x = first.streams[s], y = second.streams[s];
                Assert.That(y.begin, Is.EqualTo(x.begin).Within(1e-6), $"stream {s} begins at its time");
                Assert.That(y.end, Is.EqualTo(x.end).Within(1e-6), $"stream {s} ends at its time");
                Assert.That(y.reason, Is.EqualTo(x.reason));
                Assert.That(y.rows.Count, Is.EqualTo(x.rows.Count), $"stream {s}: one row per step");
                for (int r = 0; r < x.rows.Count; r++)
                    Assert.That(y.rows[r].values, Is.EqualTo(x.rows[r].values).Within(1e-6f), $"stream {s}, row {r}");
            }
        }

        [Test]
        public void ATakeLoopsAfterItsGap()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()));
            ChannelTake take = new TakeBuilder(ChannelSchemas.Collision).Hold(0.1, 0.2, v => v.Set(C.Momentum, 0.5f)).Take;
            TakePlayer player = Add<TakePlayer>("player");
            Enable(player);
            player.Play(take, Contacts, looping: true, silence: 0.2f);
            Assert.That(player.Period, Is.EqualTo(0.5).Within(1e-6));
            double origin = Now + Frame;
            for (double t = origin; t < origin + 1.45; t += Frame) StepWith(player, t);
            Assert.That(player.StreamsBegun, Is.EqualTo(3), "at 0.1, 0.6 and 1.1 s");
            Assert.That(Map.GesturesBegun, Is.EqualTo(3), "each pass is a gesture");
        }

        [Test]
        public void ATakeOfAnotherSchemaIsRefusedAndSaysWhy()
        {
            Build(ChannelSchemas.TouchName, Keep(GestureMappings.DefaultTouch()));
            ChannelTake take = new TakeBuilder(ChannelSchemas.Collision).Hold(0, 0.1, v => v.Set(C.Momentum, 0.5f)).Take;
            TakePlayer player = Add<TakePlayer>("player");
            Enable(player);
            player.Play(take, Contacts);
            StepWith(player, Now + Frame);
            StepWith(player, Now + 2 * Frame);
            Assert.That(player.Problem, Does.Contain("Field"));
            Assert.That(player.StreamsBegun, Is.Zero);
        }

        private static ChannelTake ThreeStrikes(params float[] momenta)
        {
            TakeBuilder builder = new(ChannelSchemas.Collision);
            for (int i = 0; i < momenta.Length; i++)
            {
                float m = momenta[i];
                builder.Hold(0.2 + i * 0.8, 0.15, v => v
                    .Set(C.Momentum, m).Set(C.Incidence, 1f)
                    .Set(C.SourceHardness, 0.5f).Set(C.ActorHardness, 0.5f).Set(C.ActorSharpness, 0.5f));
            }
            return builder.Take;
        }

        [Test]
        public void TheHarnessPlaysATakeTheSameWayTwiceAndFollowsIt()
        {
            ChannelTake take = ThreeStrikes(0.03f, 0.2f, 1.5f);
            GestureMapping mapping = Keep(GestureMappings.DefaultCollision());
            SoundMapping sound = Keep(GestureToVoiceTests.MakeMapping());
            SynthPatch patch = SynthPatch.FromJson(GestureToVoiceTests.Patch(GestureToVoiceTests.ReedLead).text);
            var tables = GestureToVoiceTests.Tables();

            GestureHarness.Result one = GestureHarness.Run(take, mapping, sound, patch, tables);
            GestureHarness.Result two = GestureHarness.Run(take, mapping, sound, patch, tables);
            InstrumentReport.Write("M5-Harness", "M5: three strikes of momentum 0.03, 0.2, 1.5 (ReedLead, default collision mapping)\n" + string.Join("\n", one.Measures));

            Assert.That(one.Problems, Is.Empty, string.Join("; ", one.Problems));
            Assert.That(one.GesturesBegun, Is.EqualTo(3));
            Assert.That(one.Notes.Count, Is.EqualTo(3));
            Assert.That(one.Measures.Count, Is.EqualTo(3));
            Assert.That(two.Target.Events.Select(e => (e.kind, e.time, e.voiceId, e.value0, e.value1)),
                Is.EqualTo(one.Target.Events.Select(e => (e.kind, e.time, e.voiceId, e.value0, e.value1))), "the same events");
            Assert.That(two.Left, Is.EqualTo(one.Left), "the same samples");

            List<float> energy = one.Gestures.Select(g => g[(int)GestureField.Energy]).ToList();
            Assert.That(energy, Is.Ordered.Ascending, "more momentum, more energy");
            Assert.That(one.Notes.Select(n => n.Velocity), Is.Ordered.Ascending);
            Assert.That(one.Measures.Select(m => m.LevelDb), Is.Ordered.Ascending, "and louder");
            Assert.That(one.Notes[1].Start - one.Notes[0].Start, Is.EqualTo(0.8 * 48000).Within(1), "the take's spacing to the sample");
        }
    }
}
