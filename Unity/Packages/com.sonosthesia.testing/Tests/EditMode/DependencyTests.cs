using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Testing.Tests
{
    /// <summary>
    /// The dependency graph is the one <see cref="DependencyTable"/> writes down: in the assembly
    /// definitions, in the package manifests and in what the compiler emitted.
    /// </summary>
    public sealed class DependencyTests
    {
        private const string AssemblyPrefix = "Sonosthesia.";
        private const string PackagePrefix = "com.sonosthesia.";
        private const string Version = "2.0.0";

        [Serializable]
        private class AssemblyDefinition
        {
            public string name;
            public string[] references = Array.Empty<string>();
            public string[] precompiledReferences = Array.Empty<string>();
            public string[] includePlatforms = Array.Empty<string>();
            public bool noEngineReferences;
        }

        private static readonly string PackagesFolder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages"));

        public static IEnumerable<string> PackageNames =>
            Directory.GetDirectories(PackagesFolder, PackagePrefix + "*").Select(p => Path.GetFileName(p).Substring(PackagePrefix.Length)).OrderBy(p => p, StringComparer.Ordinal);

        private static DependencyTable.PackageRule Rule(string package) =>
            DependencyTable.Packages.SingleOrDefault(p => p.Name == package);

        private static IEnumerable<AssemblyDefinition> Definitions(string package) =>
            Directory.GetFiles(Path.Combine(PackagesFolder, PackagePrefix + package), "*.asmdef", SearchOption.AllDirectories)
                .Select(f => JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(f)));

        private static string Short(string assembly) =>
            assembly.StartsWith(AssemblyPrefix, StringComparison.Ordinal) ? assembly.Substring(AssemblyPrefix.Length) : assembly;

        private static bool IsTest(string assembly) => assembly.Split('.').Contains("Tests") || assembly.EndsWith(".PlayTests", StringComparison.Ordinal);

        /// <summary>The name to look up in the table, or null for a reference it does not cover (Unity's, NUnit).</summary>
        private static string Counted(string reference)
        {
            if (reference.StartsWith("GUID:", StringComparison.Ordinal))
            {
                string path = AssetDatabase.GUIDToAssetPath(reference.Substring(5));
                Assert.That(path, Is.Not.Empty, $"{reference} is no assembly of the project");
                reference = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(path)).name;
            }
            if (reference.StartsWith(AssemblyPrefix, StringComparison.Ordinal)) return Short(reference);
            if (reference.EndsWith(".dll", StringComparison.Ordinal)) reference = reference.Substring(0, reference.Length - 4);
            if (reference.StartsWith("R3.", StringComparison.Ordinal)) return "R3";
            return Array.IndexOf(DependencyTable.Libraries, reference) >= 0 ? reference : null;
        }

        private static string[] Counted(IEnumerable<string> references) =>
            references.Select(Counted).Where(r => r != null).Distinct().OrderBy(r => r, StringComparer.Ordinal).ToArray();

        /// <summary>What an assembly may refer to: its row, or for a test assembly what its package's rows allow.</summary>
        private static HashSet<string> Allowed(DependencyTable.PackageRule package, string assembly)
        {
            if (package.Assemblies.TryGetValue(assembly, out DependencyTable.AssemblyRule rule)) return new HashSet<string>(rule.References);
            HashSet<string> allowed = new(package.Tests) { "Testing" };
            foreach ((string name, DependencyTable.AssemblyRule shipped) in package.Assemblies)
            {
                allowed.Add(name);
                allowed.UnionWith(shipped.References);
            }
            allowed.UnionWith(Definitions(package.Name).Select(d => Short(d.name)));
            return allowed;
        }

        private static bool Matches(string name, string patterns) => patterns.Split('|').Any(p =>
            p.EndsWith("*", StringComparison.Ordinal) ? name.StartsWith(p.Substring(0, p.Length - 1), StringComparison.Ordinal) : name == p);

        /// <summary>The reason why a reference may not be, or null.</summary>
        private static string WhyApart(string from, string to)
        {
            if (Array.IndexOf(DependencyTable.Libraries, to) >= 0) return null;
            if (Array.IndexOf(DependencyTable.Leaves, to) >= 0 && Array.IndexOf(DependencyTable.Leaves, from) < 0) return null;
            foreach ((string bridge, string other) in DependencyTable.Bridges)
                if (Matches(from, bridge) && Matches(to, other)) return null;
            foreach ((string rowFrom, string rowTo, string except, string why) in DependencyTable.Apart)
                if (Matches(from, rowFrom) && Matches(to, rowTo) && !Matches(to, except)) return why;
            return null;
        }

        // ------------------------------------------------------------------ the table

        [Test]
        public void TheSectionsStayApart()
        {
            foreach (DependencyTable.PackageRule package in DependencyTable.Packages)
            foreach ((string name, DependencyTable.AssemblyRule rule) in package.Assemblies)
            foreach (string reference in rule.References)
                Assert.That(WhyApart(name, reference), Is.Null, $"{name} may not refer to {reference}");
        }

        [TestCase("Channels.Interaction.Runtime", "Signals.Runtime", false)]
        [TestCase("Channels.Signals.Runtime", "Signals.Runtime", true)]
        [TestCase("Channels.Signals.Runtime", "ProcGeo.Runtime", false)]
        [TestCase("Midi", "Channels.Runtime", false)]
        [TestCase("Midi.Channels", "Channels.Runtime", true)]
        [TestCase("Midi.Channels", "Signals.Runtime", false)]
        [TestCase("Midi.RtMidi", "Sound.Midi", false)]
        [TestCase("ProcGeo.Runtime", "Channels.Runtime", false)]
        [TestCase("ProcGeo.Channels", "Channels.Runtime", true)]
        [TestCase("ProcGeo.Channels", "Channels.Interaction.Runtime", false)]
        [TestCase("Link.Channels", "Channels.Interaction.Runtime", false)]
        [TestCase("Link.Channels", "Sound.Engine", false)]
        [TestCase("Instrument.Layout.Editor", "Sound.Engine", false)]
        [TestCase("Instrument.Layout", "Instrument", false)]
        [TestCase("Instrument", "Sound.Engine", true)]
        [TestCase("Sound.Engine", "Instrument", false)]
        [TestCase("Signals.Runtime", "Testing", false)]
        [TestCase("Instrument.Pitch", "Json", true)]
        [TestCase("Channels.Runtime", "Pitch", true)]
        [TestCase("Json", "Pitch", false)]
        [TestCase("Pitch", "Midi", false)]
        [TestCase("XR.Instrument", "Instrument.Layout", true)]
        [TestCase("XR.Toolkit", "Instrument.Layout", false)]
        [TestCase("XR.Channels", "Channels.XR", true)]
        [TestCase("XR.Channels", "Link.Channels", false)]
        [TestCase("Instrument.Layout", "XR", false)]
        [TestCase("Channels.XR", "XR.Toolkit", false)]
        public void TheCheckRefusesWhatItShould(string from, string to, bool allowed) =>
            Assert.That(WhyApart(from, to), allowed ? Is.Null : Is.Not.Null);

        [Test]
        public void EveryPackageHasARowAndEveryRowAPackage() =>
            Assert.That(DependencyTable.Packages.Select(p => p.Name), Is.EquivalentTo(PackageNames));

        /// <summary>A manifest lists the packages of the assemblies its own refer to: neither fewer nor more.</summary>
        [Test]
        public void ThePackagesOfARowAreThoseItsAssembliesNeed()
        {
            Dictionary<string, string> owner = DependencyTable.Packages.SelectMany(p => p.Assemblies.Keys, (p, a) => (p.Name, a)).ToDictionary(t => t.a, t => t.Name);
            foreach (DependencyTable.PackageRule package in DependencyTable.Packages)
            {
                string[] needed = package.Assemblies.Values.SelectMany(a => a.References).Where(owner.ContainsKey)
                    .Select(r => owner[r]).Where(p => p != package.Name).Distinct().ToArray();
                Assert.That(package.Packages.Where(p => !p.Contains("rtmidi") || p.StartsWith("midi", StringComparison.Ordinal)), Is.EquivalentTo(needed), package.Name);
            }
        }

        // ------------------------------------------------------------------ the project

        [TestCaseSource(nameof(PackageNames))]
        public void TheManifestListsThePackagesOfItsRow(string package)
        {
            string json = File.ReadAllText(Path.Combine(PackagesFolder, PackagePrefix + package, "package.json"));
            Match body = Regex.Match(json, "\"dependencies\"\\s*:\\s*\\{(?<body>[^}]*)\\}");
            Assert.That(Regex.Match(json.Remove(body.Index, body.Length), "\"version\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value, Is.EqualTo(Version), "one version for all");
            List<string> listed = new();
            foreach (Match m in Regex.Matches(body.Groups["body"].Value, "\"(?<name>[^\"]+)\"\\s*:\\s*\"(?<version>[^\"]+)\""))
            {
                string name = m.Groups["name"].Value;
                if (name.StartsWith(PackagePrefix, StringComparison.Ordinal))
                {
                    Assert.That(m.Groups["version"].Value, Is.EqualTo(Version), name);
                    listed.Add(name.Substring(PackagePrefix.Length));
                }
                else
                {
                    Assert.That(name, Does.Not.Contain("cysharp"), "R3 is found when it is there, never asked for");
                    if (name.Contains("rtmidi")) listed.Add(name);
                }
            }
            Assert.That(listed, Is.EquivalentTo(Rule(package).Packages));
        }

        [TestCaseSource(nameof(PackageNames))]
        public void TheAssemblyDefinitionsReferToWhatTheirRowsSay(string package)
        {
            DependencyTable.PackageRule rule = Rule(package);
            AssemblyDefinition[] definitions = Definitions(package).ToArray();
            Assert.That(definitions.Select(d => Short(d.name)).Where(n => !IsTest(n)), Is.EquivalentTo(rule.Assemblies.Keys), "the assemblies that are not tests");
            foreach (AssemblyDefinition definition in definitions)
            {
                string name = Short(definition.name);
                string[] references = Counted(definition.references.Concat(definition.precompiledReferences));
                HashSet<string> allowed = Allowed(rule, name);
                if (!rule.Assemblies.TryGetValue(name, out DependencyTable.AssemblyRule row))
                {
                    Assert.That(references, Is.SubsetOf(allowed), $"{name}, a test assembly");
                    continue;
                }
                Assert.That(references, Is.EquivalentTo(allowed), name);
                Assert.That(definition.noEngineReferences, Is.EqualTo(row.NoEngine), $"{name}: no engine references");
                Assert.That(definition.includePlatforms, Is.EqualTo(row.EditorOnly ? new[] { "Editor" } : Array.Empty<string>()), $"{name}: platforms");
            }
        }

        /// <summary>A layout's or a pitch's tests know no more than what they test.</summary>
        [Test]
        public void TheTestsOfLayoutsAndPitchStayApartToo()
        {
            foreach (AssemblyDefinition definition in Definitions("instrument").Where(d => Short(d.name).StartsWith("Instrument.Layout", StringComparison.Ordinal) || Short(d.name).StartsWith("Instrument.Pitch", StringComparison.Ordinal)))
            foreach (string reference in Counted(definition.references))
            {
                Assert.That(reference, Is.Not.EqualTo("Instrument").And.Not.EqualTo("Instrument.Measure"), definition.name);
                Assert.That(Matches(reference, "Sound*|Link*|Midi*"), Is.False, $"{definition.name}: {reference}");
            }
        }

        [Test]
        public void TheCompiledAssembliesReferToNoMore()
        {
            Dictionary<string, System.Reflection.Assembly> loaded = new();
            foreach (System.Reflection.Assembly assembly in UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies())
                loaded[assembly.GetName().Name] = assembly;
            int seen = 0;
            foreach (DependencyTable.PackageRule package in DependencyTable.Packages)
            foreach (string name in Definitions(package.Name).Select(d => d.name))
            {
                // An assembly with a constraint that does not hold (no R3, no XR Hands) is not compiled.
                if (!loaded.TryGetValue(name, out System.Reflection.Assembly assembly)) continue;
                seen++;
                string[] compiled = assembly.GetReferencedAssemblies().Select(r => r.Name).ToArray();
                Assert.That(Counted(compiled), Is.SubsetOf(Allowed(package, Short(name))), name);
                if (package.Assemblies.TryGetValue(Short(name), out DependencyTable.AssemblyRule row) && row.NoEngine)
                    Assert.That(compiled.Where(r => r.StartsWith("Unity", StringComparison.Ordinal)), Is.Empty, name);
            }
            Assert.That(seen, Is.GreaterThan(80), "the assemblies of the packages are loaded");
        }

        [Test]
        public void TheAdapterIsCompiledAgainstR3SoTheCheckCanSeeAReference()
        {
            System.Reflection.Assembly adapter = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies().SingleOrDefault(a => a.GetName().Name == "Sonosthesia.Channels.R3");
            Assume.That(adapter, Is.Not.Null, "R3 is not in the project");
            Assert.That(Counted(adapter.GetReferencedAssemblies().Select(r => r.Name)), Does.Contain("R3"));
        }
    }
}
