using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The remedies of Reactive Geometry Phase 9 for the jagged ripples (plan §5.2) that change the
    /// wave: the glow's own floor on a strike's duration (R1, the fault C8) and a strike with a
    /// footprint (R2), which spreads it over rings of the graph and keeps its totals.
    /// </summary>
    public sealed class SurfaceWaveRemedyTests
    {
        /// <summary>Glow that neither travels away nor fades, so its total is what was injected.</summary>
        private static SurfaceWaveSettings Conserving(float deformationSpeed, float glowSpeed, int rings)
        {
            SurfaceWaveSettings settings = SurfaceWaveSettings.Default;
            settings.deformation = new SurfaceWaveLayer(deformationSpeed, 0f, 0f, 0f);
            settings.glow = new SurfaceWaveLayer(glowSpeed, 0f, 0f, 0f);
            settings.subSteps = 2;
            settings.footprintRings = rings;
            return settings;
        }

        private static double Total(Vector4[] values, float[] areas, int component)
        {
            double total = 0;
            for (int i = 0; i < values.Length; i++)
                total += (double)areas[i] * values[i][component];
            return total;
        }

        /// <summary>
        /// R1: a strike shorter than the mesh can carry enters each layer over the time that layer
        /// takes to cross two edges. With the glow four times slower than the deformation, a third of
        /// the glow's floor in, little of the glow has entered; Phase 8 had it all in by then.
        /// </summary>
        [Test]
        public void TheGlowOfAShortStrikeEntersOverItsOwnTwoEdges()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(16);
            float[] areas = ShadingMeasures.VertexAreas(geometry.Rest, geometry.Indices);
            using WaveTestRig rig = new(geometry, Conserving(2.4f, 0.6f, 0));
            int struck = geometry.Nearest(Vector3.up);
            float edge = geometry.Neighbours.Skip(geometry.Offsets[struck]).Take(geometry.Offsets[struck + 1] - geometry.Offsets[struck])
                .Average(n => (geometry.Rest[n] - geometry.Rest[struck]).magnitude);
            float glowFloor = 2f * edge / 0.6f, deformationFloor = 2f * edge / 2.4f;
            rig.Strike(struck, 0f, Color.red, 1e-4f);
            int early = Mathf.CeilToInt(glowFloor / 3f / rig.FixedDeltaTime);
            Assert.That(early * rig.FixedDeltaTime, Is.GreaterThan(deformationFloor), "past the deformation's floor");
            rig.Advance(early);
            double partial = Total(rig.ReadValues(), areas, 1);
            rig.Advance(Mathf.CeilToInt(glowFloor / rig.FixedDeltaTime) + 2);
            double whole = Total(rig.ReadValues(), areas, 1);
            Assert.That(whole, Is.EqualTo(1.0).Within(1e-3), "the whole strike enters, its total kept");
            Assert.That(partial / whole, Is.LessThan(0.45), $"a third of the glow's floor ({glowFloor:F3} s) in, {partial / whole:P0} had entered");
            Assert.That(partial / whole, Is.GreaterThan(0.05));
        }

        /// <summary>R2: a footprint spreads a strike over rings of the graph and keeps both totals.</summary>
        [TestCase(1), TestCase(3), TestCase(6)]
        public void AFootprintKeepsTheTotals(int rings)
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Torus, 72, 24);
            float[] areas = ShadingMeasures.VertexAreas(geometry.Rest, geometry.Indices);
            int struck = geometry.Nearest(new Vector3(0.8f, 0.5f, 0.33f).normalized * 2f);
            Vector4[] point, spread;
            Vector4 pointRates, spreadRates;
            using (WaveTestRig rig = new(geometry, Conserving(1.2f, 0.6f, 0)))
            {
                rig.Strike(struck, -0.05f, new Color(0.3f, 0.6f, 0.9f), 0.05f);
                rig.Advance(12);
                point = rig.ReadValues();
                pointRates = RateTotals(rig, areas);
            }
            using (WaveTestRig rig = new(geometry, Conserving(1.2f, 0.6f, rings)))
            {
                rig.Strike(struck, -0.05f, new Color(0.3f, 0.6f, 0.9f), 0.05f);
                rig.Advance(12);
                spread = rig.ReadValues();
                spreadRates = RateTotals(rig, areas);
            }
            for (int component = 1; component < 4; component++)
                Assert.That(Total(spread, areas, component), Is.EqualTo(Total(point, areas, component)).Within(1e-4).Percent,
                    $"glow component {component}");
            Assert.That(spreadRates.x, Is.EqualTo(pointRates.x).Within(1e-4).Percent, "the deformation layer's rate");
            Assert.That(spread.Max(v => v.y), Is.LessThan(point.Max(v => v.y)), "a lower peak");
            Assert.That(spread.Count(v => v.y > 1e-6f), Is.GreaterThan(point.Count(v => v.y > 1e-6f)), "more vertices lit");
        }

        private static Vector4 RateTotals(WaveTestRig rig, float[] areas)
        {
            Vector4[] rates = ContactTestGeometry.Read<Vector4>(rig.Stage.Rates);
            return new Vector4((float)Total(rates, areas, 0), (float)Total(rates, areas, 1), 0f, 0f);
        }

        /// <summary>R2: each sub-step gathers once and spreads once per ring; with none, one dispatch as before.</summary>
        [TestCase(0, 2), TestCase(3, 2), TestCase(2, 4)]
        public void EachRingIsOneMoreDispatchPerSubStep(int rings, int subSteps)
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(8);
            SurfaceWaveSettings settings = SurfaceWaveSettings.Default;
            settings.subSteps = subSteps;
            settings.footprintRings = rings;
            using WaveTestRig rig = new(geometry, settings);
            long before = rig.Stage.DispatchCount;
            rig.Advance(5);
            int perSubStep = rings > 0 ? 2 + rings : 1;
            Assert.That(rig.Stage.DispatchCount - before, Is.EqualTo(5L * subSteps * perSubStep));
        }
    }
}
