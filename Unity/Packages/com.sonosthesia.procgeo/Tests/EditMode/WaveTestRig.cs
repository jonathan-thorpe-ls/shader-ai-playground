using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// A surface wave stepped by itself, without the solver: what the solver would pass it after
    /// each fixed step, at 60 Hz by default.
    /// </summary>
    internal sealed class WaveTestRig : IDisposable
    {
        private readonly CommandBuffer _command = new() { name = "Wave Test Rig" };

        public WaveTestRig(ContactTestGeometry geometry, SurfaceWaveSettings settings, float fixedDeltaTime = 1f / 60f)
        {
            Geometry = geometry;
            FixedDeltaTime = fixedDeltaTime;
            Stage = new SurfaceWaveStage(geometry.Resource, settings);
        }

        public ContactTestGeometry Geometry { get; }
        public SurfaceWaveStage Stage { get; }
        public float FixedDeltaTime { get; }
        public uint Step { get; private set; }
        public float Time => Step * FixedDeltaTime;

        /// <summary>A strike from code that starts at the next step.</summary>
        public void Strike(int vertex, float impulse, Color glow, float contactTime) =>
            Stage.Strike(vertex, impulse, glow, contactTime, Step);

        public void Advance(int steps = 1)
        {
            _command.Clear();
            for (int i = 0; i < steps; i++)
            {
                SimulationStageContext context = new(Geometry.Resource, 0, FixedDeltaTime, Step,
                    (Step + 1) * FixedDeltaTime, i, steps);
                Stage.RecordStep(_command, context);
                Step++;
            }
            Graphics.ExecuteCommandBuffer(_command);
        }

        public Vector4[] ReadValues() => ContactTestGeometry.Read<Vector4>(Stage.Values);
        public Vector3[] ReadForce() => ContactTestGeometry.Read<Vector3>(Stage.Force);

        public void Dispose()
        {
            _command.Release();
            Stage.Dispose();
        }
    }
}
