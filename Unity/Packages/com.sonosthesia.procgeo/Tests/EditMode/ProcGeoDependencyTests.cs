using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using UnityEditor.PackageManager;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Procgeo does not depend on Control Signals (owner's rule of 2026-12-15, Phase 7 M9), nor,
    /// since Phase 9 M8, on Control Channels or the sections that build on it (instrument, sound,
    /// MIDI, Link): no procgeo assembly references one of their assemblies, no procgeo
    /// <c>.asmdef</c> names one, and the package lists none of their packages. The bridges,
    /// <c>com.sonosthesia.procgeo.signals</c> and <c>com.sonosthesia.procgeo.channels</c>, depend on both sides.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ProcGeoDependencyTests
    {
        private static readonly string[] Forbidden =
        {
            "Sonosthesia.Signals", "Sonosthesia.Channels", "Sonosthesia.Instrument", "Sonosthesia.Sound",
            "Sonosthesia.Midi", "Sonosthesia.Link",
        };

        private static readonly string[] Assemblies =
        {
            "Sonosthesia.ProcGeo.Runtime",
            "Sonosthesia.ProcGeo.Generators",
            "Sonosthesia.ProcGeo.Runtime.URP",
            "Sonosthesia.ProcGeo.Editor",
            "Sonosthesia.ProcGeo.Generators.Editor",
            "Sonosthesia.ProcGeo.Tests.EditMode",
            "Sonosthesia.ProcGeo.Tests.PlayMode",
        };

        private static string PackageRoot =>
            PackageInfo.FindForAssembly(typeof(HostBoundComponent).Assembly).resolvedPath;

        [Test]
        public void NoAssemblyReferencesControlSignals()
        {
            Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
            foreach (string name in Assemblies)
            {
                Assembly assembly = loaded.SingleOrDefault(a => a.GetName().Name == name);
                Assert.That(assembly, Is.Not.Null, $"{name} is not loaded.");
                string[] references = assembly.GetReferencedAssemblies()
                    .Select(reference => reference.Name)
                    .Where(reference => Forbidden.Any(f => reference.StartsWith(f, StringComparison.Ordinal)))
                    .ToArray();
                Assert.That(references, Is.Empty, $"{name} references {string.Join(", ", references)}.");
            }
        }

        [Test]
        public void NoAsmdefNamesControlSignals()
        {
            string[] files = Directory.GetFiles(PackageRoot, "*.asmdef", SearchOption.AllDirectories);
            Assert.That(files, Is.Not.Empty);
            foreach (string file in files)
            foreach (string forbidden in Forbidden)
                Assert.That(File.ReadAllText(file), Does.Not.Contain(forbidden), file);
        }

        [Test]
        public void PackageDoesNotListControlSignals()
        {
            string manifest = File.ReadAllText(Path.Combine(PackageRoot, "package.json"));
            foreach (string package in new[] { "signals", "channels", "instrument", "sound", "midi", "link" })
                Assert.That(manifest, Does.Not.Contain($"\"com.sonosthesia.{package}"));
        }
    }
}
