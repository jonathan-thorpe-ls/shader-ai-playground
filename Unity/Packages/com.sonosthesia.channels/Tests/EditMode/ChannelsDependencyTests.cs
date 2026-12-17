using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// Channels and Control Signals are separate (owner, 2026-12-16; Design §3, invariant 1): no
    /// assembly of a <c>com.sonosthesia.channels*</c> package refers to a Sonosthesia assembly
    /// that is not a channels assembly, and no such package lists another Sonosthesia package.
    /// One exception, for Phase 2: the bridge, <c>com.sonosthesia.channels.signals</c>, may refer
    /// to the <c>Sonosthesia.Signals</c> assemblies. After <c>ProcGeoDependencyTests</c>.
    /// Since Phase 3, also: only <c>com.sonosthesia.channels.r3</c> refers to R3.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ChannelsDependencyTests
    {
        public const string BridgePackage = "com.sonosthesia.channels.signals";
        private const string ChannelsAssemblyPrefix = "Sonosthesia.Channels";
        private const string SignalsAssemblyPrefix = "Sonosthesia.Signals";
        private const string ChannelsPackagePrefix = "com.sonosthesia.channels";

        [Serializable]
        private class AssemblyDefinition
        {
            public string name;
            public string[] references;
        }

        private static string PackagesFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages"));

        private static string[] ChannelsPackageFolders() =>
            Directory.GetDirectories(PackagesFolder, ChannelsPackagePrefix + "*", SearchOption.TopDirectoryOnly);

        /// <summary>The references of an assembly definition that the rule forbids for a package.</summary>
        public static List<string> ForbiddenReferences(string packageName, string assemblyDefinitionJson)
        {
            AssemblyDefinition definition = JsonUtility.FromJson<AssemblyDefinition>(assemblyDefinitionJson);
            List<string> forbidden = new();
            foreach (string reference in definition.references ?? Array.Empty<string>())
            {
                string name = ResolveReference(reference);
                if (!IsForbidden(packageName, name))
                    continue;
                forbidden.Add(name);
            }
            return forbidden;
        }

        /// <summary>The Sonosthesia dependencies a package manifest lists that the rule forbids.</summary>
        public static List<string> ForbiddenPackages(string packageName, string packageJson)
        {
            List<string> forbidden = new();
            Match dependencies = Regex.Match(packageJson, "\"dependencies\"\\s*:\\s*\\{(?<body>[^}]*)\\}");
            if (!dependencies.Success)
                return forbidden;
            foreach (Match dependency in Regex.Matches(dependencies.Groups["body"].Value, "\"(?<name>[^\"]+)\"\\s*:"))
            {
                string name = dependency.Groups["name"].Value;
                if (!name.StartsWith("com.sonosthesia.", StringComparison.Ordinal)) continue;
                if (name.StartsWith(ChannelsPackagePrefix, StringComparison.Ordinal)) continue;
                if (packageName == BridgePackage && name.StartsWith("com.sonosthesia.signals", StringComparison.Ordinal)) continue;
                forbidden.Add(name);
            }
            return forbidden;
        }

        private static bool IsForbidden(string packageName, string assemblyName)
        {
            if (!assemblyName.StartsWith("Sonosthesia.", StringComparison.Ordinal)) return false;
            if (assemblyName.StartsWith(ChannelsAssemblyPrefix, StringComparison.Ordinal)) return false;
            if (packageName == BridgePackage && assemblyName.StartsWith(SignalsAssemblyPrefix, StringComparison.Ordinal)) return false;
            return true;
        }

        private static string ResolveReference(string reference)
        {
            if (!reference.StartsWith("GUID:", StringComparison.Ordinal))
                return reference;
            string path = AssetDatabase.GUIDToAssetPath(reference.Substring(5));
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return reference;
            return JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(path)).name ?? reference;
        }

        [Test]
        public void TheCheckFailsOnAForbiddenReference()
        {
            const string toSignals = "{\"name\":\"Sonosthesia.Channels.Bad\",\"references\":[\"Sonosthesia.Channels.Runtime\",\"Sonosthesia.Signals.Runtime\"]}";
            const string toProcGeo = "{\"name\":\"Sonosthesia.Channels.Signals.Bad\",\"references\":[\"Sonosthesia.ProcGeo.Runtime\",\"Unity.InputSystem\"]}";
            Assert.That(ForbiddenReferences("com.sonosthesia.channels", toSignals), Is.EqualTo(new[] { "Sonosthesia.Signals.Runtime" }));
            Assert.That(ForbiddenReferences("com.sonosthesia.channels.interaction", toSignals), Is.Not.Empty);
            Assert.That(ForbiddenReferences(BridgePackage, toSignals), Is.Empty, "The bridge may refer to Control Signals.");
            Assert.That(ForbiddenReferences(BridgePackage, toProcGeo), Is.EqualTo(new[] { "Sonosthesia.ProcGeo.Runtime" }));

            const string manifest = "{\"name\":\"x\",\"dependencies\":{\"com.sonosthesia.channels\":\"2.0.0\",\"com.sonosthesia.signals\":\"2.0.0\",\"com.unity.inputsystem\":\"6.7.0\"}}";
            Assert.That(ForbiddenPackages("com.sonosthesia.channels.interaction", manifest), Is.EqualTo(new[] { "com.sonosthesia.signals" }));
            Assert.That(ForbiddenPackages(BridgePackage, manifest), Is.Empty);
        }

        [Test]
        public void NoChannelsAssemblyDefinitionRefersToAnotherSonosthesiaAssembly()
        {
            string[] packages = ChannelsPackageFolders();
            Assert.That(packages, Is.Not.Empty, $"No {ChannelsPackagePrefix}* package under {PackagesFolder}.");
            int checkedFiles = 0;
            foreach (string package in packages)
            {
                string packageName = Path.GetFileName(package);
                foreach (string file in Directory.GetFiles(package, "*.asmdef", SearchOption.AllDirectories))
                {
                    List<string> forbidden = ForbiddenReferences(packageName, File.ReadAllText(file));
                    Assert.That(forbidden, Is.Empty, $"{file} refers to {string.Join(", ", forbidden)}.");
                    checkedFiles++;
                }
            }
            Assert.That(checkedFiles, Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void NoChannelsPackageListsAnotherSonosthesiaPackage()
        {
            foreach (string package in ChannelsPackageFolders())
            {
                string packageName = Path.GetFileName(package);
                List<string> forbidden = ForbiddenPackages(packageName, File.ReadAllText(Path.Combine(package, "package.json")));
                Assert.That(forbidden, Is.Empty, $"{packageName} lists {string.Join(", ", forbidden)}.");
            }
        }

        [Test]
        public void NoCompiledChannelsAssemblyReferencesAnotherSonosthesiaAssembly()
        {
            UnityEditor.Compilation.Assembly[] channels = UnityEditor.Compilation.CompilationPipeline
                .GetAssemblies(UnityEditor.Compilation.AssembliesType.Editor)
                .Where(a => a.name.StartsWith(ChannelsAssemblyPrefix, StringComparison.Ordinal))
                .ToArray();
            Assert.That(channels.Select(a => a.name), Does.Contain("Sonosthesia.Channels.Runtime"));
            foreach (UnityEditor.Compilation.Assembly assembly in channels)
            {
                string package = assembly.name.StartsWith("Sonosthesia.Channels.Signals", StringComparison.Ordinal) ? BridgePackage : ChannelsPackagePrefix;
                string[] forbidden = assembly.assemblyReferences
                    .Select(reference => reference.name)
                    .Where(reference => IsForbidden(package, reference))
                    .ToArray();
                Assert.That(forbidden, Is.Empty, $"{assembly.name} references {string.Join(", ", forbidden)}.");
            }
        }

        // R3 stays at the edge (Phase 3 rule 6, D2): only com.sonosthesia.channels.r3 refers to it.
        // R3's DLLs are auto-referenced (NuGetForUnity imports them so, and R3.Unity.Editor relies
        // on it), so every assembly that does not override references is offered them. The rule is
        // therefore checked on what the definitions name and on what the compiler emitted.

        public const string R3Package = "com.sonosthesia.channels.r3";
        private const string R3AssemblyPrefix = "Sonosthesia.Channels.R3";

        private static bool IsR3(string assemblyOrFile)
        {
            string name = Path.GetFileNameWithoutExtension(assemblyOrFile);
            return name == "R3" || name.StartsWith("R3.", StringComparison.Ordinal);
        }

        [Serializable]
        private class PrecompiledDefinition
        {
            public string[] references;
            public string[] precompiledReferences;
        }

        /// <summary>The references to R3 an assembly definition holds that the rule forbids for a package.</summary>
        public static List<string> ForbiddenR3References(string packageName, string assemblyDefinitionJson)
        {
            List<string> forbidden = new();
            if (packageName == R3Package)
                return forbidden;
            PrecompiledDefinition definition = JsonUtility.FromJson<PrecompiledDefinition>(assemblyDefinitionJson);
            foreach (string reference in definition.references ?? Array.Empty<string>())
            {
                string name = ResolveReference(reference);
                if (IsR3(name)) forbidden.Add(name);
            }
            foreach (string file in definition.precompiledReferences ?? Array.Empty<string>())
                if (IsR3(file)) forbidden.Add(file);
            return forbidden;
        }

        [Test]
        public void TheR3CheckFailsOnAReferenceOutsideTheAdapter()
        {
            const string definition = "{\"name\":\"Sonosthesia.Channels.Bad\",\"references\":[\"Sonosthesia.Channels.Runtime\",\"R3.Unity\"],\"precompiledReferences\":[\"R3.dll\",\"nunit.framework.dll\"]}";
            Assert.That(ForbiddenR3References("com.sonosthesia.channels.interaction", definition), Is.EqualTo(new[] { "R3.Unity", "R3.dll" }));
            Assert.That(ForbiddenR3References(R3Package, definition), Is.Empty, "The adapter may refer to R3.");
            Assert.That(IsR3("R3"), Is.True);
            Assert.That(IsR3("R3Something"), Is.False);
        }

        [Test]
        public void OnlyTheAdapterDefinitionsReferToR3()
        {
            int adapterFiles = 0;
            foreach (string package in ChannelsPackageFolders())
            {
                string packageName = Path.GetFileName(package);
                foreach (string file in Directory.GetFiles(package, "*.asmdef", SearchOption.AllDirectories))
                {
                    List<string> forbidden = ForbiddenR3References(packageName, File.ReadAllText(file));
                    Assert.That(forbidden, Is.Empty, $"{file} refers to {string.Join(", ", forbidden)}.");
                    if (packageName == R3Package) adapterFiles++;
                }
                if (packageName != R3Package)
                    Assert.That(File.ReadAllText(Path.Combine(package, "package.json")), Does.Not.Contain("com.cysharp.r3"),
                        $"{packageName} lists R3.");
            }
            Assume.That(adapterFiles, Is.GreaterThan(0), $"{R3Package} is not in the project.");
        }

        [Test]
        public void OnlyTheAdapterAssembliesWereCompiledAgainstR3()
        {
            System.Reflection.Assembly[] channels = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name.StartsWith(ChannelsAssemblyPrefix, StringComparison.Ordinal))
                .ToArray();
            Assert.That(channels.Select(a => a.GetName().Name), Does.Contain("Sonosthesia.Channels.Runtime"));
            foreach (System.Reflection.Assembly assembly in channels)
            {
                string name = assembly.GetName().Name;
                string[] r3 = assembly.GetReferencedAssemblies().Select(r => r.Name).Where(IsR3).ToArray();
                if (name == R3AssemblyPrefix)
                    Assert.That(r3, Does.Contain("R3"), "The adapter is compiled against R3: the check can see a reference.");
                else if (!name.StartsWith(R3AssemblyPrefix, StringComparison.Ordinal))
                    Assert.That(r3, Is.Empty, $"{name} was compiled against {string.Join(", ", r3)}.");
            }
        }
    }
}
