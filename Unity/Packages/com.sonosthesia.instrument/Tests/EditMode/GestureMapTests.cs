using System;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Channels.Tests;
using UnityEngine;
using C = Sonosthesia.Channels.ChannelSchemas.CollisionFields;
using T = Sonosthesia.Channels.ChannelSchemas.TouchFields;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>The gesture schema, the mapping and the gesture map (plan M2, M3), against contacts of known answer.</summary>
    public sealed class GestureMapTests : GestureFixture
    {
        private const float Tolerance = 1e-4f;

        private static float LogShare(float momentum) =>
            Mathf.Clamp01(Mathf.Log(Mathf.Clamp(momentum, GestureMappings.MomentumFrom, GestureMappings.MomentumTo) / GestureMappings.MomentumFrom)
                          / Mathf.Log(GestureMappings.MomentumTo / GestureMappings.MomentumFrom));

        // ------------------------------------------------------------------ the schema

        [Test]
        public void TheGestureSchemaIsRegisteredWithItsTenFields()
        {
            Assert.That(ChannelSchemas.TryGet(GestureSchema.Name, out ChannelSchema schema), Is.True);
            Assert.That(schema, Is.SameAs(GestureSchema.Schema));
            Assert.That(schema.FieldCount, Is.EqualTo(10));
            string[] names = { "pitch", "energy", "hardness", "brightness", "pressure", "motion", "twist", "damping", "position", "lift" };
            Assert.That(schema.Fields.ToArray().Select(f => f.Name), Is.EqualTo(names));
            Assert.That(schema.GetHandle("position").Type, Is.EqualTo(ChannelFieldType.Vector2));
            for (int f = 0; f < GestureSchema.FieldCount; f++)
            {
                GestureField field = (GestureField)f;
                string name = GestureSchema.FieldName(field, out _);
                Assert.That(schema.GetHandle(name).Mode, Is.EqualTo(GestureSchema.ModeOf(field)), name);
            }
            Assert.That(GestureSchema.NeutralOf(GestureField.Energy), Is.EqualTo(0.5f));
            Assert.That(GestureSchema.NeutralOf(GestureField.Pressure), Is.EqualTo(0f));
            GestureSchema.RangeOf(GestureField.Twist, out float min, out float max);
            Assert.That((min, max), Is.EqualTo((-1f, 1f)));
        }

        [Test]
        public void TheGestureSchemaHasNoSynthesizerTerm()
        {
            // Rule 4: the gesture channel speaks of the meeting, never of a synthesizer.
            string[] synthesizer = { "attack", "decay", "release", "cutoff", "velocity", "level", "pan", "resonance", "gain" };
            foreach (ChannelField field in GestureSchema.Schema.Fields)
                Assert.That(synthesizer, Has.No.Member(field.Name));
        }

        // ------------------------------------------------------------------ collision, known answers

        [Test]
        public void ACollisionGivesTheGestureItsFieldsSay()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()));
            StreamView g = Strike((C.Momentum, 0.2f), (C.Incidence, 1f), (C.SourceHardness, 0.9f), (C.ActorHardness, 0.6f),
                (C.ActorSharpness, 0.8f), (C.GrazeSpeed, 0.5f), (C.Force, 5f), (C.SlideSpeed, 0.25f), (C.Twist, 45f));

            Assert.That(Read(g, GestureField.Energy), Is.EqualTo(LogShare(0.2f)).Within(Tolerance));
            Assert.That(Read(g, GestureField.Hardness), Is.EqualTo(Mathf.Pow(1f * 0.9f * 0.6f * 0.8f, 0.25f)).Within(Tolerance));
            Assert.That(Read(g, GestureField.Brightness), Is.EqualTo(Mathf.Lerp(0.1f, 0.9f, 0.8f) + 0.4f * 0.25f).Within(Tolerance));
            Assert.That(Read(g, GestureField.Pressure), Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(Read(g, GestureField.Motion), Is.EqualTo(0.25f).Within(Tolerance));
            Assert.That(Read(g, GestureField.Twist), Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(Read(g, GestureField.Damping), Is.EqualTo(Mathf.Pow(0.2f * 0.4f * 0.5f, 1f / 3f)).Within(Tolerance));
            Assert.That(Read(g, GestureField.Lift), Is.EqualTo(0f), "lift is final");
            Assert.That(Read(g, GestureField.Pitch), Is.EqualTo(GestureSchema.DefaultPitch));
            Assert.That(Map.Problems, Is.Empty, string.Join("\n", Map.Problems));
        }

        [Test]
        public void APerpendicularStrikeIsHarderThanAGrazingOneOfTheSameMomentum()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()));
            // Neutral bodies (a source writes 0.5 where there is no profile).
            (string, float)[] bodies = { (C.SourceHardness, 0.5f), (C.ActorHardness, 0.5f), (C.ActorSharpness, 0.5f) };
            float hard = Read(Strike(bodies.Append((C.Momentum, 0.3f)).Append((C.Incidence, 1f)).ToArray()), GestureField.Hardness);
            float graze = Read(Strike(bodies.Append((C.Momentum, 0.3f)).Append((C.Incidence, 0.2f)).ToArray()), GestureField.Hardness);
            Assert.That(hard, Is.GreaterThan(graze));
        }

        [Test]
        public void TwiceTheMomentumIsMoreEnergy()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()));
            float[] energies = new[] { 0.02f, 0.04f, 0.08f, 0.16f, 0.32f, 0.64f, 1.28f }
                .Select(m => Read(Strike((C.Momentum, m), (C.Incidence, 1f)), GestureField.Energy)).ToArray();
            for (int i = 1; i < energies.Length; i++) Assert.That(energies[i], Is.GreaterThan(energies[i - 1]), $"step {i}");
            // Logarithmic: equal ratios are equal steps.
            Assert.That(energies[2] - energies[1], Is.EqualTo(energies[1] - energies[0]).Within(1e-4f));
        }

        [Test]
        public void TheChangingFieldsFollowTheContactAndLiftIsSetAtTheEnd()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()), gestureTail: 1f);
            StreamId contact = BeginContact((C.Momentum, 0.1f), (C.Force, 2f));
            NextFrame();
            Assert.That(Read(GestureOf(contact), GestureField.Pressure), Is.EqualTo(0.2f).Within(Tolerance));
            Set(contact, (C.Force, 8f), (C.SlideSpeed, 0.5f), (C.Twist, -90f));
            NextFrame();
            StreamView g = GestureOf(contact);
            Assert.That(Read(g, GestureField.Pressure), Is.EqualTo(0.8f).Within(Tolerance));
            Assert.That(Read(g, GestureField.Motion), Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(Read(g, GestureField.Twist), Is.EqualTo(-1f).Within(Tolerance));
            float energy = Read(g, GestureField.Energy);

            // Fixed fields do not move with later writes.
            Set(contact, (C.PartSpeed, 1f));
            Contact.End(contact);
            NextFrame();
            Assert.That(g.IsReleased, Is.True);
            Assert.That(Read(g, GestureField.Lift), Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(Read(g, GestureField.Energy), Is.EqualTo(energy));
            Assert.That(g.EndReason, Is.EqualTo(StreamEndReason.Released));
        }

        [Test]
        public void AStreamEndedInTheFrameItBeganHasItsGestureAndItsLift()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()), gestureTail: 1f);
            StreamId contact = BeginContact((C.Momentum, 0.5f), (C.PartSpeed, 2f));
            Contact.End(contact);
            NextFrame();
            ControlChannel gestures = Channel(Gestures);
            Assert.That(gestures.Begun.Length, Is.EqualTo(1));
            Assert.That(gestures.Ended.Length, Is.EqualTo(1));
            StreamView g = gestures.View(gestures.Begun[0].Strand);
            Assert.That(Read(g, GestureField.Lift), Is.EqualTo(1f).Within(Tolerance));
            Assert.That(Read(g, GestureField.Energy), Is.EqualTo(LogShare(0.5f)).Within(Tolerance));
        }

        // ------------------------------------------------------------------ touch

        [Test]
        public void ATouchGivesTheGestureItsFieldsSay()
        {
            Build(ChannelSchemas.TouchName, Keep(GestureMappings.DefaultTouch()));
            StreamView g = Strike((T.Momentum, 0.05f), (T.Incidence, 0.5f), (T.SourceHardness, 0.5f), (T.ActorHardness, 0.5f),
                (T.ActorSharpness, 0.5f), (T.Depth, 0.015f), (T.SlideSpeed, 1.5f), (T.Twist, -45f));
            Assert.That(Read(g, GestureField.Energy), Is.EqualTo(LogShare(0.05f)).Within(Tolerance));
            Assert.That(Read(g, GestureField.Hardness), Is.EqualTo(0.5f).Within(Tolerance), "neutral bodies at a medium incidence are neutral");
            Assert.That(Read(g, GestureField.Brightness), Is.EqualTo(0.5f).Within(Tolerance), "a neutral striker that does not graze is neutral");
            Assert.That(Read(g, GestureField.Pressure), Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(Read(g, GestureField.Motion), Is.EqualTo(1f).Within(Tolerance), "clamped");
            Assert.That(Read(g, GestureField.Twist), Is.EqualTo(-0.5f).Within(Tolerance));
            Assert.That(Map.Problems, Is.Empty, string.Join("\n", Map.Problems));
        }

        [Test]
        public void TheDefaultMappingsResolveEveryTermOnTheirSchemas()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()));
            Assert.That(Map.Problems, Is.Empty, string.Join("\n", Map.Problems));
            Assert.That(GestureMappings.DefaultCollision().Fields.Count, Is.EqualTo(10), "every field but the pitch, position as two");
        }

        // ------------------------------------------------------------------ problems

        [Test]
        public void AMappingThatNamesAMissingFieldIsReportedAndTheFieldStaysOnItsOtherTerms()
        {
            // The collision mapping read on a touch channel: 'force' is not a touch field.
            Build(ChannelSchemas.TouchName, Keep(GestureMappings.DefaultCollision()));
            string problems = string.Join("\n", Map.Problems);
            Assert.That(problems, Does.Contain("'Pressure', term 1: 'force' is not a field of 'touch'"));
            Assert.That(problems, Does.Contain("written for 'collision'"));
            Assert.That(problems, Does.Contain("'Pressure': no term resolved"));
            StreamView g = Strike((T.Momentum, 0.2f), (T.ActorSharpness, 0f), (T.ActorHardness, 0f));
            Assert.That(Read(g, GestureField.Pressure), Is.EqualTo(0f), "neutral");
            Assert.That(Read(g, GestureField.Energy), Is.EqualTo(LogShare(0.2f)).Within(Tolerance), "the other fields still map");
        }

        [Test]
        public void AVectorFieldWithoutAComponentIsReported()
        {
            GestureMapping mapping = Keep(ScriptableObject.CreateInstance<GestureMapping>());
            mapping.Configure("collision", "",
                new GestureFieldMapping(GestureField.Motion, GestureCombine.Largest, new GestureTerm("relativeVelocity", 0f, 1f)),
                new GestureFieldMapping(GestureField.Pressure, GestureCombine.Largest, new GestureTerm("relativeVelocity.y", -2f, 0f)),
                new GestureFieldMapping(GestureField.Pitch, GestureCombine.Largest, new GestureTerm("speed", 0f, 1f)));
            Build(ChannelSchemas.CollisionName, mapping);
            string problems = string.Join("\n", Map.Problems);
            Assert.That(problems, Does.Contain("is a Vector3 field: name one component"));
            Assert.That(problems, Does.Contain("the pitch is the contact's"));
            StreamId id = Contact.Begin();
            Contact.Set(id, In(C.RelativeVelocity), new Vector3(0f, -1f, 0f));
            NextFrame();
            Assert.That(Read(GestureOf(id), GestureField.Pressure), Is.EqualTo(0.5f).Within(Tolerance), "relativeVelocity.y read");
        }

        [Test]
        public void NoMappingGivesNeutralGesturesAndSaysSo()
        {
            Build(ChannelSchemas.CollisionName, null);
            Assert.That(string.Join("\n", Map.Problems), Does.Contain("No gesture mapping"));
            StreamView g = Strike((C.Momentum, 2f));
            for (int f = 0; f < GestureSchema.FieldCount; f++)
                Assert.That(Read(g, (GestureField)f), Is.EqualTo(GestureSchema.NeutralOf((GestureField)f)), ((GestureField)f).ToString());
        }

        // ------------------------------------------------------------------ pitch and position

        [Test]
        public void ThePitchIsThatOfTheObjectHit()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()), defaultPitch: 50f);
            GameObject bar = Made("Bar");
            InteractionEndpoint endpoint = bar.AddComponent<InteractionEndpoint>();
            GameObject child = Made("Child");
            child.transform.SetParent(bar.transform);
            InteractionEndpoint childEndpoint = child.AddComponent<InteractionEndpoint>();
            bar.AddComponent<ContactPitch>().Configure(64.5f);
            GameObject plain = Made("Plain");
            InteractionEndpoint plainEndpoint = plain.AddComponent<InteractionEndpoint>();

            StreamView onBar = Strike((C.Momentum, 0.1f), (C.Source, endpoint.Id));
            Assert.That(Read(onBar, GestureField.Pitch), Is.EqualTo(64.5f));
            StreamView onChild = Strike((C.Momentum, 0.1f), (C.Source, childEndpoint.Id));
            Assert.That(Read(onChild, GestureField.Pitch), Is.EqualTo(64.5f), "found above the endpoint");
            StreamView onPlain = Strike((C.Momentum, 0.1f), (C.Source, plainEndpoint.Id));
            Assert.That(Read(onPlain, GestureField.Pitch), Is.EqualTo(50f), "the map's default");
            StreamView onActor = Strike((C.Momentum, 0.1f), (C.Actor, endpoint.Id));
            Assert.That(Read(onActor, GestureField.Pitch), Is.EqualTo(50f), "the actor's pitch is not read");
        }

        [Test]
        public void APitchedContactGivesItsOwnPitchBeforeTheObjects()
        {
            // A mapping written for 'collision' reads 'pitchedCollision' with no problem (Phase 2 §5.1).
            Build(ChannelSchemas.PitchedCollisionName, Keep(GestureMappings.DefaultCollision()), defaultPitch: 50f);
            Assert.That(Map.Problems, Is.Empty, string.Join("\n", Map.Problems));
            GameObject bar = Made("Bar");
            InteractionEndpoint endpoint = bar.AddComponent<InteractionEndpoint>();
            bar.AddComponent<ContactPitch>().Configure(64f);

            StreamView carried = Strike((C.Momentum, 0.1f), (C.Source, endpoint.Id), (ChannelSchemas.PitchedFields.Pitch, 61.5f));
            Assert.That(Read(carried, GestureField.Pitch), Is.EqualTo(61.5f), "the stream's pitch, not the object's");
            StreamView clamped = Strike((C.Momentum, 0.1f), (ChannelSchemas.PitchedFields.Pitch, 140f));
            Assert.That(Read(clamped, GestureField.Pitch), Is.EqualTo(127f), "held to 0 to 127");
        }

        [Test]
        public void ThePitchIsCopiedFromAnySchemaWithAFloatPitch()
        {
            // As Reactive Geometry Phase 9's 'surfaceTouch': a schema of another package, with 'pitch' and no 'source'.
            const string name = "instrumentTest.surface";
            if (!ChannelSchemas.TryGet(name, out _))
                Assert.That(ChannelSchemas.Register(ChannelSchema.Create(name,
                    ChannelFieldDefinition.Fixed("pitch"), ChannelFieldDefinition.Changing("depth")), out string error), Is.True, error);
            GestureMapping mapping = Keep(ScriptableObject.CreateInstance<GestureMapping>());
            mapping.Configure(name, "A test mapping for a schema with a pitch.",
                new GestureFieldMapping(GestureField.Pressure, GestureCombine.Largest, new GestureTerm("depth", 0f, 1f)));
            Build(name, mapping, defaultPitch: 50f);
            Assert.That(Map.Problems, Is.Empty, string.Join("\n", Map.Problems));

            StreamView g = Strike(("pitch", 66.25f), ("depth", 0.5f));
            Assert.That(Read(g, GestureField.Pitch), Is.EqualTo(66.25f));
            Assert.That(Read(g, GestureField.Pressure), Is.EqualTo(0.5f).Within(Tolerance));
        }

        [Test]
        public void AMappingFitsItsSchemaItsExtensionsAndItsPitchedForm()
        {
            Assert.That(GestureMap.Fits("collision", "collision"), Is.True);
            Assert.That(GestureMap.Fits("collision", "collision+glow"), Is.True);
            Assert.That(GestureMap.Fits("collision", "pitchedCollision"), Is.True);
            Assert.That(GestureMap.Fits("touch", "pitchedTouch"), Is.True);
            Assert.That(GestureMap.Fits("touch", "pitchedCollision"), Is.False);
            Assert.That(GestureMap.Fits("collision", "touch"), Is.False);
            Build(ChannelSchemas.PitchedTouchName, Keep(GestureMappings.DefaultCollision()));
            Assert.That(string.Join("\n", Map.Problems), Does.Contain("is written for 'collision' and reads 'pitchedTouch'"));
        }

        [Test]
        public void ThePositionIsWhereOnTheObjectAlongItsTwoLongestAxes()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()));
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Keep(bar);
            bar.transform.position = new Vector3(1f, 0f, 0f);
            bar.transform.localScale = new Vector3(0.2f, 0.1f, 2f); // longest z, then x
            InteractionEndpoint endpoint = bar.AddComponent<InteractionEndpoint>();
            StreamId id = Contact.Begin();
            Contact.SetId(id, In(C.Source), endpoint.Id);
            Contact.Set(id, In(C.Point), new Vector3(1.05f, 0.05f, -0.5f));
            NextFrame();
            StreamView g = GestureOf(id);
            Assert.That(Read(g, GestureField.PositionX), Is.EqualTo(-0.5f).Within(1e-4f), "along z, the longest");
            Assert.That(Read(g, GestureField.PositionY), Is.EqualTo(0.5f).Within(1e-4f), "along x, the second");
        }

        [Test]
        public void ATouchPositionIsReadInTheVolumesFrame()
        {
            Build(ChannelSchemas.TouchName, Keep(GestureMappings.DefaultTouch()));
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Keep(pad);
            pad.transform.localScale = new Vector3(1f, 0.1f, 0.5f);
            InteractionEndpoint endpoint = pad.AddComponent<InteractionEndpoint>();
            StreamId id = Contact.Begin();
            Contact.SetId(id, In(T.Source), endpoint.Id);
            Contact.Set(id, In(T.Position), new Vector3(0.25f, 0.05f, 0.125f));
            NextFrame();
            StreamView g = GestureOf(id);
            Assert.That(Read(g, GestureField.PositionX), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(Read(g, GestureField.PositionY), Is.EqualTo(0.5f).Within(1e-4f));
            Contact.Set(id, In(T.Position), new Vector3(-0.5f, 0.05f, 0f));
            NextFrame();
            Assert.That(Read(GestureOf(id), GestureField.PositionX), Is.EqualTo(-1f).Within(1e-4f), "position is changing for a touch");
        }

        // ------------------------------------------------------------------ editing while it runs

        [Test]
        public void AMappingEditedWhileItRunsIsReadAtTheNextStep()
        {
            GestureMapping mapping = Keep(GestureMappings.DefaultCollision());
            Build(ChannelSchemas.CollisionName, mapping);
            StreamId held = BeginContact((C.Momentum, 0.1f), (C.Force, 5f));
            NextFrame();
            Assert.That(Read(GestureOf(held), GestureField.Pressure), Is.EqualTo(0.5f).Within(Tolerance));

            mapping.Find(GestureField.Pressure).terms[0].to = 20f;
            mapping.MarkChanged();
            NextFrame(); // the map sees the change and asks to configure again
            NextFrame();
            Assert.That(Read(GestureOf(held), GestureField.Pressure), Is.EqualTo(0.25f).Within(Tolerance), "a stream in flight");
            Assert.That(Read(Strike((C.Force, 10f)), GestureField.Pressure), Is.EqualTo(0.5f).Within(Tolerance), "a new stream");
        }

        [Test]
        public void TheMappingShowsItsPresentValues()
        {
            GestureMapping mapping = Keep(GestureMappings.DefaultCollision());
            Build(ChannelSchemas.CollisionName, mapping);
            Strike((C.Momentum, 0.2f), (C.Incidence, 1f), (C.Force, 5f));
            Assert.That(mapping.Present(GestureField.Energy), Is.EqualTo(LogShare(0.2f)).Within(Tolerance));
            Assert.That(mapping.Present(GestureField.Pressure), Is.EqualTo(0.5f).Within(Tolerance));
            int hardness = mapping.Fields.ToList().FindIndex(f => f.field == GestureField.Hardness);
            Assert.That(mapping.PresentTerm(hardness, 3), Is.EqualTo(1f), "the incidence term");
        }

        // ------------------------------------------------------------------ steady state

        [Test]
        public void TheMapAllocatesNothingInSteadyState()
        {
            Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()));
            for (int i = 0; i < 6; i++) BeginContact((C.Momentum, 0.1f * (i + 1)), (C.Force, i), (C.SlideSpeed, 0.1f * i));
            double time = Now;
            long bytes = SteadyBytes(ref time, 60, 200);
            Assert.That(bytes, Is.EqualTo(0), "bytes in 200 frames with six live streams");
        }
    }
}
