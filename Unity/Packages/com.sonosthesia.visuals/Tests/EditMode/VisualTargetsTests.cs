using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Signals;
using Sonosthesia.Testing;
using Sonosthesia.Visuals.Channels;
using Sonosthesia.Visuals.Signals;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals.Tests
{
    /// <summary>What Control Signals and Control Channels each do to an effect.</summary>
    public sealed class VisualTargetsTests : VisualsFixture
    {
        private static int Handle(VisualControlSlots slots, string name)
        {
            Assert.That(slots.TryGetControlSlot(ControlSignalId.FromString(name), out int handle, out _), Is.True, name);
            return handle;
        }

        // ---- signals --------------------------------------------------------------------------------

        private (VisualEffect effect, VisualControls controls, VisualEvents events, VisualPoints points, VisualControlSlots slots) Rig()
        {
            VisualEffect effect = Effect();
            var controls = effect.gameObject.AddComponent<VisualControls>();
            controls.Configure(effect, new VisualControl("amount", "Amount", VisualControlMode.TimesRest, 2f),
                new VisualControl("tint", "Tint", Color.red), new VisualControl("aim", "Aim", Vector3.up));
            var events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Burst", 10f));
            var points = effect.gameObject.AddComponent<VisualPoints>();
            points.Configure(8, 1f, new[] { effect }, null);
            var slots = effect.gameObject.AddComponent<VisualControlSlots>();
            slots.ActInEditMode = true;
            return (effect, controls, events, points, slots);
        }

        [Test]
        public void EveryPartIsASlotOfItsKind()
        {
            VisualControlSlots slots = Rig().slots;
            Assert.That(slots.Problems, Is.Empty);
            Assert.That(slots.Slots.Select(s => s.Name.ToString()), Is.EqualTo(new[]
            {
                "visual.amount", "visual.tint", "visual.aim", "visual.playRate", "visual.Burst", "visual.Burst.color", "points.pulse", "points.pulse.value"
            }));
            slots.TryGetControlSlot(ControlSignalId.FromString("visual.Burst"), out _, out ControlSlotInfo burst);
            Assert.That(burst.Kind, Is.EqualTo(ControlSignalKind.Event));
            slots.TryGetControlSlot(ControlSignalId.FromString("visual.tint"), out _, out ControlSlotInfo tint);
            Assert.That(tint.ValueType, Is.EqualTo(ControlValueTypes.IdOf<Color>()));
        }

        [Test]
        public void ACompiledGraphDrivesAControl_AndLettingGoReturnsItToRest()
        {
            var rig = Rig();
            ControlGraphBuilder builder = new();
            int input = builder.AddInput("amount", ControlSignalKind.Continuous, ControlValueType.Float, ControlCombine.Blend);
            int output = builder.AddOutput("amount", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, output, 0);
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join(", ", result.Errors));
            CompiledControlGraph graph = Owned(result.CreateAsset());
            ControlSignalTarget target = Made("target").AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            target.SetRoutes(new ControlRoute("amount", rig.slots, "visual.amount"));
            ControlSourceBinding binding = target.Bind(new AmountSource());
            binding.SetContinuous(binding.GetHandle("amount"), 3f);
            target.Evaluate(new ControlFrameHeader(0, 0, ControlPlaybackDirection.Stationary, ControlDiscontinuity.Initial));
            Assert.That(target.Problems, Is.Empty);
            Assert.That(rig.effect.GetFloat("Amount"), Is.EqualTo(6f));
            rig.slots.enabled = false;
            Assert.That(rig.effect.GetFloat("Amount"), Is.EqualTo(2f).Within(1e-5f));
        }

        private sealed class AmountSource : IControlSource
        {
            private readonly ControlInputDescriptor[] _schema = { new("amount", ControlSignalKind.Continuous, ControlValueType.Float) };
            public System.ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
        }

        [Test]
        public void EventsAndPulsesActWithWhatWasWrittenBefore()
        {
            var rig = Rig();
            Transform place = Made("place").transform;
            place.position = new Vector3(0f, 0f, 2f);
            rig.slots.Configure(null, null, null, place, default, default, 0.4f);
            rig.slots.Write(Handle(rig.slots, "points.pulse.value"), 5f);
            rig.slots.WriteEvent(Handle(rig.slots, "points.pulse"), 0f, 0.5f);
            Assert.That(rig.points.Count, Is.EqualTo(1));
            Assert.That(rig.points.TryGet(1, out VisualPoint point), Is.True);
            Assert.That(point.position, Is.EqualTo(place.position));
            Assert.That(point.strength, Is.EqualTo(0.5f));
            Assert.That(point.value, Is.EqualTo(5f));
            Assert.That(point.radius, Is.EqualTo(0.4f));
            rig.slots.WriteEvent(Handle(rig.slots, "visual.Burst"), 0f, 1f);
            Assert.That(rig.events.Sent, Is.EqualTo(1));
            rig.slots.ActInEditMode = false;
            rig.slots.WriteEvent(Handle(rig.slots, "visual.Burst"), 0f, 1f);
            Assert.That(rig.events.Sent, Is.EqualTo(1), "events act in Play Mode only");
        }

        [Test]
        public void StrongEventsLandNearerThePlace_WhenTheSlotsAim()
        {
            var rig = Rig();
            rig.slots.Configure(null, null, null, rig.slots.transform, new Vector3(4f, 4f, 0f));
            int burst = Handle(rig.slots, "visual.Burst");
            float Furthest(float aim, float strength)
            {
                rig.slots.Aim = aim;
                float furthest = 0f;
                for (int i = 0; i < 200; i++)
                {
                    rig.slots.WriteEvent(burst, 0f, strength);
                    furthest = Mathf.Max(furthest, Vector3.Distance(rig.slots.LastPlace, rig.slots.transform.position));
                }
                return furthest;
            }
            Assert.That(Furthest(0f, 1f), Is.GreaterThan(2f), "without aim the strength has no say");
            Assert.That(Furthest(0.5f, 1f), Is.InRange(1f, Mathf.Sqrt(32f) * 0.5f + 0.001f));
            Assert.That(Furthest(1f, 1f), Is.LessThan(0.001f), "the strongest lands in the middle");
            Assert.That(Furthest(1f, 0.1f), Is.GreaterThan(2f));
        }

        // ---- channels -------------------------------------------------------------------------------

        private (ControlChannelHub hub, ControlChannel channel, ChannelWriter writer) Hub(string schema, string added = "", int strands = 4)
        {
            ControlChannelHub hub = Made("hub").AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("hits", schema, added, strands, 16, tail: 1f));
            Assert.That(hub.TryGetChannel("hits", out ControlChannel channel), Is.True);
            return (hub, channel, channel.CreateWriter());
        }

        [TestCase("pointer", "world", "pressure")]
        [TestCase("collision", "point", "impulse")]
        [TestCase("touch", "position", "depth")]
        [TestCase("empty", "where", "how")]
        public void AStreamIsAPoint_WithThePlainSchemasAndOneOfATest(string schema, string position, string strength)
        {
            var (hub, channel, writer) = Hub(schema == "empty" ? ChannelSchemas.EmptyName : schema, schema == "empty" ? "where:vector3, how" : "");
            VisualPoints points = hub.gameObject.AddComponent<VisualPoints>();
            points.Configure(8, 0.5f, null, null);
            var target = hub.gameObject.AddComponent<ChannelVisualPoints>();
            target.Configure("hits", points, position, "", new ChannelRow(strength, 0f, 2f));
            Assert.That(target.Problems, Is.Empty);

            ChannelFieldHandle place = channel.Schema.GetHandle(position, ChannelFieldType.Vector3);
            ChannelFieldHandle force = channel.Schema.GetHandle(strength);
            StreamId id = writer.Begin();
            writer.Set(id, place, Vector3.right);
            writer.Set(id, force, 1f);
            hub.StepManual(0.1);
            Assert.That(points.LiveCount, Is.EqualTo(1));
            Assert.That(points.TryGet(1, out VisualPoint point), Is.True);
            Assert.That(point.position, Is.EqualTo(Vector3.right));
            Assert.That(point.strength, Is.EqualTo(0.5f).Within(1e-5f));
            if (channel.Schema[channel.Schema.Fields.ToArray().ToList().FindIndex(f => f.Name == position)].Mode == ChannelFieldMode.Changing)
            {
                writer.Set(id, place, Vector3.left);
                hub.StepManual(0.2);
                points.TryGet(1, out point);
                Assert.That(point.position, Is.EqualTo(Vector3.left));
            }
            writer.End(id);
            hub.StepManual(0.3);
            Assert.That(points.LiveCount, Is.Zero);
            Assert.That(points.Count, Is.EqualTo(1), "the point fades by the points' own time");
        }

        [Test]
        public void AStreamSendsAtItsBegin_WhileItLives_AndAtItsEnd()
        {
            var (hub, _, writer) = Hub("pointer");
            VisualEvents events = Effect().gameObject.AddComponent<VisualEvents>();
            events.Configure(events.GetComponent<VisualEffect>(), true, new VisualEvent("Burst", 10f));
            var target = hub.gameObject.AddComponent<ChannelVisualEvents>();
            target.Configure("hits", events, "Burst", "Burst", 0.25f, "world", "", new ChannelRow("pressure"));
            Assert.That(target.Problems, Is.Empty);
            StreamId id = writer.Begin();
            hub.StepManual(0.0);
            Assert.That(events.Sent, Is.EqualTo(1));
            for (int frame = 1; frame <= 100; frame++) hub.StepManual(frame * 0.01);
            Assert.That(events.Sent, Is.EqualTo(5), "at 0, 0.25, 0.5, 0.75 and 1 s");
            writer.End(id);
            hub.StepManual(1.01);
            hub.StepManual(1.5);
            Assert.That(events.Sent, Is.EqualTo(6));
        }

        [Test]
        public void AStreamInFlightIsTakenUp_AndLetGoWithTheTarget()
        {
            var (hub, _, writer) = Hub("pointer");
            writer.Begin();
            hub.StepManual(0.1);
            VisualPoints points = hub.gameObject.AddComponent<VisualPoints>();
            points.Configure(8, 0.5f, null, null);
            var target = hub.gameObject.AddComponent<ChannelVisualPoints>();
            target.Configure("hits", points);
            Assert.That(points.LiveCount, Is.EqualTo(1));
            target.Configure("nothing", points);
            Assert.That(points.LiveCount, Is.Zero);
            Assert.That(target.Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void AMissingFieldIsAProblem_AndTheRestWorks()
        {
            var (hub, _, writer) = Hub("pointer");
            VisualPoints points = hub.gameObject.AddComponent<VisualPoints>();
            points.Configure(8, 0.5f, null, null);
            var target = hub.gameObject.AddComponent<ChannelVisualPoints>();
            target.Configure("hits", points, "world", "", new ChannelRow("weight"), new ChannelRow("world.y"));
            Assert.That(target.Problems, Has.Count.EqualTo(1));
            Assert.That(target.Problems[0], Does.Contain("weight"));
            writer.Begin();
            hub.StepManual(0.1);
            Assert.That(points.LiveCount, Is.EqualTo(1));
        }

        [Test]
        public void SteadyStreamsAllocateNothing()
        {
            var (hub, channel, writer) = Hub("pointer", strands: 16);
            VisualEffect effect = Effect();
            VisualEvents events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Burst", 10f));
            VisualPoints points = effect.gameObject.AddComponent<VisualPoints>();
            points.Configure(16, 0.05f, new[] { effect }, null);
            var toPoints = hub.gameObject.AddComponent<ChannelVisualPoints>();
            toPoints.Configure("hits", points, "world", "", new ChannelRow("pressure"));
            var toEvents = hub.gameObject.AddComponent<ChannelVisualEvents>();
            toEvents.Configure("hits", events, "Burst", "", 0.02f, "world", "", new ChannelRow("pressure"));
            ChannelFieldHandle world = channel.Schema.GetHandle("world");
            double time = 0;
            long allocated = AllocationProbe.SteadyAllocation(() =>
            {
                for (int frame = 0; frame < 100; frame++)
                {
                    StreamId id = writer.Begin();
                    writer.Set(id, world, Vector3.one);
                    hub.StepManual(time += 0.01);
                    toPoints.Refresh();
                    points.Step(0.01f);
                    writer.End(id);
                    hub.StepManual(time += 0.01);
                    effect.Simulate(0.01f);
                }
            });
            Assert.That(allocated, Is.Zero);
        }

        // ---- the dependencies ------------------------------------------------------------------------

        private sealed class Definition
        {
            public string name = "";
            public string[] references = { };
        }

        [Test]
        public void TheAssembliesReferToWhatTheDesignSays()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["Sonosthesia.Visuals"] = new[] { "Unity.VisualEffectGraph.Runtime" },
                ["Sonosthesia.Visuals.Signals"] = new[] { "Sonosthesia.Visuals", "Sonosthesia.Signals.Runtime" },
                ["Sonosthesia.Visuals.Channels"] = new[] { "Sonosthesia.Visuals", "Sonosthesia.Channels.Runtime" },
                ["Sonosthesia.Visuals.Editor"] = new[]
                {
                    "Sonosthesia.Visuals", "Sonosthesia.Visuals.Signals", "Sonosthesia.Visuals.Channels", "Sonosthesia.Signals.Runtime", "Sonosthesia.Channels.Runtime"
                }
            };
            string[] files = Directory.GetFiles(Path.GetFullPath("Packages/com.sonosthesia.visuals"), "*.asmdef", SearchOption.AllDirectories);
            foreach (string file in files)
            {
                var definition = new Definition();
                EditorJsonUtility.FromJsonOverwrite(File.ReadAllText(file), definition);
                if (definition.name.Contains(".Tests")) continue;
                Assert.That(expected.TryGetValue(definition.name, out string[] references), Is.True, definition.name);
                Assert.That(definition.references, Is.EquivalentTo(references), definition.name);
                expected.Remove(definition.name);
            }
            Assert.That(expected.Keys, Is.Empty);
        }
    }
}
