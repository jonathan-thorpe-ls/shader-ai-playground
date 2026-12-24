using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Visuals.Channels;
using Sonosthesia.Visuals.Demos;
using Sonosthesia.Visuals.Demos.Editor;
using Sonosthesia.Visuals.Graphs;
using Sonosthesia.Visuals.Signals;
using Unity.Scripting.LifecycleManagement;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

namespace Sonosthesia.Visuals.SceneTests
{
    /// <summary>The scenes of Phase 1 as they are saved: everything resolves, and every track moves every control.</summary>
    [NoAutoStaticsCleanup]
    public sealed class VisualsSceneTests
    {
        private Scene _scene;

        private static string[] Names => VisualsPhase1Builder.SceneNames;
        private static VisualsSamples.Sample[] Samples => VisualsSamples.All;

        [TearDown]
        public void Close()
        {
            if (_scene.IsValid()) EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
        }

        [Test]
        public void Sample_CompilesWithoutErrors([ValueSource(nameof(Samples))] VisualsSamples.Sample sample)
        {
            if (sample.MainPath.EndsWith(".vfx")) Assert.That(VfxGraphEdit.Errors(sample.MainPath), Is.Empty);
            else Assert.That(UnityEditor.ShaderUtil.ShaderHasError(UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(sample.MainPath)), Is.False);
        }

        [Test]
        public void Scene_HasNoProblems([ValueSource(nameof(Names))] string name)
        {
            Open(name);
            foreach (VisualControls part in All<VisualControls>()) Assert.That(part.Problems, Is.Empty, part.name);
            foreach (VisualEvents part in All<VisualEvents>()) Assert.That(part.Problems, Is.Empty, part.name);
            foreach (VisualPoints part in All<VisualPoints>()) Assert.That(part.Problems, Is.Empty, part.name);
            foreach (VisualControlSlots part in All<VisualControlSlots>()) Assert.That(part.Problems, Is.Empty, part.name);
            ControlSignalTarget target = All<ControlSignalTarget>().Single();
            Assert.That(target.Problems, Is.Empty, target.name);
            VisualControlSlots[] slots = All<VisualControlSlots>();
            foreach (ControlRoute route in target.Routes)
            {
                Assert.That(slots, Does.Contain(route.Target), route.Slot);
                Assert.That(((VisualControlSlots)route.Target).TryGetControlSlot(ControlSignalId.FromString(route.Slot), out _, out _), Is.True, route.Slot);
            }
            ChannelDeclaration channel = All<ControlChannelHub>().Single().Declarations.Single();
            foreach (ChannelVisualTarget part in All<ChannelVisualTarget>()) Assert.That(part.ChannelName, Is.EqualTo(channel.name));
        }

        /// <summary>At rest an effect is Unity's, so what a control returns to is the default of the property it writes.</summary>
        [Test]
        public void EveryControl_RestsWhereItsSampleDoes([ValueSource(nameof(Names))] string name)
        {
            Open(name);
            var wrong = new List<string>();
            foreach (VisualControls part in All<VisualControls>())
            {
                var bare = new GameObject("Bare", typeof(VisualEffect));
                try
                {
                    var effect = bare.GetComponent<VisualEffect>();
                    if (part.Effect != null) effect.visualEffectAsset = part.Effect.visualEffectAsset;
                    foreach (VisualControl control in part.Controls)
                    {
                        // The rest of a rate is a speed, and an element of an array has no default.
                        if (control.mode == VisualControlMode.Rate || control.element >= 0) continue;
                        Vector4? own = part.Effect != null ? DefaultOf(effect, control) : DefaultOf(part.Renderer.sharedMaterial.shader, control);
                        if (own == null || (own.Value - control.rest).magnitude > 0.001f)
                            wrong.Add($"{part.name}: {control.name} rests at {control.rest}, {control.property} is {own?.ToString() ?? "missing"}");
                    }
                }
                finally { Object.DestroyImmediate(bare); }
            }
            Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        }

        private static Vector4? DefaultOf(VisualEffect effect, VisualControl control) => control.type switch
        {
            VisualControlType.Float when effect.HasFloat(control.property) => new Vector4(effect.GetFloat(control.property), 0f, 0f, 0f),
            VisualControlType.Color when effect.HasVector4(control.property) => effect.GetVector4(control.property),
            VisualControlType.Vector3 when effect.HasVector3(control.property) => effect.GetVector3(control.property),
            _ => null
        };

        private static Vector4? DefaultOf(Shader shader, VisualControl control)
        {
            int index = shader.FindPropertyIndex(control.property);
            if (index < 0) return null;
            return control.type == VisualControlType.Float ? new Vector4(shader.GetPropertyDefaultFloatValue(index), 0f, 0f, 0f) : shader.GetPropertyDefaultVectorValue(index);
        }

