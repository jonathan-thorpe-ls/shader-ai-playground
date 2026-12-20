using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The strike (Reactive Geometry Phase 8 M7, M8; plan §5.4 step 4, §5.5, §5.8): the life cycle,
    /// the properties of §5.5, driven probes, and the strike carried over the surface.
    /// </summary>
    public sealed class ContactStrikeTests
    {
        private static ContactStage.SphereProperties Probe(Vector3 start, float radius = 0.05f, float mass = 1f,
            float softness = 0.5f, Color? colour = null, float glow = 1f) =>
            ContactTestRig.Sphere(start, radius, mass, ContactSphereKind.Driven, range: 0.5f, softness: softness,
                colour: colour, glow: glow);

        private static SurfaceWaveStage.StrikeRecord[] Records(ContactTestRig rig) =>
            ContactTestGeometry.Read<SurfaceWaveStage.StrikeRecord>(rig.Wave.Strikes);

        /// <summary>One strike per bounce; a sphere that comes to rest strikes once and stays in contact.</summary>
        [Test]
        public void OneStrikePerBounceAndARestingSphereStrikesOnce()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            rig.SetSpheres(ContactTestRig.Sphere(new Vector3(0.1f, 0.4f, 0.1f), 0.1f, bounciness: 1f));
            rig.Contact.SetSet(0, ContactTestRig.Falling());
            // A bounce strikes when the sphere has been clear (past a tenth of its radius) since the
            // last: the small hops at the end, which never clear, do not strike again (§5.4).
            int bounces = 0, hops = 0;
            float previous = 0f;
            bool cleared = true;
            for (int step = 0; step < 200; step++)
            {
                rig.Run(1);
                ContactStage.SphereState state = rig.States()[0];
                if (state.Position.y - 0.1f > 0.01f) cleared = true;
                if (previous < 0f && state.Velocity.y > 0f)
                {
                    if (cleared) bounces++;
                    else hops++;
                    cleared = false;
                }
                previous = state.Velocity.y;
            }
            Assert.That(bounces, Is.GreaterThanOrEqualTo(4));
            Assert.That(rig.Contact.ReadStatus().Strikes, Is.EqualTo((uint)bounces), $"one strike per bounce ({hops} hops)");

            using ContactTestRig still = new(geometry, withWave: false);
            ContactSurfaceSettings dead = ContactSurfaceSettings.Default;
            dead.restitution = 0f;
            still.Contact.Surface = dead;
            still.SetSpheres(ContactTestRig.Sphere(new Vector3(0.1f, 0.4f, 0.1f), 0.1f));
            still.Contact.SetSet(0, ContactTestRig.Falling());
            still.Run(300);
            ContactStatus status = still.Contact.ReadStatus();
            Assert.That(status.Strikes, Is.EqualTo(1u), "it lands once and lies there");
            Assert.That(status.InContact, Is.EqualTo(1u));
            Assert.That(still.States()[0].InContact, Is.True);
        }

        /// <summary>
        /// M8: a probe moved by the test strikes where it touches, once per touch; held in the
        /// surface it does not strike again, and it strikes again only after it has left.
        /// </summary>
        [Test]
        public void AProbeStrikesWhereItTouchesOncePerTouch()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            Vector3 above = new(0.31f, 0.3f, -0.22f);
            rig.SetSpheres(Probe(above));
            rig.Run(2);
            Assert.That(rig.Contact.ReadStatus().Strikes, Is.Zero);

            void Frame(Vector3 position, int frames = 1)
            {
                for (int i = 0; i < frames; i++)
                {
                    rig.Contact.SetDrive(0, position);
                    rig.Run(1);
                }
            }

            Vector3 into = new(0.31f, 0.02f, -0.22f);
            Frame(into);
            ContactStage.SphereState state = rig.States()[0];
            Assert.That(rig.Contact.ReadStatus().Strikes, Is.EqualTo(1u), "the touch strikes");
            Assert.That(state.Position, Is.EqualTo(into), "a probe is where it is put, not pushed out");
            Assert.That(state.Approach, Is.EqualTo(0.28f / rig.FixedDeltaTime).Within(0.01f), "at the speed it moved");
            Vector3 q = state.Closest;
            Assert.That(new Vector2(q.x - into.x, q.z - into.z).magnitude, Is.LessThan(1e-4f), "where it touches");

            Frame(into, 30);
            Frame(into + new Vector3(0.01f, 0f, 0f), 10);
            Assert.That(rig.Contact.ReadStatus().Strikes, Is.EqualTo(1u), "held in the surface, it strikes once");
            Frame(new Vector3(0.31f, 0.052f, -0.22f), 3);
            Frame(into);
            Assert.That(rig.Contact.ReadStatus().Strikes, Is.EqualTo(1u), "not clear past a tenth of its radius: no new strike");
            Frame(above, 3);
            Frame(into);
            Assert.That(rig.Contact.ReadStatus().Strikes, Is.EqualTo(2u), "after leaving, a second touch strikes");
        }

        /// <summary>
        /// The properties of §5.5: twice the mass, twice the impulse; the glow's colour is the
        /// product of the sphere's and the tint, its brightness capped; softness lengthens the
        /// contact time; the record names the triangle touched, with weights that sum to 1.
        /// </summary>
        [Test]
        public void TheStrikeFollowsTheFormulasOfTheProperties()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry);
            ContactSurfaceSettings surface = ContactSurfaceSettings.Default;
            surface.strikeGain = 0.1f;
            surface.contactScale = 3f;
            surface.tint = new Color(0.5f, 1f, 0.25f);
            surface.glowGain = 2f;
            surface.glowLimit = 1000f;
            rig.Contact.Surface = surface;
            Color colour = new(1f, 0.5f, 0.2f);
            Vector3[] starts = { new(-0.5f, 0.3f, -0.5f), new(0.5f, 0.3f, -0.5f), new(-0.5f, 0.3f, 0.5f), new(0.5f, 0.3f, 0.5f) };
            rig.SetSpheres(
                Probe(starts[0], mass: 1f, softness: 0f, colour: colour),
                Probe(starts[1], mass: 2f, softness: 0f, colour: colour),
                Probe(starts[2], mass: 1f, softness: 1f, colour: colour),
                Probe(starts[3], mass: 1f, softness: 0f, colour: colour, glow: 1e6f));
            rig.Run(1);
            for (int i = 0; i < 4; i++)
                rig.Contact.SetDrive(i, starts[i] - new Vector3(0f, 0.28f, 0f));
            rig.Run(1);
            Assert.That(rig.Contact.ReadStatus().Strikes, Is.EqualTo(4u));
            SurfaceWaveStage.StrikeRecord[] records = Records(rig);
            ContactStage.SphereState[] states = rig.States();
            float approach = states[0].Approach;
            Assert.That(approach, Is.EqualTo(0.28f / rig.FixedDeltaTime).Within(0.01f));
            float expected = 1f * approach * 0.1f;
            Assert.That(Mathf.Abs(records[0].Impulse), Is.EqualTo(expected).Within(expected * 1e-5f));
            Assert.That(records[1].Impulse, Is.EqualTo(2f * records[0].Impulse).Within(expected * 1e-5f), "twice the mass, twice the impulse");
            Assert.That(Mathf.Sign(records[0].Impulse), Is.EqualTo(-Mathf.Sign(Vector3.Dot(Vector3.up, Normal(geometry, records[0])))),
                "a strike from above pushes down");

            // The record holds the total: the brightness times the area of the footprint, a disc of
            // radius 0.05 x (0.5 + 1.5 x softness).
            float footprint = Mathf.PI * (0.05f * 0.5f) * (0.05f * 0.5f);
            Vector3 glow = new Vector3(colour.r * 0.5f, colour.g * 1f, colour.b * 0.25f) * (1f * 2f * expected * footprint);
            Assert.That((records[0].Glow - glow).magnitude, Is.LessThan(1e-7f), "colour times tint, brightness glow x gain x impulse, over the footprint");
            Vector3 capped = new Vector3(colour.r * 0.5f, colour.g, colour.b * 0.25f) * (1000f * footprint);
            Assert.That((records[3].Glow - capped).magnitude, Is.LessThan(1e-5f), "capped at the glow limit");
            Assert.That(records[2].Glow.magnitude, Is.EqualTo(16f * records[0].Glow.magnitude).Within(1e-3f * records[2].Glow.magnitude),
                "soft: a footprint (0.5 + 1.5) / 0.5 wider, 16 times the area");

            float speed = rig.Wave.Settings.deformation.speed;
            Assert.That(records[0].ContactTime, Is.EqualTo(3f * 0.05f * 0.5f / speed).Within(1e-6f));
            Assert.That(records[2].ContactTime, Is.EqualTo(4f * records[0].ContactTime).Within(1e-6f), "soft: (0.5 + 1.5) / 0.5");
            for (int i = 0; i < 4; i++)
            {
                Vector3 w = records[i].Weights;
                Assert.That(w.x + w.y + w.z, Is.EqualTo(1f).Within(1e-5f));
                Vector3 point = w.x * geometry.Rest[records[i].VertexA] + w.y * geometry.Rest[records[i].VertexB] +
                                w.z * geometry.Rest[records[i].VertexC];
                Vector3 under = starts[i] - new Vector3(0f, 0.3f, 0f);
                Assert.That((point - under).magnitude, Is.LessThan(1e-4f), $"probe {i} strikes the point under it");
                Assert.That(records[i].StartStep, Is.EqualTo(1u), "it starts at the step it struck");
            }
        }

        private static Vector3 Normal(ContactTestGeometry geometry, SurfaceWaveStage.StrikeRecord record) =>
            geometry.Normals[record.VertexA];

        /// <summary>A strike from contact pushes the membrane inward where it struck and spreads.</summary>
        [Test]
        public void AStrikeFromContactDipsTheMembraneWhereItStruck()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(16);
            using ContactTestRig rig = new(geometry);
            ContactSurfaceSettings surface = ContactSurfaceSettings.Default;
            surface.strikeGain = 0.01f;
            rig.Contact.Surface = surface;
            rig.SetSpheres(Probe(new Vector3(0f, 1.3f, 0f)));
            rig.Run(1);
            rig.Contact.SetDrive(0, new Vector3(0f, 1.02f, 0f));
            rig.Run(1);
            Assert.That(rig.Contact.ReadStatus().Strikes, Is.EqualTo(1u));
            int top = geometry.Nearest(Vector3.up);
            int side = geometry.Nearest(new Vector3(1f, 0f, 0f));
            float deepest = 0f;
            for (int i = 0; i < 20; i++)
            {
                rig.Contact.SetDrive(0, new Vector3(0f, 1.3f, 0f));
                rig.Run(1);
                deepest = Mathf.Max(deepest, 1f - rig.Positions()[top].magnitude);
            }
            Assert.That(rig.ReadValuesAt(top).x, Is.LessThan(0f).Or.GreaterThan(0f), "the wave is not zero at the strike");
            Assert.That(deepest, Is.GreaterThan(1e-3f), "the top dips inward");
            Assert.That(Mathf.Abs(rig.Positions()[side].magnitude - 1f), Is.LessThan(1e-4f), "a quarter round is not reached yet");
        }

        /// <summary>
        /// On a thin fold, a probe that touches one sheet starts a wave that reaches the facing point
        /// of the other sheet only by going round.
        /// </summary>
        [Test]
        public void OnAFoldAContactStrikeGoesRound()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Build(new SurfaceWaveTests.FoldGenerator());
            SurfaceWaveSettings settings = new()
            {
                deformation = new SurfaceWaveLayer(0.5f, 0f, 0f, 0.002f),
                glow = new SurfaceWaveLayer(0.5f, 0f, 0f, 0.002f),
                forceGain = 0f,
                subSteps = 2
            };
            using ContactTestRig rig = new(geometry, wave: settings);
            const float x = 0.3f;
            float half = SurfaceWaveTests.FoldGenerator.Gap * 0.5f;
            rig.SetSpheres(Probe(new Vector3(x, 0.2f, 0f), radius: 0.02f));
            rig.Run(1);
            rig.Contact.SetDrive(0, new Vector3(x, half + 0.015f, 0f));
            rig.Run(1);
            Assert.That(rig.Contact.ReadStatus().Strikes, Is.EqualTo(1u));
            Assert.That(rig.States()[0].Normal.y, Is.GreaterThan(0.99f), "it touched the upper sheet from above");
            int facing = geometry.Nearest(new Vector3(x, -half, 0f));
            float around = SurfaceWaveTests.FoldGenerator.AroundTheFold(x);
            float early = 0f, largest = 0f;
            int steps = Mathf.CeilToInt((around / 0.5f + 0.6f) / rig.FixedDeltaTime);
            for (int step = 0; step < steps; step++)
            {
                rig.Run(1);
                Vector4 value = rig.ReadValuesAt(facing);
                float magnitude = Mathf.Max(Mathf.Abs(value.x), Mathf.Abs(value.y));
                if ((step + 2) * rig.FixedDeltaTime < 0.6f * around / 0.5f)
                    early = Mathf.Max(early, magnitude);
                largest = Mathf.Max(largest, magnitude);
            }
            Assert.That(largest, Is.GreaterThan(0f), "it arrives round the fold");
            Assert.That(early, Is.LessThan(0.01f * largest), "and not across the gap");
        }

        /// <summary>The same probe path recorded one, two or four steps to a frame strikes at the same step.</summary>
        [Test]
        public void AProbeStrikesAtTheSameStepWhateverTheStepsPerFrame()
        {
            uint[] StrikeSteps(int stepsPerFrame)
            {
                using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 16, 16);
                SurfaceWaveSettings still = SurfaceWaveSettings.Default;
                still.forceGain = 0f;
                using ContactTestRig rig = new(geometry, wave: still);
                rig.SetSpheres(Probe(new Vector3(0.1f, 0.3f, 0.1f), radius: 0.06f));
                // Down 0.0125 a step for 24 steps, up for 24, down again: two touches (near steps 19
                // and 67), each between steps; the turns fall on the edges of every frame.
                float Height(int step) => 0.3f - 0.0125f * Mathf.PingPong(step, 24f);
                uint[] found = new uint[2];
                int touches = 0;
                uint strikes = 0;
                for (int frame = 0; frame < 96 / stepsPerFrame; frame++)
                {
                    rig.Contact.SetDrive(0, new Vector3(0.1f, Height((frame + 1) * stepsPerFrame), 0.1f));
                    rig.Run(1, stepsPerFrame);
                    uint now = rig.Contact.ReadStatus().Strikes;
                    if (now > strikes && touches < 2)
                        found[touches++] = Records(rig)[0].StartStep;
                    strikes = now;
                }
                Assert.That(touches, Is.EqualTo(2));
                return found;
            }
            uint[] one = StrikeSteps(1);
            Assert.That(StrikeSteps(2), Is.EqualTo(one));
            Assert.That(StrikeSteps(4), Is.EqualTo(one));
        }
    }
}
