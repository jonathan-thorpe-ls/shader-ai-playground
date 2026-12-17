using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Midi.Tests
{
    /// <summary>
    /// The dependencies of the MIDI packages (Design §2, plan rule 3): the core refers to nothing
    /// and its first assembly to no Unity type; the bridge to the core and the channels core
    /// only; the ports package to the core and RtMidi only. Tests may add the test runner and,
    /// for the bridge, the channels' test helpers.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class MidiDependencyTests
    {
        public const string Core = "com.sonosthesia.midi";
        public const string Bridge = "com.sonosthesia.midi.channels";
        public const string Ports = "com.sonosthesia.midi.rtmidi";

        [Serializable]
        private class AssemblyDefinition
        {
            public string name;
            public string[] references;
            public bool noEngineReferences;
        }

        private static string PackagesFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages"));

        /// <summary>The packages a MIDI package may list.</summary>
        public static readonly Dictionary<string, string[]> AllowedPackages = new()
        {
            { Core, Array.Empty<string>() },
            { Bridge, new[] { Core, "com.sonosthesia.channels" } },
            { Ports, new[] { Core, "jp.keijiro.rtmidi" } },
        };

        /// <summary>True when an assembly of the package may refer to the assembly named.</summary>
        public static bool IsAllowed(string package, string assembly)
        {
            if (assembly.StartsWith("Sonosthesia.Midi", StringComparison.Ordinal)) return true;
            if (assembly.StartsWith("UnityEngine.TestRunner", StringComparison.Ordinal) ||
                assembly.StartsWith("UnityEditor.TestRunner", StringComparison.Ordinal)) return true;
            if (assembly.StartsWith("Unity.", StringComparison.Ordinal) || assembly.StartsWith("UnityEngine", StringComparison.Ordinal) ||
                assembly.StartsWith("UnityEditor", StringComparison.Ordinal)) return true;
            if (package == Bridge && (assembly == "Sonosthesia.Channels.Runtime" || assembly == "Sonosthesia.Channels.Tests.Runtime")) return true;
            if (package == Ports && assembly == "RtMidi.Runtime") return true;
            return false;
        }

        private static IEnumerable<string> PackageFolders() =>
            AllowedPackages.Keys.Select(p => Path.Combine(PackagesFolder, p)).Where(Directory.Exists);

        private static string Resolve(string reference)
        {
            if (!reference.StartsWith("GUID:", StringComparison.Ordinal)) return reference;
            string path = AssetDatabase.GUIDToAssetPath(reference.Substring(5));
            return string.IsNullOrEmpty(path) || !File.Exists(path)
                ? reference
                : JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(path)).name ?? reference;
        }

        [Test]
        public void TheCheckRefusesAForbiddenReference()
        {
            Assert.That(IsAllowed(Core, "Sonosthesia.Channels.Runtime"), Is.False);
            Assert.That(IsAllowed(Bridge, "Sonosthesia.Channels.Runtime"), Is.True);
            Assert.That(IsAllowed(Bridge, "Sonosthesia.Signals.Runtime"), Is.False);
            Assert.That(IsAllowed(Bridge, "RtMidi.Runtime"), Is.False);
            Assert.That(IsAllowed(Ports, "RtMidi.Runtime"), Is.True);
            Assert.That(IsAllowed(Ports, "Sonosthesia.Sound.Midi"), Is.False);
        }

        [Test]
        public void EachMidiPackageListsOnlyWhatItMay()
        {
            foreach (string folder in PackageFolders())
            {
                string package = Path.GetFileName(folder);
                string json = File.ReadAllText(Path.Combine(folder, "package.json"));
                Match body = Regex.Match(json, "\"dependencies\"\\s*:\\s*\\{(?<body>[^}]*)\\}");
                string[] listed = body.Success
                    ? Regex.Matches(body.Groups["body"].Value, "\"(?<name>[^\"]+)\"\\s*:").Select(m => m.Groups["name"].Value).ToArray()
                    : Array.Empty<string>();
                Assert.That(listed, Is.SubsetOf(AllowedPackages[package]), $"{package} lists {string.Join(", ", listed)}.");
            }
        }

        [Test]
        public void EachMidiAssemblyDefinitionRefersOnlyToWhatItMay()
        {
            int files = 0;
            foreach (string folder in PackageFolders())
            {
                string package = Path.GetFileName(folder);
                foreach (string file in Directory.GetFiles(folder, "*.asmdef", SearchOption.AllDirectories))
                {
                    AssemblyDefinition definition = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(file));
                    string[] forbidden = (definition.references ?? Array.Empty<string>()).Select(Resolve)
                        .Where(r => !IsAllowed(package, r)).ToArray();
                    Assert.That(forbidden, Is.Empty, $"{file} refers to {string.Join(", ", forbidden)}.");
                    files++;
                }
            }
            Assert.That(files, Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void TheCoreAssemblyRefersToNothingAndToNoUnityType()
        {
            string file = Path.Combine(PackagesFolder, Core, "Runtime", "Core", "Sonosthesia.Midi.asmdef");
            AssemblyDefinition definition = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(file));
            Assert.That(definition.references, Is.Empty);
            Assert.That(definition.noEngineReferences, Is.True);

            System.Reflection.Assembly core = typeof(MidiMessage).Assembly;
            string[] referenced = core.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Assert.That(referenced.Where(r => r.StartsWith("Unity", StringComparison.Ordinal) || r.StartsWith("Sonosthesia", StringComparison.Ordinal)),
                Is.Empty, $"Sonosthesia.Midi was compiled against {string.Join(", ", referenced)}.");
        }

        [Test]
        public void NoCompiledMidiAssemblyReferencesAnotherSection()
        {
            // The assemblies of the three packages only: the scenes' assemblies under Assets
            // (Sonosthesia.Midi.Demos and their tests) use Control Channels by design.
            HashSet<string> packaged = new(UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.Editor)
                .Where(a => a.sourceFiles.Length > 0 && a.sourceFiles[0].Replace('\\', '/').StartsWith("Packages/com.sonosthesia.midi", StringComparison.Ordinal))
                .Select(a => a.name));
            Assert.That(packaged, Does.Contain("Sonosthesia.Midi.Channels").And.Contain("Sonosthesia.Midi.RtMidi"));
            System.Reflection.Assembly[] midi = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies()
                .Where(a => packaged.Contains(a.GetName().Name))
                .ToArray();
            Assert.That(midi.Select(a => a.GetName().Name), Does.Contain("Sonosthesia.Midi"));
            foreach (System.Reflection.Assembly assembly in midi)
            {
                string name = assembly.GetName().Name;
                string package = name.StartsWith("Sonosthesia.Midi.Channels", StringComparison.Ordinal) ? Bridge
                    : name.StartsWith("Sonosthesia.Midi.RtMidi", StringComparison.Ordinal) ? Ports
                    : Core;
                string[] forbidden = assembly.GetReferencedAssemblies().Select(r => r.Name)
                    .Where(r => r.StartsWith("Sonosthesia.", StringComparison.Ordinal) || r == "RtMidi.Runtime")
                    .Where(r => !IsAllowed(package, r))
                    .ToArray();
                Assert.That(forbidden, Is.Empty, $"{name} references {string.Join(", ", forbidden)}.");
            }
        }
    }
}
