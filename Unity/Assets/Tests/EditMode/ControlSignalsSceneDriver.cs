using System;
using System.IO;
using NUnit.Framework;
using Sonosthesia.Signals;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Sonosthesia.ControlSignals.SceneTests
{
    /// <summary>
    /// Opens a generated demo scene additively and plays its Timeline frame by
    /// frame, evaluating the control target after every director evaluation.
    /// </summary>
    internal sealed class ControlSignalsSceneDriver : IDisposable
    {
        public const double FrameTime = 1.0 / 60.0;

        private readonly Scene _scene;

        public PlayableDirector Director { get; }
        public ControlSignalTarget Target { get; }
        public double Time { get; private set; }

        public ControlSignalsSceneDriver(string scenePath)
        {
            if (!File.Exists(scenePath))
                Assert.Ignore($"{scenePath} has not been generated; run the Sonosthesia/Control Signals builders.");
            _scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            Director = Find<PlayableDirector>();
            Target = Find<ControlSignalTarget>();
            Director.RebuildGraph();
            Assert.That(Target.Problems, Is.Empty, () => string.Join("\n", Target.Problems));
            Seek(0);
        }

        public T Find<T>() where T : Component
        {
            foreach (GameObject root in _scene.GetRootGameObjects())
            {
                T found = root.GetComponentInChildren<T>(true);
                if (found)
                    return found;
            }
            throw new InvalidOperationException($"No {typeof(T).Name} in {_scene.path}.");
        }

        public T Find<T>(string name) where T : Component
        {
            foreach (GameObject root in _scene.GetRootGameObjects())
                foreach (T candidate in root.GetComponentsInChildren<T>(true))
                    if (candidate.name == name)
                        return candidate;
            throw new InvalidOperationException($"No {typeof(T).Name} named '{name}' in {_scene.path}.");
        }

        /// <summary>Evaluates one frame at <paramref name="time"/>.</summary>
        public void Seek(double time)
        {
            Time = time;
            Director.time = time;
            Director.Evaluate();
            Target.Evaluate();
        }

        /// <summary>Plays continuously (forward or backward) to <paramref name="time"/>, one frame at a time.</summary>
        public void PlayTo(double time, Action<double> onFrame = null)
        {
            double direction = Math.Sign(time - Time);
            while (direction != 0 && (time - Time) * direction > 1e-9)
            {
                double next = Time + direction * FrameTime;
                if ((time - next) * direction < 0)
                    next = time;
                Seek(next);
                onFrame?.Invoke(Time);
            }
        }

        public float Float(string output)
        {
            Assert.That(Target.TryGetOutput(output, out float value), Is.True, $"output '{output}'");
            return value;
        }

        public T Output<T>(string output) where T : unmanaged
        {
            Assert.That(Target.TryGetOutput(output, out T value), Is.True, $"output '{output}'");
            return value;
        }

        public int OutputEvents(string output)
        {
            Assert.That(Target.Executor.TryGetOutputIndex(output, out int index), Is.True, $"output '{output}'");
            return Target.Executor.GetOutputEventCount(index);
        }

        public bool InputAvailable(string input)
        {
            Assert.That(Target.Graph.TryGetInputIndex(input, out int index), Is.True, $"input '{input}'");
            return Target.IsInputAvailable(index);
        }

        public void Dispose()
        {
            if (_scene.IsValid())
                EditorSceneManager.CloseScene(_scene, true);
        }

        public static void Destroy(Object value)
        {
            if (value)
                Object.DestroyImmediate(value);
        }
    }
}
