using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using UnityEditor.Compilation;
using UnityEngine;

namespace Sonosthesia.Testing.Tests
{
    /// <summary>No component of a package keeps part of its running state across a script reload (<see cref="RuntimeState"/>).</summary>
    [NoAutoStaticsCleanup]
    public sealed class RuntimeStateTests
    {
        private sealed class Sample : MonoBehaviour
        {
            [Serializable]
            public struct Kept { public int A; }

            public struct Lost { public int A; }

#pragma warning disable 169, 414, 649
            private int _count;
            private Kept[] _kept;
            private Vector3 _position;
            private Lost[] _lost;
            private int[][] _nested;
            private Action _action;
            private readonly List<int> _fixed = new();
            [NonSerialized] private int _marked;
            [SerializeField] private int wanted;
            public int Shown;
#pragma warning restore 169, 414, 649
        }

        [Test]
        public void TheCheckSeesWhatUnitySerializes()
        {
            string[] seen = typeof(Sample).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Where(RuntimeState.IsCarriedOver).Select(f => f.Name).OrderBy(n => n).ToArray();
            Assert.That(seen, Is.EqualTo(new[] { "_count", "_kept", "_position" }));
        }

        public static IEnumerable<string> RuntimeAssemblies() =>
            CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies)
                .Where(a => a.sourceFiles.Length > 0 && a.sourceFiles[0].Replace('\\', '/').StartsWith("Packages/com.sonosthesia.", StringComparison.Ordinal))
                .Select(a => a.name).OrderBy(n => n);

        /// <summary>
        /// The assemblies whose fields were not gone through yet, with how many each may have. A
        /// field there may hold what must survive (a rest value captured from the scene), so each
        /// is a decision of its section. The numbers only go down: lower one when fields are
        /// marked, remove the line at zero.
        /// </summary>
        private static readonly Dictionary<string, int> NotYet = new()
        {
            { "Sonosthesia.Link.Channels", 1 },
            { "Sonosthesia.Link.Graph.Channels", 8 },
            { "Sonosthesia.Link.UI", 9 },
            { "Sonosthesia.Link.Unity", 8 },
            { "Sonosthesia.Midi.RtMidi", 1 },
            { "Sonosthesia.Midi.Unity", 17 },
            { "Sonosthesia.ProcGeo.Runtime.URP", 60 },
            { "Sonosthesia.ProcGeo.Signals", 2 },
            { "Sonosthesia.Signals.Runtime", 17 },
            // Three of these are kept on purpose: the materials UrpLitColorControlSlot replaced.
            { "Sonosthesia.Signals.Slots.Runtime", 24 },
            { "Sonosthesia.Signals.Xas.Text.Runtime", 6 },
            { "Sonosthesia.Sound.UI.Synth", 10 },
            { "Sonosthesia.Sound.Unity", 19 },
        };

        [TestCaseSource(nameof(RuntimeAssemblies))]
        public void NoComponentCarriesItsRunningStateOver(string assembly)
        {
            System.Reflection.Assembly loaded = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies()
                .Single(a => a.GetName().Name == assembly);
            List<string> found = RuntimeState.CarriedOver(loaded);
            NotYet.TryGetValue(assembly, out int allowed);
            Assert.That(found.Count, Is.LessThanOrEqualTo(allowed), $"{found.Count} fields:\n{string.Join("\n", found)}");
            Assert.That(found.Count, Is.EqualTo(allowed), $"fewer than the table says: set {assembly} to {found.Count}");
        }
    }
}
