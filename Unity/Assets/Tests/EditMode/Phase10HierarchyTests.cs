using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Sonosthesia.ControlSignals.Showcase;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace Sonosthesia.ControlSignals.SceneTests
{
    /// <summary>
    /// Phase 10 hierarchy (plan §8.1 and §11): each generated Phase 9 scene has
    /// one root named after its file, holding Stage, Playback and Content; every
    /// group sits at the origin with an identity transform; every route and every
    /// route group resolves, and each route group's objects match its outputs.
    /// </summary>
    public sealed class Phase10HierarchyTests
    {
        private static readonly string[] TopGroups = { "Stage", "Playback", "Content" };

        /// <summary>
        /// The deepest an object may sit below the root. The plan says four; a column under its
        /// pivot in a lane group (Content / family / lane group / bar / column) is five, so the parts
        /// of one element may take the fifth level (recorded in plan §16).
        /// </summary>
        private const int MaximumDepth = 4;

        private static IEnumerable<TestCaseData> Cases() =>
            Phase10BaselineTests.Scenes().Select(path => new TestCaseData(path).SetName(
                "Phase10_Hierarchy_" + Path.GetFileName(Path.GetDirectoryName(path)) + "_" + Path.GetFileNameWithoutExtension(path)));

        [Test]
        [TestCaseSource(nameof(Cases))]
        public void OneRoot_StagePlaybackContent_RoutesResolve(string scenePath)
        {
            using var driver = new ControlSignalsSceneDriver(scenePath);
            Scene scene = driver.Target.gameObject.scene;
            GameObject[] roots = scene.GetRootGameObjects();
            Assert.That(roots.Select(r => r.name), Is.EqualTo(new[] { Path.GetFileNameWithoutExtension(scenePath) }), "one root, named after the scene");
            Transform root = roots[0].transform;
            Assert.That(Enumerable.Range(0, root.childCount).Select(i => root.GetChild(i).name), Is.EqualTo(TopGroups));

            Transform stage = root.Find("Stage"), playback = root.Find("Playback"), content = root.Find("Content");
            Camera camera = stage.GetComponentInChildren<Camera>(true);
            Assert.That(camera, Is.Not.Null, "a camera in Stage");
            Assert.That(camera.GetComponent<AudioListener>(), Is.Not.Null, "spike A1: the camera listens");
            Assert.That(playback.GetComponentInChildren<ControlSignalTarget>(true), Is.SameAs(driver.Target), "the target in Playback");
            Assert.That(playback.GetComponentInChildren<PlayableDirector>(true), Is.SameAs(driver.Director), "the director in Playback");

            // Plan §9.2: the root's Showcase View starts the director and knows what to hand a host.
            var view = root.GetComponent<ShowcaseView>();
            Assert.That(view, Is.Not.Null, "a Showcase View on the root");
            Assert.That(view.Director, Is.SameAs(driver.Director));
            Assert.That(view.Target, Is.SameAs(driver.Target));
            Assert.That(view.Camera, Is.SameAs(camera));
            Assert.That(view.Stage, Is.SameAs(stage));
            // Unity's equality: D0 has no audio, and an empty reference is a "fake null".
            Assert.That(view.Audio == driver.Director.GetComponent<AudioSource>(), Is.True, "the view's Audio Source is the director's");
            Assert.That(driver.Director.playOnAwake, Is.False, "the view starts the director, not the director itself");

            var problems = new List<string>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                int depth = Depth(t, root);
                bool part = t.parent != null && t.parent.GetComponent<IControlSlotTarget>() != null;
                if (depth > MaximumDepth && !(depth == MaximumDepth + 1 && part))
                    problems.Add($"{PathOf(t, root)} is {depth} levels below the root");
                if (IsGroup(t) && !Identity(t))
                    problems.Add($"group {PathOf(t, root)} is not at the origin with an identity transform");
            }
            for (int i = 0; i < content.childCount; i++)
                if (!IsGroup(content.GetChild(i)))
                    problems.Add($"{PathOf(content.GetChild(i), root)} is in Content outside any family");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));

            ControlSignalTarget target = driver.Target;
            Assert.That(target.Problems, Is.Empty, string.Join("\n", target.Problems));
            Assert.That(target.ResolvedRouteCount - target.ResolvedGroupRouteCount, Is.EqualTo(target.Routes.Count), "every route resolves");
            // Each route group makes a route for every lane, and its lane group holds those objects and nothing else
            // (a group that lists its objects, such as the plucked links of a rope, lists exactly them).
            IReadOnlyList<ControlRouteGroup> groups = target.RouteGroups;
            IReadOnlyList<string> summaries = target.RouteGroupSummaries;
            int routes = 0;
            for (int index = 0; index < groups.Count; index++)
            {
                ControlRouteGroup group = groups[index];
                Match match = Regex.Match(summaries[index], @"^(\d+) of (\d+) routes");
                Assert.That(match.Success, $"route group '{group.Output}': {summaries[index]}");
                int made = int.Parse(match.Groups[1].Value), lanes = int.Parse(match.Groups[2].Value);
                Assert.That(made, Is.EqualTo(lanes), $"route group '{group.Output}': {summaries[index]}");
                int objects = group.Targets == ControlRouteGroupTargets.Children ? group.Parent.childCount : group.List.Length;
                Assert.That(objects, Is.EqualTo(lanes), $"route group '{group.Output}' has one object per lane, and no other");
                routes += made;
            }
            Assert.That(target.ResolvedGroupRouteCount, Is.EqualTo(routes));
        }

        /// <summary>A kit group: nothing but a Transform, and something in it.</summary>
        private static bool IsGroup(Transform t) => t.childCount > 0 && t.GetComponents<Component>().Length == 1;

        private static bool Identity(Transform t) =>
            t.localPosition == Vector3.zero && t.localRotation == Quaternion.identity && t.localScale == Vector3.one;

        private static int Depth(Transform t, Transform root)
        {
            int depth = 0;
            for (Transform p = t; p != root && p != null; p = p.parent)
                depth++;
            return depth;
        }

        private static string PathOf(Transform t, Transform root) =>
            t == root || t.parent == null ? t.name : PathOf(t.parent, root) + "/" + t.name;
    }
}
