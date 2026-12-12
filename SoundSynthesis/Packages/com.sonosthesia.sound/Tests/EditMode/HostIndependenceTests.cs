// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The DSP and engine layers must not use Unity's audio types (plan §2, rule 6).
    /// </summary>
    public class HostIndependenceTests
    {
        [Test]
        public void LayersDoNotReferenceAudioModule()
        {
            Type[] layers =
            {
                typeof(Sonosthesia.Sound.Dsp.Phasor),
                typeof(Sonosthesia.Sound.Engine.SubtractiveSynth),
            };
            foreach (Type type in layers)
            {
                Assembly assembly = type.Assembly;
                string[] names = assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
                Assert.That(names, Has.None.EqualTo("UnityEngine.AudioModule"),
                    $"{assembly.GetName().Name} references UnityEngine.AudioModule");
                Assert.That(names, Has.None.EqualTo("UnityEngine"),
                    $"{assembly.GetName().Name} references the UnityEngine facade, which forwards to the audio module");
            }
        }
    }
}
