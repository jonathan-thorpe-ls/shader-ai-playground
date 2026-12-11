// SPDX-License-Identifier: MIT

using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Sound.Probe.Tests
{
    public class ProbeOfflineTests
    {
        const int SampleRate = 48000;
        const float Frequency = 440f;
        const float GainDb = -12f;

        static (int differing, float maxDifference, int firstIndex) Compare(float[] a, float[] b, int count)
        {
            int differing = 0, first = -1;
            float max = 0;
            for (int i = 0; i < count; i++)
            {
                float d = Mathf.Abs(a[i] - b[i]);
                if (a[i] != b[i]) { differing++; if (first < 0) first = i; }
                if (d > max) max = d;
            }
            return (differing, max, first);
        }

        [Test]
        public unsafe void ManualContextEqualsDirectOscillator()
        {
            float[] offline = OfflineProbe.Render(Frequency, GainDb, SampleRate, SampleRate, 256);
            var direct = new float[SampleRate];
            var managed = new float[SampleRate];
            float gain = ProbeGenerator.DbToGain(GainDb);
            fixed (float* p = direct) DirectSine.Render(p, SampleRate, SampleRate, Frequency, gain);
            fixed (float* p = managed) DirectSine.RenderManaged(p, SampleRate, SampleRate, Frequency, gain);

            var burst = Compare(offline, direct, SampleRate);
            var mono = Compare(offline, managed, SampleRate);
            Debug.Log($"M3 offline vs direct Burst: differing={burst.differing} max={burst.maxDifference:E3}; " +
                      $"offline vs direct Mono: differing={mono.differing} max={mono.maxDifference:E3}");
            Assert.That(burst.differing, Is.Zero, $"first difference at {burst.firstIndex}, max {burst.maxDifference:E3}");
        }

        [UnityTest]
        public IEnumerator LiveCaptureEqualsOfflineRender()
        {
            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, probe) = ProbeLiveTests.CreateProbe(Frequency, GainDb, SampleRate * 2, 0);
            yield return ProbeLiveTests.WaitRealtime(2.5f);
            Assert.That(probe.TryQuery(out ProbeQuery query), Is.True, "no generator instance");
            var (live, _) = ProbeLiveTests.ReadCapture(query);
            Object.Destroy(probe.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            float[] offline = OfflineProbe.Render(Frequency, GainDb, SampleRate, live.Length, 256);

            // Align: find the offset of the live capture's start in the offline render.
            int offset = -1;
            for (int k = 0; k < 4096 && offset < 0; k++)
            {
                bool match = true;
                for (int i = 0; i < 64 && match; i++) match = live[i] == offline[k + i];
                if (match) offset = k;
            }
            int count = live.Length - System.Math.Max(offset, 0);
            var shifted = new float[count];
            if (offset >= 0) System.Array.Copy(offline, offset, shifted, 0, count);
            var result = Compare(live, shifted, count);
            Debug.Log($"M3 live vs offline: frames={live.Length} offset={offset} differing={result.differing} max={result.maxDifference:E3}");
            Assert.That(offset, Is.GreaterThanOrEqualTo(0), "live start not found in the offline render");
            Assert.That(result.differing, Is.Zero, $"first difference at {result.firstIndex}");
        }
    }
}
