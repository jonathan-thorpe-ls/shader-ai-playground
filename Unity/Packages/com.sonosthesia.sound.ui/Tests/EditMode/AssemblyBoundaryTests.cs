// SPDX-License-Identifier: MIT

using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>The control assembly knows neither the engine nor the Unity host (phase 2 plan §3, rule 2).</summary>
    public class AssemblyBoundaryTests
    {
        [Test]
        public void ControlAssemblyReferencesNeitherEngineNorHost()
        {
            string[] Forbidden = { "Sonosthesia.Sound.Engine", "Sonosthesia.Sound.Unity" };
            Assembly controls = typeof(Knob).Assembly;
            string[] compiled = controls.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            foreach (string name in Forbidden)
                Assert.That(compiled, Has.None.EqualTo(name), $"{controls.GetName().Name} is compiled against {name}");

            string asmdef = File.ReadAllText(Path.GetFullPath(
                "Packages/com.sonosthesia.sound.ui/Runtime/Controls/Sonosthesia.Sound.UI.asmdef"));
            foreach (string name in Forbidden)
                Assert.That(asmdef, Does.Not.Contain($"\"{name}\""), $"the asmdef names {name}");
        }
    }
}
