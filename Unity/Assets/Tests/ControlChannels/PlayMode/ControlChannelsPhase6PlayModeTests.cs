using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.ControlChannels.Demos;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Sonosthesia.ControlChannels.PlayModeTests
{
    /// <summary>
    /// The Play Mode tests and measurements of Control Channels Phase 6 (plan §5.4, M4 and M6):
    /// each scene plays ten seconds with no warning and no problem, and scene 1's strikes carry
    /// the incidence, approach speed and mass the launcher threw them with. A capture of each is
    /// written to <c>Temp/ControlChannelsScenes</c>. Scene 2's precise checks are the scene
    /// tests' (Edit Mode, a manual clock).
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ControlChannelsPhase6PlayModeTests
    {
        private const string ResultFolder = "Temp/ControlChannelsScenes";

        private static IEnumerator Load(string path)
        {
#if UNITY_EDITOR
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated.");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }

        /// <summary>
        /// M4 (D9): scene <c>3 Collisions</c> of Phase 1 played for 20 s twice, with no hold and with
        /// the default hold; the gaps between a parting and the next contact of the same ball with
        /// the floor, and the streams each run began. Explicit; reports to
        /// <c>Temp/ControlChannelsScenes/m4.txt</c>.
        /// </summary>
        [UnityTest, Explicit]
        public IEnumerator M4_TheGapsOfScene3_WithAndWithoutTheHold()
        {
            string report = "";
            foreach (bool hold in new[] { false, true })
            {
                yield return Load("Assets/Scenes/ControlChannels/Phase1/3 Collisions.unity");
                CollisionChannelSource source = Object.FindAnyObjectByType<CollisionChannelSource>();
                if (!hold)
                    source.Configure(source.ChannelName, source.MinimumImpulse, source.MaximumLength, 0f);
                ContactGapMeter meter = source.gameObject.AddComponent<ContactGapMeter>();
                float end = Time.time + 20f;
                while (Time.time < end)
                    yield return null;
                var gaps = meter.Gaps.OrderBy(g => g.Duration).ToList();
                int small = gaps.Count(g => g.Duration < source.HoldTime + 1e-4f && g.Rise < source.HoldDistance);
                report += $"{(hold ? $"hold {source.HoldTime} s / {source.HoldDistance} m" : "no hold")}: {source.StreamsBegun} streams, " +
                          $"{source.Rejoined} rejoined, {gaps.Count} gaps, {small} within the default hold; " +
                          $"gaps (ms/mm): {string.Join(" ", gaps.Select(g => $"{g.Duration * 1000f:0}/{g.Rise * 1000f:0.0}"))}\n";
            }
            Directory.CreateDirectory(ResultFolder);
            File.WriteAllText($"{ResultFolder}/m4.txt", report);
            TestContext.WriteLine(report);
        }

        private const string Phase6Folder = "Assets/Scenes/ControlChannels/Phase6";
        private static readonly string[] Names = { "1 Strike Detail", "2 Touch Detail" };
        private static readonly Dictionary<string, float> CaptureAt = new() { { "1 Strike Detail", 6.3f }, { "2 Touch Detail", 2.2f } };
        private static IEnumerable<TestCaseData> Scenes() => Names.Select(name => new TestCaseData(name).Returns(null));

        /// <summary>A collision stream's entry fields, read the first frame it is seen, and its part speed at its end.</summary>
        private sealed class Entry
        {
            public double Begin;
            public float Incidence, Approach, Mass, PartSpeed = -1f;
            public StreamEndReason Reason;
        }

        private static void ReadEntries(ControlChannel channel, Dictionary<StreamId, Entry> entries)
        {
            foreach (int strand in channel.ActiveStrands)
            {
                StreamView view = channel.View(strand);
                if (entries.ContainsKey(view.Id)) continue;
                entries[view.Id] = new Entry
                {
                    Begin = view.BeginTime,
                    Incidence = view.GetFloat(channel.Schema.GetHandle(ChannelSchemas.CollisionFields.Incidence)),
                    Approach = view.GetFloat(channel.Schema.GetHandle(ChannelSchemas.CollisionFields.ApproachSpeed)),
                    Mass = view.GetFloat(channel.Schema.GetHandle(ChannelSchemas.CollisionFields.Mass)),
                };
            }
            foreach (StrandEvent end in channel.Ended)
                if (entries.TryGetValue(end.Id, out Entry entry))
                {
                    entry.Reason = end.Reason;
                    entry.PartSpeed = channel.View(end.Strand).GetFloat(channel.Schema.GetHandle(ChannelSchemas.CollisionFields.PartSpeed));
                }
        }

        [UnityTest, TestCaseSource(nameof(Scenes))]
        public IEnumerator Scene_PlaysTenSeconds_WithoutWarnings(string name)
        {
            List<string> messages = new();
            void Listen(string message, string stack, LogType type)
            {
                if (type != LogType.Log) messages.Add($"{type}: {message}");
            }
            Application.logMessageReceived += Listen;
            List<string> lines = new();
            try
            {
                yield return Load($"{Phase6Folder}/{name}.unity");
                yield return null;
                ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
                ControlChannel channel = hub.GetChannel(0);
                StrikeLauncher launcher = Object.FindAnyObjectByType<StrikeLauncher>();
                Dictionary<StreamId, Entry> entries = new();
                float start = Time.realtimeSinceStartup, end = start + 10f;
                int frames = 0;
                bool captured = false;
                while (Time.realtimeSinceStartup < end)
                {
                    if (!captured && Time.realtimeSinceStartup - start >= CaptureAt[name])
                    {
                        Capture(Camera.main, $"{ResultFolder}/Phase6 {name}.png");
                        captured = true;
                    }
                    if (launcher != null)
                        ReadEntries(channel, entries);
                    frames++;
                    yield return null;
                }
                foreach (ControlChannelHub h in Object.FindObjectsByType<ControlChannelHub>())
                    Assert.That(h.Problems, Is.Empty, () => string.Join("\n", h.Problems));
                foreach (StreamPool pool in Object.FindObjectsByType<StreamPool>())
                    Assert.That(pool.Problem, Is.Null, pool.name);
                foreach (TouchSource source in Object.FindObjectsByType<TouchSource>())
                    Assert.That(source.Problem, Is.Null, source.name);
                foreach (CollisionChannelSource source in Object.FindObjectsByType<CollisionChannelSource>())
                    Assert.That(source.Problem, Is.Null, source.name);
                Assert.That(channel.Counters.Begun, Is.GreaterThan(0), $"streams on '{channel.Name}'");
                lines.Add(ChannelStatusOverlay.LineOf(channel, true));

                if (launcher != null)
                {
                    // Each strike begins one stream; they come in the order thrown.
                    List<Entry> seen = entries.Values.OrderBy(e => e.Begin).ToList();
                    List<StrikeLauncher.Strike> thrown = launcher.Thrown.ToList();
                    Assert.That(seen.Count, Is.EqualTo(thrown.Count).Within(1), "a stream per strike");
                    int checkedCount = 0, bounced = 0;
                    for (int i = 0; i < Mathf.Min(seen.Count, thrown.Count); i++)
                    {
                        StrikeLauncher.Strike strike = thrown[i];
                        float sine = Mathf.Sin(strike.Elevation * Mathf.Deg2Rad);
                        Assert.That(seen[i].Incidence, Is.EqualTo(sine).Within(0.03f), $"{strike}: incidence");
                        Assert.That(seen[i].Approach, Is.EqualTo(strike.Speed * sine).Within(0.05f * strike.Speed), $"{strike}: approach");
                        Assert.That(seen[i].Mass, Is.EqualTo(strike.Mass).Within(1e-4f * strike.Mass), $"{strike}: mass");
                        if (seen[i].PartSpeed >= 0f && seen[i].Reason == StreamEndReason.Released)
                        {
                            // Bounciness 0.7 on both, threshold below every strike: each comes back at 0.7.
                            // Bounciness 0.7 on both, the threshold below every strike: each comes
                            // back at 0.7 of its approach above about 1 m/s, and nearer 0.6 below
                            // (PhysX, spike S5).
                            Assert.That(seen[i].PartSpeed, Is.InRange(0.5f * seen[i].Approach, 0.75f * seen[i].Approach), $"{strike}: part speed");
                            bounced++;
                        }
                        lines.Add($"{strike} -> incidence {seen[i].Incidence:0.000}, approach {seen[i].Approach:0.00} m/s, mass {seen[i].Mass:0.00} kg, " +
                                  (seen[i].PartSpeed >= 0f ? $"{seen[i].Reason} at {seen[i].PartSpeed:0.00} m/s" : "not ended"));
                        checkedCount++;
                    }
                    Assert.That(checkedCount, Is.GreaterThanOrEqualTo(8), "the strikes of ten seconds");
                    Assert.That(bounced, Is.GreaterThanOrEqualTo(8), "every ended strike bounced");
                    Assert.That(Physics.bounceThreshold, Is.EqualTo(0.2f), "the scene's threshold while it plays");
                }
                Directory.CreateDirectory(ResultFolder);
                File.AppendAllText($"{ResultFolder}/playmode.txt",
                    $"Phase 6 {name}\t{frames} frames in 10 s\t{string.Join(" || ", lines)}\n");
            }
            finally
            {
                Application.logMessageReceived -= Listen;
            }
            Assert.That(messages, Is.Empty, () => string.Join("\n", messages));
        }

        private static void Capture(Camera camera, string path)
        {
            if (camera == null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            const int width = 1600, height = 900;
            RenderTexture texture = new(width, height, 24);
            RenderTexture previous = camera.targetTexture;
            camera.targetTexture = texture;
            camera.Render();
            camera.targetTexture = previous;
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = texture;
            Texture2D image = new(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = active;
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
            texture.Release();
            Object.Destroy(texture);
        }
    }
}
