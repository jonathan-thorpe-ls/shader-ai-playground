using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// Spike S1 of Control Channels Phase 6 (plan §5.1): what physics tells a script at the first
    /// contact, while it lasts and when it ends, with <see cref="Physics.reuseCollisionCallbacks"/>
    /// on. Explicit: it reports to <c>Temp/ChannelsSpikes</c> and asserts nothing the sources
    /// rely on; <see cref="CollisionDetailTests"/> holds those assertions.
    /// </summary>
    [Explicit]
    public sealed class ContactSpikes
    {
        private const float Step = 0.02f;
        private readonly List<Object> _made = new();
        private SimulationMode _mode;
        private bool _reuse;
        private Vector3 _gravity;
        private float _bounceThreshold;

        [SetUp]
        public void SetUp()
        {
            _mode = Physics.simulationMode;
            _reuse = Physics.reuseCollisionCallbacks;
            _gravity = Physics.gravity;
            _bounceThreshold = Physics.bounceThreshold;
            Physics.simulationMode = SimulationMode.Script;
            Physics.reuseCollisionCallbacks = true;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
            Physics.simulationMode = _mode;
            Physics.reuseCollisionCallbacks = _reuse;
            Physics.gravity = _gravity;
            Physics.bounceThreshold = _bounceThreshold;
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        private ContactRecorder Floor()
        {
            GameObject floor = Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.name = "floor";
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            return floor.AddComponent<ContactRecorder>();
        }

        private Rigidbody Ball(Vector3 position, Vector3 velocity, float mass, float bounciness, bool gravity)
        {
            GameObject ball = Made(GameObject.CreatePrimitive(PrimitiveType.Sphere));
            ball.name = "ball";
            ball.transform.position = position;
            if (bounciness > 0f)
            {
                PhysicsMaterial material = Made(new PhysicsMaterial("bouncy")
                {
                    bounciness = bounciness, bounceCombine = PhysicsMaterialCombine.Maximum
                });
                ball.GetComponent<Collider>().sharedMaterial = material;
            }
            Rigidbody body = ball.AddComponent<Rigidbody>();
            body.mass = mass;
            body.useGravity = gravity;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.linearVelocity = velocity;
            return body;
        }

        private static void Run(int steps, params ContactRecorder[] recorders)
        {
            for (int i = 0; i < steps; i++)
            {
                foreach (ContactRecorder recorder in recorders) recorder.Step = i;
                Physics.Simulate(Step);
            }
        }

        private static string Text(string title, ContactRecorder recorder, int limit = 40)
        {
            StringBuilder text = new($"--- {title} ({recorder.name}): {recorder.Entries.Count} callbacks\n");
            int shown = 0;
            foreach (ContactRecorder.Entry e in recorder.Entries)
            {
                if (shown++ >= limit) break;
                text.Append($"{e.Kind} step {e.Step}: rel {e.RelativeVelocity:F3} impulse {e.Impulse:F4} contacts {e.ContactCount} " +
                            $"point {e.Point:F3} normal {e.Normal:F3} this {(e.ThisCollider != null ? e.ThisCollider.name : "-")} " +
                            $"sep {e.Separation:F4} thisV {e.ThisVelocity:F3} otherV {e.OtherVelocity:F3} otherP {e.OtherPosition:F4}\n");
            }
            return text.ToString();
        }

        private static void Report(string text)
        {
            Directory.CreateDirectory("Temp/ChannelsSpikes");
            File.AppendAllText($"Temp/ChannelsSpikes/{TestContext.CurrentContext.Test.Name}.txt", text);
            TestContext.WriteLine(text);
        }

        [Test]
        public void S1_AThrownBallOnAFloor()
        {
            ContactRecorder floor = Floor();
            // Contact at about step 2: 1 m/s along x, 3 m/s down, no gravity.
            Rigidbody ball = Ball(new Vector3(-0.05f, 0.5f + 0.1f, 0f), new Vector3(1f, -3f, 0f), 2f, 0f, false);
            ContactRecorder self = ball.gameObject.AddComponent<ContactRecorder>();
            Run(12, floor, self);
            Report(Text("thrown, no gravity, no bounce", floor) + Text("thrown", self));
        }

        [Test]
        public void S1_ABouncingBall()
        {
            ContactRecorder floor = Floor();
            Rigidbody ball = Ball(new Vector3(0f, 0.5f + 0.1f, 0f), new Vector3(0f, -3f, 0f), 1f, 0.8f, false);
            ContactRecorder self = ball.gameObject.AddComponent<ContactRecorder>();
            Run(12, floor, self);
            Report(Text("bounce 0.8, no gravity", floor) + Text("bounce", self) + $"ball velocity after: {ball.linearVelocity:F3}\n");
        }

        [Test]
        public void S1_ABoxSpunAndSlidOnAFloor()
        {
            ContactRecorder floor = Floor();
            GameObject box = Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            box.transform.position = new Vector3(0f, 0.5f, 0f);
            Rigidbody body = box.AddComponent<Rigidbody>();
            body.linearVelocity = new Vector3(2f, 0f, 0f);
            body.angularVelocity = new Vector3(0f, 3f, 0f);
            Run(10, floor);
            Report(Text("box spun and slid, gravity", floor, 12) + $"box after: v {body.linearVelocity:F3} w {body.angularVelocity:F3} p {body.position:F3}\n");
        }

        [Test]
        public void S1_ABallAtRestAndRolling()
        {
            ContactRecorder floor = Floor();
            Rigidbody resting = Ball(new Vector3(-3f, 0.5f, 0f), Vector3.zero, 1f, 0f, true);
            Rigidbody rolling = Ball(new Vector3(3f, 0.5f, -5f), new Vector3(0f, 0f, 1f), 1f, 0f, true);
            rolling.angularVelocity = new Vector3(2f, 0f, 0f);
            Run(500, floor);
            StringBuilder text = new("--- a ball at rest and one rolling, 10 s at 50 Hz\n");
            foreach (Rigidbody ball in new[] { resting, rolling })
            {
                Collider collider = ball.GetComponent<Collider>();
                int enters = 0, exits = 0, longest = 0, gapStart = -1;
                float lowest = float.MaxValue, highest = float.MinValue;
                foreach (ContactRecorder.Entry e in floor.Entries)
                {
                    if (e.Other != collider) continue;
                    lowest = Mathf.Min(lowest, e.OtherPosition.y);
                    highest = Mathf.Max(highest, e.OtherPosition.y);
                    if (e.Kind == ContactRecorder.Kind.Enter)
                    {
                        enters++;
                        if (gapStart >= 0) longest = Mathf.Max(longest, e.Step - gapStart);
                    }
                    if (e.Kind == ContactRecorder.Kind.Exit)
                    {
                        exits++;
                        gapStart = e.Step;
                    }
                }
                text.Append($"{(ball == resting ? "rest" : "rolling")}: {enters} enters, {exits} exits, longest gap {longest} steps, " +
                            $"centre height {lowest:F5}..{highest:F5}, sleeping {ball.IsSleeping()}\n");
            }
            Report(text.ToString());
        }

        /// <summary>
        /// S5 (after the checkpoint): how a ball thrown straight down at a floor comes back, against
        /// the speed it arrives at, the two materials' bounciness and combine mode, and
        /// <see cref="Physics.bounceThreshold"/> (the project's, 2 m/s, and lower). No gravity, so
        /// the speed after the contact is the bounce. Reports to <c>Temp/ChannelsSpikes/S5.txt</c>.
        /// </summary>
        [Test]
        public void S5_BouncesAgainstSpeedMaterialAndThreshold()
        {
            float[] speeds = { 0.1f, 0.25f, 0.5f, 1f, 1.5f, 1.9f, 2.1f, 3f };
            (string name, float ball, PhysicsMaterialCombine ballCombine, float floor, PhysicsMaterialCombine floorCombine)[] pairs =
            {
                ("ball 0.5 average, floor default (0)", 0.5f, PhysicsMaterialCombine.Average, -1f, PhysicsMaterialCombine.Average),
                ("ball 0.5, floor 0.6, both average", 0.5f, PhysicsMaterialCombine.Average, 0.6f, PhysicsMaterialCombine.Average),
                ("ball 1 maximum, floor default", 1f, PhysicsMaterialCombine.Maximum, -1f, PhysicsMaterialCombine.Average),
                ("ball 0.8 maximum, floor 0.8 maximum", 0.8f, PhysicsMaterialCombine.Maximum, 0.8f, PhysicsMaterialCombine.Maximum),
            };
            float[] thresholds = { _bounceThreshold, 0.5f, 0.1f };
            Physics.gravity = Vector3.zero;
            StringBuilder report = new();
            report.AppendLine($"S5: a ball (r 0.5 m, 1 kg) thrown straight down at a floor, no gravity; the upward speed 10 steps after. Project bounce threshold {_bounceThreshold} m/s");
            foreach (float threshold in thresholds)
            {
                Physics.bounceThreshold = threshold;
                foreach (var pair in pairs)
                {
                    StringBuilder line = new($"threshold {threshold} m/s, {pair.name}:");
                    foreach (float speed in speeds)
                    {
                        ContactRecorder floor = Floor();
                        if (pair.floor >= 0f)
                            floor.GetComponent<Collider>().sharedMaterial = Made(new PhysicsMaterial("floor")
                                { bounciness = pair.floor, bounceCombine = pair.floorCombine });
                        Rigidbody ball = Ball(new Vector3(0f, 0.5f + speed * 3f * Step + 0.01f, 0f), new Vector3(0f, -speed, 0f), 1f, 0f, false);
                        ball.GetComponent<Collider>().sharedMaterial = Made(new PhysicsMaterial("ball")
                            { bounciness = pair.ball, bounceCombine = pair.ballCombine });
                        Physics.SyncTransforms();
                        for (int i = 0; i < 10 + 3; i++)
                            Physics.Simulate(Step);
                        float up = ball.linearVelocity.y;
                        line.Append($" {speed:0.##}->{up:0.00} ({(up / speed):0.00})");
                        Object.DestroyImmediate(ball.gameObject);
                        Object.DestroyImmediate(floor.gameObject);
                    }
                    report.AppendLine(line.ToString());
                }
            }
            // The striker of scene 1 Strike Detail: radius 6 cm, continuous dynamic, both 0.7 maximum,
            // threshold 0.2 m/s; and the same with discrete detection, and with a radius of 0.5 m.
            Physics.bounceThreshold = 0.2f;
            foreach ((string name, float radius, CollisionDetectionMode mode) ball in new[]
                     {
                         ("r 0.06 continuous dynamic", 0.06f, CollisionDetectionMode.ContinuousDynamic),
                         ("r 0.06 discrete", 0.06f, CollisionDetectionMode.Discrete),
                         ("r 0.06 continuous speculative", 0.06f, CollisionDetectionMode.ContinuousSpeculative),
                         ("r 0.5 continuous dynamic", 0.5f, CollisionDetectionMode.ContinuousDynamic),
                     })
            {
                StringBuilder line = new($"threshold 0.2 m/s, both 0.7 maximum, {ball.name}:");
                foreach (float speed in new[] { 0.35f, 0.5f, 0.7f, 0.9f, 1.1f, 1.4f, 2f })
                {
                    ContactRecorder floor = Floor();
                    floor.GetComponent<Collider>().sharedMaterial = Made(new PhysicsMaterial("floor")
                        { bounciness = 0.7f, bounceCombine = PhysicsMaterialCombine.Maximum });
                    Rigidbody body = Ball(new Vector3(0f, ball.radius + speed * 3f * Step + 0.001f, 0f), new Vector3(0f, -speed, 0f), 1f, 0f, false);
                    body.transform.localScale = Vector3.one * (2f * ball.radius);
                    body.collisionDetectionMode = ball.mode;
                    body.GetComponent<Collider>().sharedMaterial = Made(new PhysicsMaterial("ball")
                        { bounciness = 0.7f, bounceCombine = PhysicsMaterialCombine.Maximum });
                    Physics.SyncTransforms();
                    for (int i = 0; i < 13; i++)
                        Physics.Simulate(Step);
                    float up = body.linearVelocity.y;
                    line.Append($" {speed:0.##}->{up:0.00} ({(up / speed):0.00})");
                    Object.DestroyImmediate(body.gameObject);
                    Object.DestroyImmediate(floor.gameObject);
                }
                report.AppendLine(line.ToString());
            }
            Directory.CreateDirectory("Temp/ChannelsSpikes");
            File.WriteAllText("Temp/ChannelsSpikes/S5.txt", report.ToString());
        }
    }
}
