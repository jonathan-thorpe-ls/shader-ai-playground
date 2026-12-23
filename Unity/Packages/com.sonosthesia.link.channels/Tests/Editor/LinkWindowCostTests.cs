using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Link.Channels.Editor.Tests
{
    /// <summary>A window that covers another one in its tab.</summary>
    internal sealed class LinkCoverWindow : EditorWindow { }

    /// <summary>
    /// What the Link window costs in Play Mode (plan of Phase 5, M4): the main thread's time and what is
    /// allocated a frame, with the window closed, an empty window in its place, hidden behind a tab, open, and open with every
    /// channel unfolded. Eight channels of eight streams set each frame. Each state is measured twice, in turn.
    /// </summary>
    public sealed class LinkWindowCostTests
    {
        private const int Channels = 8, Streams = 8;
        private const double SettleSeconds = 0.6, MeasureSeconds = 2.5;

        private readonly List<(ChannelWriter writer, StreamId id, ChannelFieldHandle x)> _streams = new();

        [TearDown]
        public void TearDown()
        {
            LinkHubProcess.Stop();
            foreach (EditorWindow w in Resources.FindObjectsOfTypeAll<LinkCoverWindow>()) w.Close();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [UnityTest, Explicit("A measurement of about half a minute with the release hub: Link/hub.sh build first"), Category("LinkCost")]
        public IEnumerator TheCostOfTheWindow()
        {
            Assume.That(LinkHubProcess.Running, Is.Null, "stop the hub this Editor started first");
            Assume.That(Resources.FindObjectsOfTypeAll<LinkWindow>(), Is.Empty, "close the Link window first");
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            ControlChannelHub made = new GameObject("Link").AddComponent<ControlChannelHub>();
            made.Configure(ChannelClockMode.Unscaled, false, Enumerable.Range(0, Channels).Select(i => new ChannelDeclaration("c" + i, ChannelSchemas.EmptyName, "x, y, tint:color")).ToArray());
            yield return new EnterPlayMode();
            // The release hub, and not the one in memory, which allocates at each pump.
            Assert.That(LinkHubProcess.Start(LinkHubProcess.Headless, LinkHubProcess.Arguments("", true, "--no-live", "--no-virtual-port", "--inputs", "-", "--outputs", "-", "--for", "60"), out string problem), Is.True, problem);
            ControlChannelHub scene = Object.FindAnyObjectByType<ControlChannelHub>();
            for (int i = 0; i < Channels; i++)
            {
                scene.TryGetChannel("c" + i, out ControlChannel c);
                ChannelWriter w = c.CreateWriter(this);
                for (int k = 0; k < Streams; k++) _streams.Add((w, w.Begin(), c.Schema.GetHandle("x")));
            }
            List<string> lines = new();
            for (int round = 0; round < 2; round++)
                foreach (string state in new[] { "closed", "empty", "hidden", "open", "unfolded" })
                {
                    LinkWindow window = null;
                    if (state == "empty") EditorWindow.GetWindow<LinkCoverWindow>("Cover").position = new Rect(80, 80, 900, 900);
                    else if (state != "closed")
                    {
                        window = LinkWindow.Open();
                        window.position = new Rect(80, 80, 900, 900);
                        yield return Run(0.3);
                        if (state == "unfolded")
                        {
                            SerializedObject so = new(window);
                            SerializedProperty opened = so.FindProperty("opened");
                            opened.arraySize = Channels;
                            for (int i = 0; i < Channels; i++) opened.GetArrayElementAtIndex(i).stringValue = $"Link/c{i}";
                            so.ApplyModifiedPropertiesWithoutUndo();
                        }
                        if (state == "hidden") EditorWindow.GetWindow<LinkCoverWindow>("Cover", true, typeof(LinkWindow));
                    }
                    yield return Run(SettleSeconds);
                    if (window != null) Assert.That(window.Hub.IsConnected, Is.True, window.Hub.Headline);
                    int draws = window != null ? window.Draws : 0;
                    List<double> ms = new(), bytes = new(), drawn = new();
                    using (ProfilerRecorder main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread"))
                    using (ProfilerRecorder gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
                    {
                        for (double until = EditorApplication.timeSinceStartup + MeasureSeconds; EditorApplication.timeSinceStartup < until;)
                        {
                            Step();
                            int before = window != null ? window.Draws : 0;
                            yield return null;
                            ms.Add(main.LastValue * 1e-6);
                            bytes.Add(gc.LastValue);
                            if (window != null && window.Draws != before) drawn.Add(window.LastDrawMicroseconds);
                        }
                    }
                    draws = window != null ? window.Draws - draws : 0;
                    lines.Add($"{round} {state,-9} frames {ms.Count,4}  main thread median {At(ms, 0.5):0.00} ms, p95 {At(ms, 0.95):0.00}  allocated median {At(bytes, 0.5):0} B, mean {bytes.Average():0} B  draws {draws}, median {At(drawn, 0.5):0} us, p95 {At(drawn, 0.95):0}");
                    foreach (EditorWindow w in Resources.FindObjectsOfTypeAll<LinkCoverWindow>()) w.Close();
                    if (window != null) window.Close();
                    if (state == "hidden") Assert.That(draws, Is.EqualTo(0), "a hidden window draws nothing");
                    if (state == "open" || state == "unfolded") Assert.That(draws, Is.InRange(MeasureSeconds * 5, MeasureSeconds * 10 + 2), "ten draws a second at most");
                }
            _streams.Clear();
            yield return new ExitPlayMode();
            Debug.Log("Link window cost\n" + string.Join("\n", lines));
            System.IO.File.WriteAllLines(System.IO.Path.Combine(Application.temporaryCachePath, "link-window-cost.txt"), lines);
        }

        private void Step()
        {
            float v = Mathf.PingPong(Time.unscaledTime, 1f);
            foreach ((ChannelWriter writer, StreamId id, ChannelFieldHandle x) in _streams) writer.Set(id, x, v);
        }

        private IEnumerator Run(double seconds)
        {
            for (double until = EditorApplication.timeSinceStartup + seconds; EditorApplication.timeSinceStartup < until;)
            {
                Step();
                yield return null;
            }
        }

        private static double At(List<double> values, double part)
        {
            if (values.Count == 0) return 0;
            List<double> sorted = values.OrderBy(v => v).ToList();
            return sorted[(int)((sorted.Count - 1) * part)];
        }
    }
}
