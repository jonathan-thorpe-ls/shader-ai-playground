using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The solver, the surface wave and contact on one test geometry, stepped as the host steps
    /// them (Phase 8 M5 to M8). Reads back freely: it is a test.
    /// </summary>
    internal sealed class ContactTestRig : IDisposable
    {
        public readonly ContactTestGeometry Geometry;
        public readonly NeighbourSimulation Simulation;
        public readonly SurfaceWaveStage Wave;
        public readonly ContactStage Contact;
        public SimulationParameters Parameters = SimulationParameters.Nominal;

        public ContactTestRig(ContactTestGeometry geometry, bool withWave = true, int capacity = ContactStage.DefaultCapacity,
            SurfaceWaveSettings? wave = null)
        {
            Geometry = geometry;
            Simulation = new NeighbourSimulation(geometry.Resource);
            if (withWave)
            {
                Wave = new SurfaceWaveStage(geometry.Resource, wave ?? SurfaceWaveSettings.Default);
                Simulation.AddStage(Wave);
            }
            Contact = new ContactStage(geometry.Resource, Wave, capacity);
            Simulation.AddStage(Contact);
        }

        public float FixedDeltaTime => Parameters.fixedDeltaTime;

        /// <summary><paramref name="frames"/> frames of <paramref name="stepsPerFrame"/> fixed steps each.</summary>
        public void Run(int frames, int stepsPerFrame = 1)
        {
            for (int i = 0; i < frames; i++)
                Simulation.RecordFixedSteps(stepsPerFrame, Parameters);
        }

        public ContactStage.SphereState[] States() => Contact.ReadStates();
        public Vector4 ReadValuesAt(int vertex) => ContactTestGeometry.Read<Vector4>(Wave.Values)[vertex];
        public Vector3[] Positions() =>
            ContactTestGeometry.Read<Vector3>(Geometry.Resource.Live.Simulation.Position(Simulation.ReadIndex));

        public static ContactStage.SphereProperties Sphere(Vector3 start, float radius = 0.1f, float mass = 1f,
            ContactSphereKind kind = ContactSphereKind.Free, float range = 1f, float softness = 0.5f,
            float bounciness = 1f, Color? colour = null, float glow = 1f, uint seed = 1) => new()
        {
            Start = start,
            Radius = radius,
            Mass = mass,
            Kind = kind,
            Range = range,
            Softness = softness,
            Bounciness = bounciness,
            Colour = colour is { } c ? new Vector3(c.r, c.g, c.b) : Vector3.one,
            Glow = glow,
            Seed = seed
        };

        /// <summary>A set with gravity only: no attraction, drag or turbulence.</summary>
        public static ContactStage.SphereSet Falling(float gravity = 9.81f) => new()
        {
            Gravity = new Vector3(0f, -gravity, 0f),
            AttractToPoint = 1
        };

        public void SetSpheres(params ContactStage.SphereProperties[] spheres) =>
            Contact.SetSpheres(0, spheres, spheres.Length);

        public void Dispose()
        {
            Contact.Dispose();
            Wave?.Dispose();
            Simulation.Dispose();
        }
    }
}
