// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>Envelope graph model (phase 2 plan M5).</summary>
    public class EnvelopeGraphModelTests
    {
        // Drawing area 300 x 100 at (10, 10): each time share is 81 px, sustain 57 px.
        static EnvelopeGraphModel Model() => new EnvelopeGraphModel { Width = 320f, Height = 120f };

        static void AssertPoint(Vector2 actual, float x, float y, string what)
        {
            Assert.That(actual.x, Is.EqualTo(x).Within(1e-3f), what + " x");
            Assert.That(actual.y, Is.EqualTo(y).Within(1e-3f), what + " y");
        }

        [Test]
        public void HandlePositionsForKnownValues()
        {
            var m = Model();
            m.Set(EnvelopeField.Attack, 1.25f);   // 1/8 of 10 s: cube root 0.5
            m.Set(EnvelopeField.Decay, 0.08f);    // 0.008: cube root 0.2
            m.Set(EnvelopeField.Sustain, 0.25f);
            m.Set(EnvelopeField.Release, 0f);
            AssertPoint(m.HandlePosition(EnvelopeHandle.Attack), 10f + 40.5f, 10f, "attack");
            AssertPoint(m.HandlePosition(EnvelopeHandle.DecaySustain), 10f + 81f + 16.2f, 85f, "decay");
            AssertPoint(m.HandlePosition(EnvelopeHandle.Release), 10f + 219f, 110f, "release at 0 s");
            m.Set(EnvelopeField.Release, 10f);
            AssertPoint(m.HandlePosition(EnvelopeHandle.Release), 310f, 110f, "release at the maximum");
            m.Set(EnvelopeField.Attack, 0f);
            AssertPoint(m.HandlePosition(EnvelopeHandle.Attack), 10f, 10f, "attack at 0 s");

            Assert.That(m.HandleAt(new Vector2(15f, 14f)), Is.EqualTo(EnvelopeHandle.Attack));
            Assert.That(m.HandleAt(new Vector2(160f, 60f)), Is.EqualTo(EnvelopeHandle.None));
        }

        [Test]
        public void DraggingEachHandleChangesOnlyItsValuesAndClamps()
        {
            var m = Model();
            float[] Values() => new[] { m.Attack, m.Decay, m.Sustain, m.Release };
            var changed = new List<EnvelopeField>();

            // Attack: grabbed 3 px off its centre; the handle keeps that offset.
            float[] before = Values();
            Vector2 grab = m.HandlePosition(EnvelopeHandle.Attack) + new Vector2(3f, 2f);
            Assert.That(m.BeginDrag(1, grab), Is.True);
            Assert.That(m.ActiveHandle, Is.EqualTo(EnvelopeHandle.Attack));
            m.Drag(1, grab, changed);
            Assert.That(changed, Is.Empty, "no movement, no change");
            m.Drag(1, grab + new Vector2(40.5f, 30f), changed);
            Assert.That(changed, Is.EqualTo(new[] { EnvelopeField.Attack }));
            Assert.That(m.Attack, Is.GreaterThan(before[0]));
            Assert.That(new[] { m.Decay, m.Sustain, m.Release }, Is.EqualTo(new[] { before[1], before[2], before[3] }));
            m.Drag(1, new Vector2(2000f, 50f), changed);
            Assert.That(m.Attack, Is.EqualTo(10f), "clamped at the range's maximum");
            m.Drag(1, new Vector2(-2000f, 50f), changed);
            Assert.That(m.Attack, Is.EqualTo(0f), "clamped at the range's minimum");
            Assert.That(m.EndDrag(1), Is.True);

            // Decay and sustain: one handle, two values.
            before = Values();
            changed.Clear();
            Vector2 d = m.HandlePosition(EnvelopeHandle.DecaySustain);
            Assert.That(m.BeginDrag(2, d), Is.True);
            Assert.That(m.BeginDrag(3, m.HandlePosition(EnvelopeHandle.Release)), Is.False, "one drag at a time");
            m.Drag(2, d + new Vector2(0f, -10f), changed);
            Assert.That(changed, Is.EqualTo(new[] { EnvelopeField.Sustain }), "a vertical move changes only the sustain");
            Assert.That(m.Sustain, Is.EqualTo(before[2] + 0.1f).Within(1e-5f));
            changed.Clear();
            m.Drag(2, new Vector2(2000f, -2000f), changed);
            Assert.That(changed, Is.EqualTo(new[] { EnvelopeField.Decay, EnvelopeField.Sustain }));
            Assert.That((m.Decay, m.Sustain), Is.EqualTo((10f, 1f)));
            m.Drag(2, new Vector2(-2000f, 2000f), changed);
            Assert.That((m.Decay, m.Sustain), Is.EqualTo((0f, 0f)));
            Assert.That((m.Attack, m.Release), Is.EqualTo((before[0], before[3])));
            m.EndDrag(2);

            // Release.
            before = Values();
            changed.Clear();
            Vector2 r = m.HandlePosition(EnvelopeHandle.Release);
            Assert.That(m.BeginDrag(3, r), Is.True);
            m.Drag(3, r + new Vector2(20f, -50f), changed);
            Assert.That(changed, Is.EqualTo(new[] { EnvelopeField.Release }));
            m.Drag(3, new Vector2(5000f, 0f), changed);
            Assert.That(m.Release, Is.EqualTo(10f));
            Assert.That(new[] { m.Attack, m.Decay, m.Sustain }, Is.EqualTo(new[] { before[0], before[1], before[2] }));
            Assert.That(m.EndDrag(4), Is.False);
            Assert.That(m.EndDrag(3), Is.True);
            Assert.That(m.ActiveHandle, Is.EqualTo(EnvelopeHandle.None));
        }

        [Test]
        public void SetClampsToTheTimeScale()
        {
            var m = Model();
            Assert.That(m.Set(EnvelopeField.Attack, 20f), Is.True);
            Assert.That(m.Attack, Is.EqualTo(10f));
            m.Set(EnvelopeField.Sustain, -1f);
            Assert.That(m.Sustain, Is.Zero);
            m.SetTimeScale(0f, 2f, null, null);
            Assert.That(m.Attack, Is.EqualTo(2f), "values already set are clamped to a new range");
            Assert.That(m.Set(EnvelopeField.Attack, 2f), Is.False);
        }

        [Test]
        public void CurvePassesThroughTheEnvelopeAtSegmentEndsAndMidpoints()
        {
            const float rate = 1000f;
            float attack = 0.1f, decay = 0.2f, sustain = 0.4f, release = 0.3f; // 100, 200 and 300 updates

            var m = Model();
            m.Set(EnvelopeField.Attack, attack);
            m.Set(EnvelopeField.Decay, decay);
            m.Set(EnvelopeField.Sustain, sustain);
            m.Set(EnvelopeField.Release, release);
            IReadOnlyList<EnvelopeSegment> segments = m.Segments;
            Assert.That(segments, Has.Count.EqualTo(4));

            var env = new AdsrEnvelope();
            env.Init(rate);
            env.attackSeconds = attack;
            env.decaySeconds = decay;
            env.sustainLevel = sustain;
            env.releaseSeconds = release;
            env.GateOn();

            var expected = new List<(string, float, float)>();
            float Run(int updates)
            {
                float v = 0f;
                for (int k = 0; k < updates; k++) v = env.Next();
                return v;
            }
            expected.Add(("attack midpoint", Run(50), segments[0].LevelAt(0.5f)));
            expected.Add(("attack end", Run(50), segments[0].LevelAt(1f)));
            Assert.That(env.Stage, Is.EqualTo(EnvelopeStage.Decay));
            expected.Add(("decay midpoint", Run(100), segments[1].LevelAt(0.5f)));
            expected.Add(("decay end", Run(100), segments[1].LevelAt(1f)));
            Assert.That(env.Stage, Is.EqualTo(EnvelopeStage.Sustain));
            expected.Add(("sustain", Run(37), segments[2].LevelAt(0.5f)));
            env.GateOff();
            expected.Add(("release midpoint", Run(150), segments[3].LevelAt(0.5f)));
            expected.Add(("release end", Run(150), segments[3].LevelAt(1f)));
            Assert.That(env.Stage, Is.EqualTo(EnvelopeStage.Idle));

            foreach ((string what, float primitive, float drawn) in expected)
                Assert.That(drawn, Is.EqualTo(primitive).Within(1e-4f), what);

            // The drawn points sit at those levels.
            Vector2 mid = m.SegmentPoint(segments[1], 0.5f);
            Assert.That(mid.y, Is.EqualTo(110f - 100f * expected[2].Item2).Within(1e-2f));
            Assert.That(segments[0].x0, Is.EqualTo(10f));
            Assert.That(segments[1].x0, Is.EqualTo(segments[0].x1), "the pieces join");
            Assert.That(segments[2].x0, Is.EqualTo(segments[1].x1));
            Assert.That(segments[3].x0, Is.EqualTo(segments[2].x1));
        }
    }
}
