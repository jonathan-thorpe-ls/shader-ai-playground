using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.ProcGeo.Channels.Editor;
using UnityEditor.PackageManager;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.ProcGeo.Channels.Tests
{
    /// <summary>
    /// The bridge (Reactive Geometry Phase 9 M9, plan §5.6): its dependencies, the
    /// <c>surfaceTouch</c> schema, and <see cref="SurfaceTouchSource"/> on a struck surface and on
    /// touches delivered by hand (its two time rules, filters, problems, allocation).
    /// </summary>
    public sealed class SurfaceTouchSourceTests
    {
        // ------------------------------------------------------------------ dependencies

        private static readonly string[] Allowed =
        {
            "Sonosthesia.ProcGeo.Runtime", "Sonosthesia.ProcGeo.Runtime.URP", "Sonosthesia.Channels.Runtime",
            "Sonosthesia.ProcGeo.Channels",
        };

        [TestCase("Sonosthesia.ProcGeo.Channels")]
        [TestCase("Sonosthesia.ProcGeo.Channels.Editor")]
        public void TheBridgeRefersToProcGeoAndTheChannelsCoreOnly(string name)
        {
            Assembly assembly = typeof(SurfaceTouchSource).Assembly.GetName().Name == name
                ? typeof(SurfaceTouchSource).Assembly
                : typeof(SurfaceTouchSourceEditor).Assembly;
            string[] references = assembly.GetReferencedAssemblies()
                .Select(r => r.Name)
                .Where(r => r.StartsWith("Sonosthesia", StringComparison.Ordinal) && !Allowed.Contains(r))
                .ToArray();
            Assert.That(references, Is.Empty, $"{name} refers to {string.Join(", ", references)}.");
        }

        [Test]
        public void ThePackageListsProcGeoAndTheChannelsCoreOnly()
        {
            string root = PackageInfo.FindForAssembly(typeof(SurfaceTouchSource).Assembly).resolvedPath;
            string manifest = File.ReadAllText(Path.Combine(root, "package.json"));
            Assert.That(manifest, Does.Contain("\"com.sonosthesia.procgeo\": \"2.0.0\""));
            Assert.That(manifest, Does.Contain("\"com.sonosthesia.channels\": \"2.0.0\""));
            Assert.That(manifest, Does.Contain("\"version\": \"2.0.0\""));
            foreach (string other in new[] { "signals", "instrument", "sound", "midi", "link", "channels.interaction" })
                Assert.That(manifest, Does.Not.Contain($"\"com.sonosthesia.{other}"), other);
        }

        // ------------------------------------------------------------------ the schema

        [Test]
        public void TheSchemaIsTheOneThePlanNames()
        {
            Assert.That(SurfaceTouchSchema.EnsureRegistered(), Is.True);
            Assert.That(ChannelSchemas.TryGet(SurfaceTouchSchema.Name, out ChannelSchema registered), Is.True);
            Assert.That(registered, Is.SameAs(SurfaceTouchSchema.Schema));
            ChannelSchema schema = SurfaceTouchSchema.Schema;
            Assert.That(schema.Width, Is.EqualTo(29), "29 floats");
            string[] expected =
            {
                "set:Id:Fixed", "sphere:Id:Fixed", "point:Vector3:Fixed", "normal:Vector3:Fixed", "place:Vector3:Fixed",
                "incidence:Float:Fixed", "approachSpeed:Float:Fixed", "grazeSpeed:Float:Fixed", "surfaceSpeed:Float:Fixed",
                "mass:Float:Fixed", "momentum:Float:Fixed", "impulse:Float:Fixed", "radius:Float:Fixed",
                "softness:Float:Fixed", "bounciness:Float:Fixed", "colour:Color:Fixed", "depth:Float:Changing",
                "slideSpeed:Float:Changing", "partSpeed:Float:Final", "pitch:Float:Fixed",
            };
            string[] actual = new string[schema.FieldCount];
            for (int i = 0; i < schema.FieldCount; i++)
            {
                ChannelField field = schema[i];
                actual[i] = $"{field.Name}:{field.Type}:{field.Mode}";
            }
            Assert.That(actual, Is.EqualTo(expected));
            Assert.That(schema.TryGetHandle("source", out _), Is.False, "no endpoint fields");
            Assert.That(schema.TryGetHandle("actor", out _), Is.False);
            // Fields shared with the core's contact schemas mean the same and are named the same.
            foreach (string shared in new[] { "approachSpeed", "grazeSpeed", "incidence", "mass", "momentum", "partSpeed" })
                Assert.That(ChannelSchemas.Collision.TryGetHandle(shared, out _), Is.True, shared);
            Assert.That(ChannelSchemas.Touch.TryGetHandle("slideSpeed", out _), Is.True);
        }

        // ------------------------------------------------------------------ on a struck surface

        /// <summary>
        /// A probe's strike is one stream: its fields are the touch's in the world, its pitch the
        /// default, it begins at the strike's time plus the delay and ends, released, with the part
        /// speed, when the probe leaves.
        /// </summary>
        [Test]
        public void AStrikeIsOneStreamWithTheTouchInTheWorld()
        {
            using SurfaceTouchTestRig rig = new();
            rig.Host.transform.SetPositionAndRotation(new Vector3(1f, 2f, 3f), Quaternion.Euler(0f, 0f, 20f));
            rig.Host.transform.localScale = Vector3.one * 2f;
            ContactSurfaceSettings settings = rig.Surface.Settings;
            settings.tint = new Color(0.5f, 1f, 0.25f, 1f);
            rig.Surface.Settings = settings;
            rig.Frames(1.15f, 3);
            double strikeFrame = rig.Time + SurfaceTouchTestRig.FrameSeconds;
            rig.Frames(1.02f);
            Assert.That(rig.Begins, Is.Empty, "Aligned: not before the delay");
            Assert.That(rig.Source.PendingCount, Is.EqualTo(1));
            rig.Frames(1.02f, 4);
            Assert.That(rig.Begins, Has.Count.EqualTo(1));
            Assert.That(rig.Begins[0].Time, Is.EqualTo(strikeFrame + SurfaceTouchSource.DefaultDelay).Within(1e-6),
                "the strike's time (the end of the frame's one step) plus the delay");
            Transform host = rig.Host.transform;
            Vector3 point = rig.Vector(0, "point");
            Assert.That(Vector3.Distance(point, host.TransformPoint(Vector3.up)), Is.LessThan(0.05f), "at the top, in the world");
            Assert.That(Vector3.Distance(rig.Vector(0, "normal"), host.up), Is.LessThan(0.02f));
            Assert.That(rig.Float(0, "radius"), Is.EqualTo(2f * rig.Probe.Radius).Within(1e-5f), "times the host's scale");
            Assert.That(rig.Float(0, "approachSpeed"), Is.EqualTo(2f * 0.13f / (1f / 60f)).Within(0.1f), "0.13 a step, in the world");
            Assert.That(rig.Float(0, "momentum"), Is.EqualTo(rig.Float(0, "mass") * rig.Float(0, "approachSpeed")).Within(1e-3f));
            Assert.That(rig.Float(0, "incidence"), Is.GreaterThan(0.99f), "straight in");
            Assert.That(rig.Float(0, "impulse"), Is.GreaterThan(0f));
            Assert.That(rig.Float(0, "pitch"), Is.EqualTo(60f), "the default pitch");
            Assert.That(rig.Float(0, "set"), Is.Zero, "the probe is the surface's only group");
            Assert.That(rig.Float(0, "depth"), Is.EqualTo(2f * 0.03f).Within(0.01f));
            Vector3 place = rig.Vector(0, "place");
            Assert.That(place.y, Is.EqualTo(1f).Within(0.01f), "at the top of the rest bounds");
            Assert.That(Mathf.Abs(place.x) + Mathf.Abs(place.z), Is.LessThan(0.05f));
            float[] colour = rig.Field(0, "colour");
            Color sphere = rig.Probe.Colour;
            Assert.That(colour, Is.EqualTo(new[] { sphere.r * 0.5f, sphere.g, sphere.b * 0.25f, 1f }).Within(1e-5f), "times the tint");

            rig.Frames(1.15f, 5);
            Assert.That(rig.Ends, Has.Count.EqualTo(1));
            Assert.That(rig.Ends[0].Reason, Is.EqualTo(StreamEndReason.Released));
            Assert.That(rig.Ends[0].Time, Is.GreaterThan(rig.Begins[0].Time));
            Assert.That(rig.Channel.Schema.TryGetHandle(SurfaceTouchSchema.Fields.PartSpeed, out ChannelFieldHandle part), Is.True);
            Assert.That(rig.Source.Begun, Is.EqualTo(1));
            Assert.That(rig.Source.Ended, Is.EqualTo(1));
            Assert.That(rig.Source.Late, Is.Zero);
        }

        // ------------------------------------------------------------------ by hand

        private static ContactTouch Touch(int slot, uint sequence, double age, float impulse = 1f) => new()
        {
            Slot = slot,
            Group = 0,
            Sequence = sequence,
            Kind = ContactSphereKind.Free,
            Radius = 0.05f,
            Mass = 1f,
            Colour = Color.white,
            Normal = Vector3.up,
            Point = Vector3.up,
            RestPoint = Vector3.up,
            ApproachSpeed = 2f,
            Impulse = impulse,
            State = ContactTouchState.InContact,
            Age = age,
        };

        private static IContactTouchListener Listener(SurfaceTouchTestRig rig) => rig.Source;

        /// <summary>
        /// Aligned: two strikes 0.01 s apart in one delivery are two begins 0.01 s apart, at their
        /// strikes' times plus the delay. Soonest: both in the frame they arrive. A change of rule
        /// acts from the next touch.
        /// </summary>
        [Test]
        public void AlignedKeepsTheSpacingOfStrikesAndSoonestSendsAtOnce()
        {
            using SurfaceTouchTestRig rig = new();
            rig.Idle();
            double delivered = rig.Time;
            Listener(rig).TouchBegan(Touch(0, 1, 0.02));
            Listener(rig).TouchBegan(Touch(1, 1, 0.01));
            rig.Source.Timing = SurfaceTouchTiming.Soonest;
            Listener(rig).TouchBegan(Touch(2, 1, 0.02));
            rig.Source.Timing = SurfaceTouchTiming.Aligned;
            rig.Tick();
            Assert.That(rig.Begins, Has.Count.EqualTo(1), "the Soonest one, at once");
            Assert.That(rig.Begins[0].Time, Is.EqualTo(delivered).Within(1e-9));
            rig.Idle(4);
            Assert.That(rig.Begins, Has.Count.EqualTo(3));
            Assert.That(rig.Begins[1].Time, Is.EqualTo(delivered - 0.02 + SurfaceTouchSource.DefaultDelay).Within(1e-9));
            Assert.That(rig.Begins[2].Time, Is.EqualTo(delivered - 0.01 + SurfaceTouchSource.DefaultDelay).Within(1e-9));
            Assert.That(rig.Begins[2].Time - rig.Begins[1].Time, Is.EqualTo(0.01).Within(1e-9), "the strikes' spacing");
            Assert.That(rig.Source.Late, Is.Zero);
        }

        /// <summary>A touch that arrives after its time is sent at once and counted late; an end never comes before its begin.</summary>
        [Test]
        public void ALateTouchIsSentAtOnceAndAnEndNeverPrecedesItsBegin()
        {
            using SurfaceTouchTestRig rig = new();
            rig.Idle();
            double frameStart = rig.Time;
            rig.Time += SurfaceTouchTestRig.FrameSeconds;
            rig.Hub.ManualTime = rig.Time;
            Listener(rig).TouchBegan(Touch(0, 1, 0.2));
            rig.Tick();
            Assert.That(rig.Begins, Has.Count.EqualTo(1));
            Assert.That(rig.Source.Late, Is.EqualTo(1));
            Assert.That(rig.Begins[0].Time, Is.EqualTo(frameStart).Within(1e-9), "at the start of the frame it arrived in");

            Listener(rig).TouchBegan(Touch(1, 1, 0.0));
            ContactTouch ended = Touch(1, 1, 0.0);
            ended.State = ContactTouchState.Clear;
            ended.PartSpeed = 3f;
            ended.StateAge = 1.0;
            Listener(rig).TouchEnded(ended, ContactTouchEnd.Clear);
            rig.Idle(4);
            Assert.That(rig.Begins, Has.Count.EqualTo(2));
            Assert.That(rig.Ends, Has.Count.EqualTo(1));
            Assert.That(rig.Ends[0].Time, Is.EqualTo(rig.Begins[1].Time).Within(1e-9), "at its begin, not before");
        }

        /// <summary>Changes reach the stream; a touch that lasts ends timed out; a small impulse is not sent.</summary>
        [Test]
        public void ChangesFiltersAndTheLongestLife()
        {
            using SurfaceTouchTestRig rig = new();
            rig.Source.Timing = SurfaceTouchTiming.Soonest;
            rig.Source.SmallestImpulse = 0.5f;
            rig.Source.LongestLife = 0.1f;
            rig.Idle();
            Listener(rig).TouchBegan(Touch(0, 1, 0.0, impulse: 0.2f));
            Listener(rig).TouchBegan(Touch(1, 1, 0.0, impulse: 0.8f));
            rig.Tick();
            Assert.That(rig.Source.Filtered, Is.EqualTo(1));
            Assert.That(rig.Begins, Has.Count.EqualTo(1));
            ContactTouch filteredChange = Touch(0, 1, 0.0, impulse: 0.2f);
            Listener(rig).TouchChanged(filteredChange);
            ContactTouch change = Touch(1, 1, 0.0);
            change.Depth = 0.01f;
            change.SlideSpeed = 0.5f;
            Listener(rig).TouchChanged(change);
            change.Depth = 0.02f;
            Listener(rig).TouchChanged(change);
            Assert.That(rig.Source.PendingCount, Is.EqualTo(1), "one change waiting per touch, the latest; none for a touch not sent");
            rig.Idle();
            Assert.That(rig.Channel.Schema.TryGetHandle(SurfaceTouchSchema.Fields.Depth, out ChannelFieldHandle depth), Is.True);
            Assert.That(rig.Channel.TryGetStrand(rig.Begins[0].Id, out int strand), Is.True);
            Assert.That(rig.Channel.View(strand).GetFloat(depth), Is.EqualTo(0.02f).Within(1e-6f), "in the host's scale of 1");
            rig.Idle(6);
            Assert.That(rig.Ends, Has.Count.EqualTo(1));
            Assert.That(rig.Ends[0].Reason, Is.EqualTo(StreamEndReason.TimedOut));
            Assert.That(rig.Ends[0].Time - rig.Begins[0].Time, Is.EqualTo(0.1).Within(1e-6), "0.1 as a float");
            Assert.That(rig.Source.TimedOut, Is.EqualTo(1));
            ContactTouch late = Touch(1, 1, 0.0);
            late.State = ContactTouchState.Clear;
            Listener(rig).TouchEnded(late, ContactTouchEnd.Clear);
            rig.Idle();
            Assert.That(rig.Ends, Has.Count.EqualTo(1), "its stream had already ended");
        }

        /// <summary>A reset of the surface ends the streams it had begun, as reset.</summary>
        [Test]
        public void ARegenerationEndsTheStreamsAsReset()
        {
            using SurfaceTouchTestRig rig = new();
            rig.Source.Timing = SurfaceTouchTiming.Soonest;
            rig.Frames(1.15f, 2);
            rig.Frames(1.02f, 2);
            Assert.That(rig.Begins, Has.Count.EqualTo(1));
            rig.Host.SetGeneratorSettings(new IcosphereGeneratorSettings(8, 1f));
            rig.Idle();
            Assert.That(rig.Ends, Has.Count.EqualTo(1));
            Assert.That(rig.Ends[0].Reason, Is.EqualTo(StreamEndReason.Reset));
            rig.Frames(1.15f, 2);
            rig.Frames(1.02f, 1);
            Assert.That(rig.Begins, Has.Count.EqualTo(2), "still listening on the new stage");
        }

        /// <summary>What an author can get wrong is a problem, and nothing is written.</summary>
        [Test]
        public void AChannelOfAnotherSchemaIsAProblem()
        {
            using SurfaceTouchTestRig rig = new(ChannelSchemas.TouchName);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("has the schema 'touch'"));
            rig.Tick();
            Assert.That(rig.Source.Problem, Does.Contain("has the schema 'touch'"));
            rig.Frames(1.15f, 2);
            rig.Frames(1.02f, 4);
            Assert.That(rig.Begins, Is.Empty);
            Assert.That(rig.Surface.TouchListenerCount, Is.EqualTo(1), "it still listens; it writes nothing");
        }

        [Test]
        public void NoSurfaceIsAProblem()
        {
            using SurfaceTouchTestRig rig = new(withSource: false);
            GameObject lone = new("Lone Source");
            try
            {
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("No contact surface"));
                SurfaceTouchSource source = lone.AddComponent<SurfaceTouchSource>();
                source.ChannelName = SurfaceTouchTestRig.ChannelName;
                source.Tick();
                Assert.That(source.Problem, Does.StartWith("No contact surface"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(lone);
            }
        }

        /// <summary>Touches delivered, written, changed and ended, frame after frame, allocate nothing.</summary>
        [Test]
        public void WritingTouchesDoesNotAllocate()
        {
            using SurfaceTouchTestRig rig = new();
            SurfaceTouchPitch pitch = rig.Source.gameObject.AddComponent<SurfaceTouchPitch>();
            rig.Source.Pitch = pitch;
            IContactTouchListener listener = rig.Source;
            uint sequence = 0;
            void Window()
            {
                for (int i = 0; i < 32; i++)
                {
                    sequence++;
                    int slot = (int)(sequence % 16);
                    ContactTouch touch = Touch(slot, sequence, 0.01);
                    listener.TouchBegan(touch);
                    touch.Depth = 0.01f;
                    listener.TouchChanged(touch);
                    touch.State = ContactTouchState.Clear;
                    listener.TouchEnded(touch, ContactTouchEnd.Clear);
                    rig.Idle();
                }
                rig.Idle(4);
            }
            Window();
            rig.Recording = false;
            long allocated = BridgeAllocation.Steady(Window);
            Assert.That(allocated, Is.Zero, "bytes allocated by 32 touches written");
            Assert.That(rig.Source.Begun, Is.GreaterThan(32));
            Assert.That(rig.Source.Ended, Is.EqualTo(rig.Source.Begun));
            Assert.That(pitch.Given, Is.EqualTo(rig.Source.Begun), "the pitch asked once per begin");
        }
    }
}