        [Test]
        public void Timelines_PlayTheAudioAndItsAnalysis([ValueSource(nameof(Names))] string name)
        {
            Open(name);
            PlayableDirector director = All<PlayableDirector>().Single();
            for (int track = 0; track < VisualsPhase1Builder.Tracks.Length; track++)
            {
                TimelineAsset timeline = VisualsPhase1Builder.TimelineOf(track);
                TimelineClip[] clips = timeline.GetRootTracks().SelectMany(t => t.GetClips()).ToArray();
                TimelineClip analysis = clips.Single(c => c.asset is Xas2Clip);
                Assert.That(((Xas2Clip)analysis.asset).Analysis, Is.EqualTo(VisualsPhase1Builder.Analysis(track)));
                Assert.That(analysis.start, Is.EqualTo(VisualsPhase1Builder.AnalysisStart).Within(1e-4));
                Assert.That(clips.Single(c => c.asset is AudioPlayableAsset).start, Is.Zero);
                foreach (PlayableBinding output in timeline.outputs)
                    Assert.That(director.GetGenericBinding(output.sourceObject), Is.Not.Null, $"{timeline.name}: {output.streamName}");
            }
        }

        /// <summary>Passages where a track is at work, in seconds: a quiet one, a drop and a loud one.</summary>
        private static readonly double[][] Passages = { new double[] { 4, 24, 118 }, new double[] { 8, 28, 121 }, new double[] { 36, 59, 126 } };

        // What a scene keeps still on purpose.
        private static readonly string[] Constant = { "visual.ownSpawn", "visual.hold", "visual.ownTime", "visual.ownMotion", "visual.ownLights" };

        [Test]
        public void EveryOutput_Moves_OnEveryTrack([ValueSource(nameof(Names))] string name, [Values(0, 1, 2)] int track)
        {
            Open(name);
            PlayableDirector director = All<PlayableDirector>().Single();
            ControlSignalTarget target = All<ControlSignalTarget>().Single();
            director.playableAsset = VisualsPhase1Builder.TimelineOf(track);
            director.RebuildGraph();
            string[] outputs = target.Routes.Select(r => r.Output).Distinct().ToArray();
            var low = new Dictionary<string, Vector4>();
            var high = new Dictionary<string, Vector4>();
            var events = new Dictionary<string, int>();
            foreach (double start in Passages[track])
                for (int frame = 0; frame < 7 * 60; frame++)
                {
                    director.time = start + frame / 60.0;
                    director.Evaluate();
                    target.Evaluate();
                    foreach (string output in outputs)
                    {
                        Vector4 value;
                        if (target.TryGetOutput(output, out float number)) value = new Vector4(number, 0, 0, 0);
                        else if (target.TryGetOutput(output, out Color colour)) value = colour;
                        else
                        {
                            Assert.That(target.Executor.TryGetOutputIndex(output, out int index), Is.True, output);
                            events[output] = events.GetValueOrDefault(output) + target.Executor.GetOutputEventCount(index);
                            continue;
                        }
                        if (frame < 6) continue; // The first frames after a jump settle.
                        low[output] = low.TryGetValue(output, out Vector4 l) ? Vector4.Min(l, value) : value;
                        high[output] = high.TryGetValue(output, out Vector4 h) ? Vector4.Max(h, value) : value;
                    }
                }
            // The bands of a spectrum are one output in many parts: a track may well leave one of them quiet.
            var still = low.Keys.Except(Constant).GroupBy(output => output.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'))
                .Where(parts => parts.Max(output => (high[output] - low[output]).magnitude) <= 0.1f)
                .Select(parts => $"{parts.Key} hardly moves: {low[parts.First()]} to {high[parts.First()]}")
                .Concat(events.Where(e => e.Value <= 4).Select(e => $"{e.Key} has {e.Value} events")).ToArray();
            Assert.That(still, Is.Empty, string.Join("\n", still));
        }

        private void Open(string name)
        {
            string path = $"{VisualsPhase1.Folder}/{name}.unity";
            if (!File.Exists(path)) Assert.Ignore($"{path} has not been generated: run Sonosthesia/Visuals/Phase 1/Create All.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        }

        private T[] All<T>() where T : Component =>
            _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
    }

    /// <summary>Unity's samples as they ship, copied beside the opened ones for the Play Mode comparison.</summary>
    public sealed class OriginalSamples : IPrebuildSetup, IPostBuildCleanup
    {
        public const string Folder = "Assets/TestTemporary/VisualsOriginals";

        public void Setup()
        {
            foreach (VisualsSamples.Sample sample in VisualsSamples.All) VisualsSamples.CopyTo(sample, $"{Folder}/{sample.Name}", "test-original");
        }

        public void Cleanup() => UnityEditor.AssetDatabase.DeleteAsset(Folder);
    }
}
