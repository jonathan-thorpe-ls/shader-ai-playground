using System.Runtime.InteropServices;
using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals.Tests
{
    public sealed class VisualPointsTests : VisualsFixture
    {
        private VisualPoints Points(int capacity, float fade, VisualEffect effect = null, Renderer surface = null)
        {
            VisualPoints points = Made("points").AddComponent<VisualPoints>();
            points.Configure(capacity, fade, effect != null ? new[] { effect } : null, surface != null ? new[] { surface } : null);
            return points;
        }

        [Test]
        public void TheStructIsTwelveFloatsInTheOrderShadersRead()
        {
            Assert.That(Marshal.SizeOf<VisualPoint>(), Is.EqualTo(VisualPoint.Stride));
            string[] order = { "position", "strength", "direction", "age", "release", "value", "seed", "radius" };
            int[] offsets = { 0, 12, 16, 28, 32, 36, 40, 44 };
            for (int i = 0; i < order.Length; i++)
                Assert.That(Marshal.OffsetOf<VisualPoint>(order[i]).ToInt32(), Is.EqualTo(offsets[i]), order[i]);
        }

        [Test]
        public void APointBeginsMovesEndsAndFades()
        {
            VisualPoints points = Points(4, 0.5f);
            long id = points.Begin(Vector3.right, Vector3.up, 0.5f, 3f, 0.2f);
            points.Step(0.1f);
            Assert.That(points.TryGet(id, out VisualPoint point), Is.True);
            Assert.That(point.age, Is.Zero, "a point is seen at age 0 in its first frame");
            Assert.That(point.release, Is.EqualTo(-1f));
            Assert.That(points.Move(id, Vector3.left, Vector3.up, 1f, 3f, 0.2f), Is.True);
            points.Step(0.1f);
            points.TryGet(id, out point);
            Assert.That(point.position, Is.EqualTo(Vector3.left));
            Assert.That(point.age, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(points.End(id), Is.True);
            Assert.That(points.LiveCount, Is.Zero);
            Assert.That(points.Count, Is.EqualTo(1));
            Assert.That(points.Move(id, Vector3.zero, Vector3.up, 1f, 0f, 0f), Is.False, "a point that has ended stays where it ended");
            points.Step(0.3f);
            Assert.That(points.Count, Is.EqualTo(1));
            points.Step(0.3f);
            Assert.That(points.Count, Is.Zero);
            Assert.That(points.TryGet(id, out _), Is.False);
        }

        [Test]
        public void WhenFull_TheOldestThatEndedGoesFirst_ThenTheOldestThatLives()
        {
            VisualPoints points = Points(3, 10f);
            long a = points.Begin(Vector3.zero, Vector3.up, 1f);
            long b = points.Begin(Vector3.zero, Vector3.up, 1f);
            long c = points.Begin(Vector3.zero, Vector3.up, 1f);
            points.End(b);
            long d = points.Begin(Vector3.zero, Vector3.up, 1f);
            Assert.That(points.TryGet(b, out _), Is.False);
            Assert.That(points.TryGet(a, out _), Is.True);
            long e = points.Begin(Vector3.zero, Vector3.up, 1f);
            Assert.That(points.TryGet(a, out _), Is.False);
            Assert.That(points.TryGet(c, out _) && points.TryGet(d, out _) && points.TryGet(e, out _), Is.True);
            Assert.That(points.Replaced, Is.EqualTo(2));
        }

        [Test]
        public void AMaterialReadsThem()
        {
            Renderer surface = Surface();
            VisualPoints points = Points(8, 1f, null, surface);
            points.Pulse(new Vector3(1f, 2f, 3f), Vector3.up, 0.5f, 7f, 0.25f);
            points.Step(0.1f);
            MaterialPropertyBlock block = BlockOf(surface);
            Assert.That(block.GetFloat("_VisualPointCount"), Is.EqualTo(1f));
            Assert.That(block.GetVectorArray("_VisualPointPlaces")[0], Is.EqualTo(new Vector4(1f, 2f, 3f, 0.5f)));
            Vector4 state = block.GetVectorArray("_VisualPointStates")[0];
            Assert.That(state.x, Is.Zero);
            Assert.That(state.y, Is.EqualTo(7f));
            Assert.That(state.w, Is.EqualTo(0.25f));
        }

        [Test]
        public void AnEffectReadsTheirCount_AndOneWithoutTheBufferIsAProblem()
        {
            VisualEffect effect = Effect();
            VisualPoints points = Points(8, 1f, effect);
            Assert.That(points.Problems, Is.Empty);
            points.Begin(Vector3.zero, Vector3.up, 1f);
            points.Begin(Vector3.zero, Vector3.up, 1f);
            points.Step(0.1f);
            Assert.That(effect.GetInt("PointCount"), Is.EqualTo(2));
            VisualEffect empty = Made("no asset").AddComponent<VisualEffect>();
            Assert.That(Points(8, 1f, empty).Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void ATouchThatOutlivesThePoints_EndsQuietly()
        {
            VisualPoints points = Points(8, 1f, Effect(), Surface());
            long id = points.Begin(Vector3.zero, Vector3.up, 1f);
            // Edit Mode sends no OnDisable to a component that does not run there.
            typeof(VisualPoints).GetMethod("OnDisable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(points, null);
            Assert.That(points.LiveCount, Is.Zero);
            Assert.That(points.Move(id, Vector3.one, Vector3.up, 1f, 0f, 1f), Is.False);
            Assert.That(points.End(id), Is.False);
            Assert.That(points.TryGet(id, out _), Is.False);
        }

        [Test]
        public void SteadyUseAllocatesNothing()
        {
            Renderer surface = Surface();
            VisualEffect effect = Effect();
            VisualPoints points = Points(16, 0.05f, effect, surface);
            long allocated = AllocationProbe.SteadyAllocation(() =>
            {
                for (int i = 0; i < 100; i++)
                {
                    long id = points.Begin(Vector3.zero, Vector3.up, 1f);
                    points.Move(id, Vector3.one, Vector3.up, 1f, 0f, 1f);
                    points.Step(0.01f);
                    points.End(id);
                }
            });
            Assert.That(allocated, Is.Zero);
        }
    }
}
