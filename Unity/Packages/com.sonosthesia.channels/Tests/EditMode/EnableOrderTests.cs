using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// Invariant 6: the order of enabling changes nothing (plan M5). A hub, a source and a pool,
    /// enabled in each of the six orders, give the same handler calls after two frames.
    /// </summary>
    public sealed class EnableOrderTests
    {
        private static IEnumerable<TestCaseData> Orders()
        {
            string[][] orders =
            {
                new[] { "hub", "source", "pool" },
                new[] { "hub", "pool", "source" },
                new[] { "source", "hub", "pool" },
                new[] { "source", "pool", "hub" },
                new[] { "pool", "hub", "source" },
                new[] { "pool", "source", "hub" },
            };
            foreach (string[] order in orders)
                yield return new TestCaseData((object)order).SetName($"EnableOrder_{string.Join("_", order)}");
        }

        private static List<string> Run(string[] order)
        {
            List<string> log = new();
            RecordingStreamHandler.Log = log;
            GameObject root = new("hub");
            GameObject template = new("template");
            try
            {
                template.SetActive(false);
                template.AddComponent<RecordingStreamHandler>().RecordUpdates = true;

                ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
                hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("lamps", addedFields: "pitch:fixed", tail: 0.05f));
                hub.enabled = false;

                GameObject sourceObject = new("source");
                sourceObject.transform.SetParent(root.transform, false);
                ChannelSequencer source = sourceObject.AddComponent<ChannelSequencer>();
                source.Configure("lamps", new[]
                {
                    new SequencerStep(0f, 0.01f, 60),
                    new SequencerStep(0f, 1f, 61),
                }, 0f, true);
                source.enabled = false;

                GameObject poolObject = new("pool");
                poolObject.transform.SetParent(root.transform, false);
                StreamPool pool = poolObject.AddComponent<StreamPool>();
                pool.Configure("lamps", template);
                pool.enabled = false;

                hub.ManualTime = 0;
                foreach (string component in order)
                {
                    switch (component)
                    {
                        case "hub": hub.enabled = true; break;
                        case "source": source.enabled = true; break;
                        case "pool": pool.enabled = true; break;
                    }
                }

                // Two frames, each as Unity runs one: sources and consumers in Update, the hub in LateUpdate.
                for (int frame = 0; frame < 2; frame++)
                {
                    double now = frame / 60.0;
                    hub.ManualTime = now;
                    source.Tick();
                    pool.Refresh();
                    hub.StepManual(now);
                }
                // Stream identifiers differ from run to run; the pattern must not.
                return Normalise(log);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(template);
                RecordingStreamHandler.Log = null;
            }
        }

        private static List<string> Normalise(List<string> log)
        {
            Dictionary<string, string> names = new();
            List<string> normalised = new();
            foreach (string entry in log)
            {
                string[] words = entry.Split(' ');
                for (int i = 0; i < words.Length; i++)
                {
                    if (!words[i].StartsWith("#")) continue;
                    if (!names.TryGetValue(words[i], out string name))
                        names[words[i]] = name = $"s{names.Count}";
                    words[i] = name;
                }
                normalised.Add(string.Join(" ", words));
            }
            return normalised;
        }

        [TestCaseSource(nameof(Orders))]
        public void EnabledInAnyOrder_TheSameCallsAfterTwoFrames(string[] order)
        {
            List<string> reference = Run(new[] { "hub", "source", "pool" });
            Assert.That(reference, Is.EqualTo(new[]
            {
                "begin s0 on 0", "begin s1 on 1",
                "update s0 Live", "update s1 Live",
                "end s0 Released", "update s0 Released", "update s1 Live",
            }));
            Assert.That(Run(order), Is.EqualTo(reference));
        }
    }
}
