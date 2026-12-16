using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.ProcGeo.Signals;
using Sonosthesia.Signals;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace Sonosthesia.ProcGeo.SceneTests
{
    /// <summary>
    /// The Phase 7 scene on the demo track (plan §5.6): every route reaches a Geometry Control
    /// Slots that has a target and the route's slot, and playing the track from the director's
    /// initial time, one frame of 1/60 s at a time, strikes the membrane and moves every routed
    /// parameter. Ignored without the demo track, which git ignores.
    /// </summary>
    public sealed class TreeAndMembraneOnTrackTests
    {
        private const double FrameTime = 1.0 / 60.0;
        /// <summary>Long enough for every routed signal to change on the Anubis track (M11: 27 kicks, damping 1.9 to 2.6).</summary>
        private const double Span = 30.0;

        /// <summary>What one route did while the track played.</summary>
        private sealed class Reading
        {
            public string Slot;
            public bool Held;
            public float Min = float.MaxValue;
            public float Max = float.MinValue;
            public int MostImpulses;

            public void Add(float value)
            {
                Held = true;
                Min = Mathf.Min(Min, value);
                Max = Mathf.Max(Max, value);
            }

            public override string ToString() => $"{Slot}: held {Held}, {Min:0.###} to {Max:0.###}, impulses {MostImpulses}";
        }

        [Test]
        public void EveryRouteReachesItsSlotAndTheTrackMovesIt()
        {
            DemoScene demo = ReactiveGeometryDemoCatalogue.Scenes.Single(s => s.NeedsDemoTrack);
            if (!File.Exists(ReactiveGeometryDemoCatalogue.DemoTrackAnalysisPath))
                Assert.Ignore("No demo track: run Sonosthesia/Control Signals/Phase 9/Import Demo Track.");
            if (!File.Exists(demo.AssetPath))
                Assert.Ignore($"{demo.AssetPath} does not exist: run Sonosthesia/Reactive Geometry/Phase 7/Create All.");
            if (SceneManager.GetSceneByPath(demo.AssetPath).isLoaded)
                Assert.Ignore($"{demo.AssetPath} is open in the Editor: open another scene first.");

            Scene scene = EditorSceneManager.OpenScene(demo.AssetPath, OpenSceneMode.Additive);
            try
            {
                PlayableDirector director = Find<PlayableDirector>(scene);
                ControlSignalTarget target = Find<ControlSignalTarget>(scene);
                director.RebuildGraph();
                Assert.That(target.Problems, Is.Empty, () => string.Join("\n", target.Problems));
                Assert.That(target.Routes, Is.Not.Empty, "routes");

                // Every route names an adapter with a target and the route's slot.
                var readings = new List<(ControlRoute Route, GeometryControlSlots Slots, int Index, Reading Reading)>();
                foreach (ControlRoute route in target.Routes)
                {
                    var slots = route.Target as GeometryControlSlots;
                    Assert.That(slots, Is.Not.Null, $"{route.Output}: routed to a Geometry Control Slots");
                    Assert.That(slots.Problem, Is.Null.Or.Empty, $"{route.Output}: {slots.Problem}");
                    Assert.That(slots.Target, Is.Not.Null, $"{route.Output}: the slots have a target");
                    int index = slots.Target.IndexOf(route.Slot);
                    Assert.That(index, Is.Not.Negative, $"{route.Output}: {route.Slot} is a parameter of {slots.Target.GetType().Name}");
                    readings.Add((route, slots, index, new Reading { Slot = route.Slot }));
                }

                // Play the track from where the scene starts it.
                for (double t = director.initialTime; t < director.initialTime + Span; t += FrameTime)
                {
                    director.time = t;
                    director.Evaluate();
                    target.Evaluate();
                    foreach ((ControlRoute _, GeometryControlSlots slots, int index, Reading reading) in readings)
                        Read(slots.Target, index, reading);
                }

                foreach ((ControlRoute route, GeometryControlSlots slots, int index, Reading reading) in readings)
                {
                    GeometryParameterKind kind = slots.Target.Parameters[index].Kind;
                    if (kind == GeometryParameterKind.Event)
                    {
                        Assert.That(reading.MostImpulses, Is.Positive, $"{route.Output}: the track struck the membrane ({reading})");
                        continue;
                    }
                    Assert.That(reading.Held, Is.True, $"{route.Output}: the parameter took the routed value ({reading})");
                    Assert.That(float.IsFinite(reading.Min) && float.IsFinite(reading.Max), Is.True, $"{route.Output}: finite ({reading})");
                    Assert.That(reading.Max, Is.GreaterThan(reading.Min), $"{route.Output}: the value moved with the track ({reading})");
                }
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>What the parameter holds now: a deformer's override, or the host's value for the membrane.</summary>
        private static void Read(IGeometryParameterTarget parameters, int index, Reading reading)
        {
            switch (parameters)
            {
                case HostBoundComponent component:
                    if (component.TryGetOverride(index, out Vector3 value))
                        reading.Add(value.x);
                    break;
                case ProceduralMeshParameters mesh:
                    string name = mesh.Parameters[index].Name;
                    if (name == ProceduralMeshParameters.Stiffness)
                        reading.Add(mesh.Target.Parameters.stiffness);
                    else if (name == ProceduralMeshParameters.Damping)
                        reading.Add(mesh.Target.Parameters.damping);
                    else if (name == ProceduralMeshParameters.ImpulseTrigger)
                        reading.MostImpulses = Mathf.Max(reading.MostImpulses, mesh.ImpulseSource.ActiveEventCount);
                    else
                        Assert.Fail($"No reading for {name}");
                    break;
                default:
                    Assert.Fail($"No reading for {parameters.GetType().Name}");
                    break;
            }
        }

        private static T Find<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<T>(true)).First(found => found != null);
    }
}
