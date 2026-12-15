using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Xas;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace Sonosthesia.ControlSignals.PlayModeTests
{
    /// <summary>
    /// Phase 9: the first XAS 2 tests in Play Mode. A Timeline plays the
    /// conformance fixture; the kick trigger is routed to a force field's
    /// pulse, and a body above it must be still before the first kick and
    /// thrown after it.
    /// </summary>
    public sealed class Xas2PhysicsPlayModeTests
    {
        private const string FixturePath = "Packages/com.sonosthesia.xas/Tests/EditMode/Fixtures/conformance.xas";
        private const string KickRequest = "xas:drums.hits;label=kick;op=trigger";

        private readonly List<Object> _objects = new();

        private T Keep<T>(T value) where T : Object
        {
            _objects.Add(value);
            return value;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object value in _objects)
                if (value != null)
                    Object.Destroy(value);
            _objects.Clear();
        }

        private static CompiledControlGraph KickGraph()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput(KickRequest, ControlSignalKind.Event, ControlValueType.Float);
            int output = builder.AddOutput("kick", ControlSignalKind.Event, ControlValueType.Float);
            builder.Connect(input, output, "Value");
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join("\n", result.Errors));
            return result.CreateAsset();
        }

        [UnityTest]
        public IEnumerator KickTrigger_ThrowsABody_ThroughAForceField()
        {
            Xas2Analysis analysis = Keep(Xas2Analysis.CreateFromBytes(File.ReadAllBytes(Path.GetFullPath(FixturePath)), "Conformance"));
            Assert.That(analysis.IsValid, Is.True, analysis.Error);
            Xas2EventStreamInfo hits = analysis.File.GetEvents("drums.hits").Info;
            Assert.That(Xas2EventFilter.TryCreate(hits, null, new[] { "kick" }, null, out Xas2EventFilter filter, out string error), Is.True, error);
            double firstKick = analysis.File.GetView("drums.hits", filter).Start(0);

            TimelineAsset timeline = Keep(ScriptableObject.CreateInstance<TimelineAsset>());
            Xas2Track track = timeline.CreateTrack<Xas2Track>(null, "XAS");
            TimelineClip clip = track.CreateClip<Xas2Clip>();
            ((Xas2Clip)clip.asset).Analysis = analysis;
            clip.start = 0;
            clip.duration = analysis.Duration;

            var targetObject = Keep(new GameObject("Target"));
            ControlSignalTarget target = targetObject.AddComponent<ControlSignalTarget>();
            target.SetGraph(Keep(KickGraph()));

            var fieldObject = Keep(new GameObject("Field"));
            fieldObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.up));
            ControlForceField field = fieldObject.AddComponent<ControlForceField>();
            field.Shape = ControlFieldShape.Directional;
            field.Falloff = ControlFieldFalloff.None;
            field.Radius = 5f;
            field.PulseScale = 2f;

            GameObject cube = Keep(GameObject.CreatePrimitive(PrimitiveType.Cube));
            cube.transform.position = new Vector3(0, 1, 0);
            Rigidbody body = cube.AddComponent<Rigidbody>();
            body.useGravity = false;
            target.SetRoutes(new ControlRoute("kick", field, ControlForceField.PulseSlot));

            var directorObject = Keep(new GameObject("Director"));
            PlayableDirector director = directorObject.AddComponent<PlayableDirector>();
            director.playOnAwake = false;
            director.timeUpdateMode = DirectorUpdateMode.GameTime;
            director.playableAsset = timeline;
            director.SetGenericBinding(track, target);
            director.Play();

            // Before the first kick: still.
            while (director.time < firstKick - 0.1)
                yield return null;
            Assert.That(body.linearVelocity.magnitude, Is.LessThan(1e-4f), $"before the first kick at {firstKick:0.00} s");
            Assert.That(cube.transform.position.y, Is.EqualTo(1f).Within(1e-4f));

            // After it: thrown up the field's forward.
            while (director.time < firstKick + 0.3)
                yield return null;
            Assert.That(body.linearVelocity.y, Is.GreaterThan(0.5f), "the kick's pulse gave the body a change of velocity");
            Assert.That(cube.transform.position.y, Is.GreaterThan(1.05f));
            Assert.That(target.Problems, Is.Empty, string.Join(" | ", target.Problems));

            // The mixer's playhead and Find work in Play Mode (spike T2).
            Xas2TrackMixerBehaviour mixer = Xas2TrackMixerBehaviour.Find(target, "xas");
            Assert.That(mixer, Is.Not.Null);
            Assert.That(mixer.TryGetPlayhead(out Xas2Playhead playhead), Is.True);
            Assert.That(playhead.SourceTime, Is.EqualTo(director.time).Within(0.1));
            director.Stop();
        }
    }
}
