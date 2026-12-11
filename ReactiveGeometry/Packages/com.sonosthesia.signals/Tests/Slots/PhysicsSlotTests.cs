using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Slots.Tests
{
    /// <summary>
    /// Phase 9 M4: physics slots, stepped by hand with
    /// <c>Physics.simulationMode = Script</c> and <c>Physics.Simulate</c>
    /// (spike K1), and with <see cref="ControlPhysics.RunInEditMode"/> on
    /// except where the test checks that nothing happens in Edit Mode.
    /// </summary>
    public sealed class PhysicsSlotTests
    {
        private const float Dt = 0.02f;
        private readonly List<Object> _objects = new();
        private SimulationMode _mode;
        private Vector3 _gravity;

        private T Keep<T>(T value) where T : Object
        {
            _objects.Add(value);
            return value;
        }

        [SetUp]
        public void SetUp()
        {
            _mode = Physics.simulationMode;
            _gravity = Physics.gravity;
            Physics.simulationMode = SimulationMode.Script;
            ControlPhysics.RunInEditMode = true;
            ControlPhysics.FrameOverride = 100;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object value in _objects)
                if (value != null)
                    Object.DestroyImmediate(value);
            _objects.Clear();
            ControlPhysics.RunInEditMode = false;
            ControlPhysics.FrameOverride = -1;
            Physics.simulationMode = _mode;
            Physics.gravity = _gravity;
        }

        private static int Handle(IControlSlotTarget target, string slot) => DisplaySlotTests.Handle(target, slot);

        private Rigidbody Body(Vector3 position, string name = "Body")
        {
            GameObject go = Keep(GameObject.CreatePrimitive(PrimitiveType.Cube));
            go.name = name;
            go.transform.position = position;
            go.transform.localScale = Vector3.one * 0.5f;
            Rigidbody body = go.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.mass = 1f;
            body.linearDamping = 0f;
            body.angularDamping = 0f;
            return body;
        }

        private static void Simulate() => Physics.Simulate(Dt);

        // ---- Rigidbody ------------------------------------------------------

        [Test]
        public void Rigidbody_AFreshForceMovesTheBody_AStaleOneDoesNot()
        {
            Rigidbody body = Body(Vector3.zero);
            RigidbodyControlSlot slot = body.gameObject.AddComponent<RigidbodyControlSlot>();
            slot.Write(Handle(slot, RigidbodyControlSlot.ForceSlot), new Vector3(10, 0, 0));
            slot.Step();
            Simulate();
            Assert.That(body.linearVelocity.x, Is.EqualTo(10 * Dt).Within(1e-4f), "F = ma over one step");

            ControlPhysics.FrameOverride = 101;
            slot.Step();
            Simulate();
            Assert.That(body.linearVelocity.x, Is.EqualTo(20 * Dt).Within(1e-4f), "written in the frame before: still fresh");

            ControlPhysics.FrameOverride = 102;
            slot.Step();
            Simulate();
            Assert.That(body.linearVelocity.x, Is.EqualTo(20 * Dt).Within(1e-4f), "two frames old: stale");
        }

        [Test]
        public void Rigidbody_ThrustKickSpinAndImpulse()
        {
            Rigidbody body = Body(Vector3.zero);
            RigidbodyControlSlot slot = body.gameObject.AddComponent<RigidbodyControlSlot>();
            slot.Configure(body, Vector3.up * 3, scale: 1.5f, byPayload: true);

            slot.WriteEvent(Handle(slot, RigidbodyControlSlot.KickSlot), -0.001f, 2f);
            slot.Step();
            Simulate();
            Assert.That(body.linearVelocity.y, Is.EqualTo(3f).Within(1e-4f), "impulse 1.5 × payload 2 on mass 1, along the normalised direction");

            slot.Step();
            Simulate();
            Assert.That(body.linearVelocity.y, Is.EqualTo(3f).Within(1e-4f), "an event applies once");

            slot.WriteEvent(Handle(slot, RigidbodyControlSlot.ImpulseSlot), 0f, new Vector3(-1, 0, 0));
            slot.Write(Handle(slot, RigidbodyControlSlot.ThrustSlot), 5f);
            slot.Step();
            Simulate();
            Assert.That(body.linearVelocity.x, Is.EqualTo(-1f).Within(1e-4f));
            Assert.That(body.linearVelocity.y, Is.EqualTo(3f + 5 * Dt).Within(1e-4f));

            slot.WriteEvent(Handle(slot, RigidbodyControlSlot.SpinSlot), 0f, 0.5f);
            slot.Step();
            Simulate();
            Assert.That(body.angularVelocity.y, Is.GreaterThan(0.01f));
        }

        [Test]
        public void Rigidbody_NothingHappensInEditMode()
        {
            ControlPhysics.RunInEditMode = false;
            Rigidbody body = Body(Vector3.zero);
            RigidbodyControlSlot slot = body.gameObject.AddComponent<RigidbodyControlSlot>();
            slot.Write(Handle(slot, RigidbodyControlSlot.ForceSlot), new Vector3(10, 0, 0));
            slot.WriteEvent(Handle(slot, RigidbodyControlSlot.KickSlot), 0f, 2f);
            ControlPhysics.RunInEditMode = true;    // step as a test can, to prove nothing was stored
            slot.Step();
            Simulate();
            Assert.That(body.linearVelocity, Is.EqualTo(Vector3.zero));
        }

        // ---- Force field ----------------------------------------------------

        private ControlForceField Field(ControlFieldShape shape, ControlFieldFalloff falloff, float radius = 10f)
        {
            var go = Keep(new GameObject("Field"));
            ControlForceField field = go.AddComponent<ControlForceField>();
            field.Shape = shape;
            field.Falloff = falloff;
            field.Radius = radius;
            Physics.SyncTransforms();
            return field;
        }

        [TestCase(ControlFieldShape.Radial, ControlFieldFalloff.Linear, 1f, 0f, 0f, 5f)]
        [TestCase(ControlFieldShape.Radial, ControlFieldFalloff.None, 1f, 0f, 0f, 10f)]
        [TestCase(ControlFieldShape.Radial, ControlFieldFalloff.InverseSquare, 1f, 0f, 0f, 10f / 26f)]
        [TestCase(ControlFieldShape.Directional, ControlFieldFalloff.None, 0f, 0f, 1f, 10f)]
        [TestCase(ControlFieldShape.Vortex, ControlFieldFalloff.None, 0f, 0f, -1f, 10f)]
        public void Field_EachShapeAndFalloff(ControlFieldShape shape, ControlFieldFalloff falloff,
            float x, float y, float z, float acceleration)
        {
            Rigidbody body = Body(new Vector3(5, 0, 0));
            ControlForceField field = Field(shape, falloff);
            field.Write(Handle(field, ControlForceField.StrengthSlot), 10f);
            field.Step();
            Simulate();
            Vector3 expected = new Vector3(x, y, z) * (acceleration * Dt);
            Assert.That(Vector3.Distance(body.linearVelocity, expected), Is.LessThan(1e-4f),
                $"velocity {body.linearVelocity}, expected {expected}");
            Assert.That(field.LastBodyCount, Is.EqualTo(1));
        }

        [Test]
        public void Field_NegativeRadialAttracts_AndDirectionReplacesForward()
        {
            Rigidbody body = Body(new Vector3(5, 0, 0));
            ControlForceField field = Field(ControlFieldShape.Radial, ControlFieldFalloff.None);
            field.Write(Handle(field, ControlForceField.StrengthSlot), -4f);
            field.Step();
            Simulate();
            Assert.That(body.linearVelocity.x, Is.EqualTo(-4 * Dt).Within(1e-4f));

            body.linearVelocity = Vector3.zero;
            field.Shape = ControlFieldShape.Directional;
            field.Write(Handle(field, ControlForceField.StrengthSlot), 4f);
            field.Write(Handle(field, ControlForceField.DirectionSlot), new Vector3(0, 2, 0));
            field.Step();
            Simulate();
            Assert.That(body.linearVelocity.y, Is.EqualTo(4 * Dt).Within(1e-4f));
        }

        [Test]
        public void Field_PulseAppliesOnce()
        {
            Rigidbody body = Body(new Vector3(0, 0, 5));
            ControlForceField field = Field(ControlFieldShape.Directional, ControlFieldFalloff.None);
            field.PulseScale = 2f;
            field.WriteEvent(Handle(field, ControlForceField.PulseSlot), 0f, 1.5f);
            field.Step();
            Simulate();
            Assert.That(body.linearVelocity.z, Is.EqualTo(3f).Within(1e-4f), "a change of velocity, payload × scale");
            field.Step();
            Simulate();
            Assert.That(body.linearVelocity.z, Is.EqualTo(3f).Within(1e-4f));

            Rigidbody other = Body(new Vector3(3, 0, 0), "Other");
            field.Shape = ControlFieldShape.Radial;
            Physics.SyncTransforms();
            field.WriteEvent(Handle(field, ControlForceField.PulseSlot), 0f, 1f);
            field.Step();
            Simulate();
            Assert.That(other.linearVelocity.x, Is.GreaterThan(0.1f), "a radial pulse throws bodies outwards");
        }

        [Test]
        public void Field_ABodyWithTwoColliders_IsActedOnOnce()
        {
            Rigidbody body = Body(new Vector3(5, 0, 0));
            BoxCollider second = body.gameObject.AddComponent<BoxCollider>();
            second.center = new Vector3(0, 1, 0);
            ControlForceField field = Field(ControlFieldShape.Radial, ControlFieldFalloff.None);
            field.Write(Handle(field, ControlForceField.StrengthSlot), 10f);
            field.Step();
            Simulate();
            Assert.That(field.LastBodyCount, Is.EqualTo(1));
            Assert.That(body.linearVelocity.magnitude, Is.EqualTo(10 * Dt).Within(1e-3f));
        }

        [Test]
        public void Field_MoreBodiesThanTheMaximum_AreLeftAndReportedOnce()
        {
            for (int index = 0; index < 4; index++)
                Body(new Vector3(2 + index, 0, 0), "Body" + index);
            ControlForceField field = Field(ControlFieldShape.Radial, ControlFieldFalloff.None);
            field.MaximumBodies = 2;
            field.Write(Handle(field, ControlForceField.StrengthSlot), 10f);
            LogAssert.Expect(LogType.Warning, new Regex("more than 2 bodies are in range"));
            field.Step();
            field.Step();
            Assert.That(field.LastBodyCount, Is.EqualTo(2));
            Assert.That(field.Overflowed, Is.True);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Field_StepAllocatesNothing()
        {
            for (int index = 0; index < 6; index++)
                Body(new Vector3(1 + index, 0, 0), "Body" + index);
            ControlForceField field = Field(ControlFieldShape.Vortex, ControlFieldFalloff.Linear);
            int strength = Handle(field, ControlForceField.StrengthSlot);
            int pulse = Handle(field, ControlForceField.PulseSlot);
            field.Write(strength, 1f);
            field.Step();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 300; frame++)
            {
                field.Write(strength, 1f);
                field.WriteEvent(pulse, 0f, 0.1f);
                field.Step();
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }

        // ---- Wind, particles, gravity, cloth --------------------------------

        [Test]
        public void Wind_SetsTheZone()
        {
            var go = Keep(new GameObject("Wind"));
            WindZone zone = go.AddComponent<WindZone>();
            WindZoneControlSlot slot = go.AddComponent<WindZoneControlSlot>();
            slot.Configure(zone);
            slot.Write(Handle(slot, WindZoneControlSlot.MainSlot), 2.5f);
            slot.Write(Handle(slot, WindZoneControlSlot.TurbulenceSlot), 0.4f);
            slot.Write(Handle(slot, WindZoneControlSlot.PulseMagnitudeSlot), 0.7f);
            slot.Write(Handle(slot, WindZoneControlSlot.PulseFrequencySlot), 0.2f);
            Assert.That(zone.windMain, Is.EqualTo(2.5f));
            Assert.That(zone.windTurbulence, Is.EqualTo(0.4f));
            Assert.That(zone.windPulseMagnitude, Is.EqualTo(0.7f));
            Assert.That(zone.windPulseFrequency, Is.EqualTo(0.2f));
            slot.Write(Handle(slot, WindZoneControlSlot.YawSlot), 90f);
            Assert.That(Vector3.Distance(go.transform.forward, Vector3.right), Is.LessThan(1e-4f));
            slot.Write(Handle(slot, WindZoneControlSlot.DirectionSlot), new Vector3(0, 0, -3));
            Assert.That(Vector3.Distance(go.transform.forward, Vector3.back), Is.LessThan(1e-4f));
            slot.Write(Handle(slot, WindZoneControlSlot.DirectionSlot), Vector3.zero);
            Assert.That(Vector3.Distance(go.transform.forward, Vector3.back), Is.LessThan(1e-4f), "zero is ignored");
        }

        [Test]
        public void Particles_ScaleTheirRestValues_AndBurstOnlyWhenActive()
        {
            var go = Keep(new GameObject("Particles"));
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.startSpeedMultiplier = 4f;
            main.startSizeMultiplier = 0.5f;
            main.startLifetimeMultiplier = 2f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTimeMultiplier = 30f;
            ParticleSystemControlSlot slot = go.AddComponent<ParticleSystemControlSlot>();
            slot.Configure(system, 10f);

            slot.Write(Handle(slot, ParticleSystemControlSlot.RateSlot), 0.5f);
            slot.Write(Handle(slot, ParticleSystemControlSlot.SpeedSlot), 2f);
            slot.Write(Handle(slot, ParticleSystemControlSlot.SizeSlot), 3f);
            slot.Write(Handle(slot, ParticleSystemControlSlot.LifetimeSlot), 0.25f);
            slot.Write(Handle(slot, ParticleSystemControlSlot.ColorSlot), Color.cyan);
            Assert.That(system.emission.rateOverTimeMultiplier, Is.EqualTo(15f).Within(1e-4f));
            Assert.That(system.main.startSpeedMultiplier, Is.EqualTo(8f).Within(1e-4f));
            Assert.That(system.main.startSizeMultiplier, Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(system.main.startLifetimeMultiplier, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(system.main.startColor.color, Is.EqualTo(Color.cyan));

            int burst = Handle(slot, ParticleSystemControlSlot.BurstSlot);
            ControlPhysics.RunInEditMode = false;
            slot.WriteEvent(burst, 0f, 1f);
            Assert.That(system.particleCount, Is.EqualTo(0), "no bursts in Edit Mode");
            ControlPhysics.RunInEditMode = true;
            slot.WriteEvent(burst, 0f, 0.5f);
            Assert.That(system.particleCount, Is.EqualTo(5));

            long before = GC.GetAllocatedBytesForCurrentThread();
            int rate = Handle(slot, ParticleSystemControlSlot.RateSlot);
            int colour = Handle(slot, ParticleSystemControlSlot.ColorSlot);
            for (int frame = 0; frame < 300; frame++)
            {
                slot.Write(rate, frame / 300f);
                slot.Write(colour, Color.red);
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }

        [Test]
        public void PhysicsWorld_ScalesGravity_RestoresIt_AndAllowsOneInstance()
        {
            Physics.gravity = new Vector3(0, -10, 0);
            var go = Keep(new GameObject("World"));
            PhysicsWorldControlSlot slot = go.AddComponent<PhysicsWorldControlSlot>();
            Assert.That(slot.Owns, Is.True);
            slot.Write(Handle(slot, PhysicsWorldControlSlot.GravityScaleSlot), 0.5f);
            Assert.That(Physics.gravity, Is.EqualTo(new Vector3(0, -5, 0)));
            slot.Write(Handle(slot, PhysicsWorldControlSlot.GravitySlot), new Vector3(1, 0, 0));
            Assert.That(Physics.gravity, Is.EqualTo(new Vector3(1, 0, 0)));

            var other = Keep(new GameObject("Second"));
            LogAssert.Expect(LogType.Warning, new Regex("already controls gravity"));
            PhysicsWorldControlSlot second = other.AddComponent<PhysicsWorldControlSlot>();
            Assert.That(second.Owns, Is.False);
            second.Write(Handle(second, PhysicsWorldControlSlot.GravitySlot), new Vector3(0, 9, 0));
            Assert.That(Physics.gravity, Is.EqualTo(new Vector3(1, 0, 0)), "the second does nothing");

            slot.enabled = false;
            Assert.That(Physics.gravity, Is.EqualTo(new Vector3(0, -10, 0)), "restored on disable");
        }

        [Test]
        public void PhysicsWorld_DoesNothingInEditMode()
        {
            ControlPhysics.RunInEditMode = false;
            Physics.gravity = new Vector3(0, -10, 0);
            var go = Keep(new GameObject("World"));
            PhysicsWorldControlSlot slot = go.AddComponent<PhysicsWorldControlSlot>();
            slot.Write(Handle(slot, PhysicsWorldControlSlot.GravityScaleSlot), 0f);
            Assert.That(Physics.gravity, Is.EqualTo(new Vector3(0, -10, 0)));
        }

        [Test]
        public void Cloth_SetsItsAccelerations_AndRestoresThem()
        {
            var go = Keep(new GameObject("Flag"));
            Cloth cloth = go.AddComponent<Cloth>();
            cloth.externalAcceleration = new Vector3(0, 0, 1);
            ClothControlSlot slot = go.AddComponent<ClothControlSlot>();
            slot.Write(Handle(slot, ClothControlSlot.ExternalSlot), new Vector3(3, 0, 0));
            slot.Write(Handle(slot, ClothControlSlot.RandomSlot), new Vector3(0, 2, 0));
            Assert.That(cloth.externalAcceleration, Is.EqualTo(new Vector3(3, 0, 0)));
            Assert.That(cloth.randomAcceleration, Is.EqualTo(new Vector3(0, 2, 0)));
            slot.enabled = false;
            Assert.That(cloth.externalAcceleration, Is.EqualTo(new Vector3(0, 0, 1)));

            ControlPhysics.RunInEditMode = false;
            slot.enabled = true;
            slot.Write(Handle(slot, ClothControlSlot.ExternalSlot), new Vector3(3, 0, 0));
            Assert.That(cloth.externalAcceleration, Is.EqualTo(new Vector3(0, 0, 1)), "nothing in Edit Mode");
        }
    }
}
