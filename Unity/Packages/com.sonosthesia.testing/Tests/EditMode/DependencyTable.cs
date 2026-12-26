using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Testing.Tests
{
    /// <summary>
    /// What every package and assembly of this repository may refer to: the whole dependency
    /// graph, in one place. <see cref="DependencyTests"/> checks it against the assembly
    /// definitions, the package manifests and the compiled assemblies.
    /// <para>
    /// A row of a shipped assembly is exact: it names every reference the assembly has to an
    /// assembly of this repository or to a library in <see cref="Libraries"/>. A new reference is
    /// therefore a change to this file, and <see cref="Apart"/> says which of them are not
    /// allowed at all, and why. Names are without their prefix (<c>Sonosthesia.</c>,
    /// <c>com.sonosthesia.</c>).
    /// </para>
    /// <para>
    /// A test assembly has no row. It may refer to its own package, to whatever its package's
    /// assemblies may, to <c>Sonosthesia.Testing</c>, and to the package's <c>tests</c> names.
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    internal static class DependencyTable
    {
        internal sealed class PackageRule
        {
            public string Name;
            public string[] Packages;
            public string[] Tests;
            public readonly Dictionary<string, AssemblyRule> Assemblies = new();
        }

        internal sealed class AssemblyRule
        {
            public string[] References;
            /// <summary>Declared with no engine references, and compiled against no Unity assembly.</summary>
            public bool NoEngine;
            public bool EditorOnly;
        }

        /// <summary>The libraries a reference to which is counted as one to a package here.</summary>
        internal static readonly string[] Libraries = { "R3", "RtMidi.Runtime", "Newtonsoft.Json" };

        /// <summary>
        /// The assemblies under every section: they refer to nothing, and any assembly may refer to
        /// them, those with no engine references too (owner, 2026-12-23; CodeHealth.md X5, X6).
        /// </summary>
        internal static readonly string[] Leaves = { "Json", "Pitch" };

        /// <summary>
        /// The sections that stay apart. The <see cref="Leaves"/> belong to none. No assembly or package whose name matches
        /// <c>from</c> refers to one that matches <c>to</c>, itself excepted.
        /// </summary>
        internal static readonly (string from, string to, string except, string why)[] Apart =
        {
            ("Channels*", "*", "Channels*", "Control Channels is a library of its own (owner, 2026-12-16; Control Channels Design §3)."),
            ("Signals*", "*", "Signals*|Xas*", "Control Signals knows only the analyses it plays (Control Signals invariant 7)."),
            ("Xas*", "*", "Xas*", "The reader is plain C# with no user in mind."),
            ("ProcGeo*", "*", "ProcGeo*", "Procgeo depends on no other section (owner, 2026-12-15; Reactive Geometry Phase 7 and 9)."),
            ("Midi*", "*", "Midi*", "The MIDI core is under Link and the bridges."),
            ("Sound*", "*", "Sound*", "The sound engine knows no other section; its MIDI input is a bridge to the MIDI section (owner, 2026-12-23)."),
            ("*", "Sound.Graph*", "Sound.Graph*", "The fixed instruments, their panels and every other section know nothing of sound graphs, which can be taken away (owner, 2026-12-25; Sound Phase 9 §5.1)."),
            ("Link*", "*", "Link*|Midi|Midi.Unity|Channels.Runtime", "Link's client is on the MIDI core; its bridge and its graphs on the channels core, never on contacts or sound."),
            ("Instrument.Pitch", "*", "", "Pitch theory refers to no section (owner, 2026-12-19)."),
            ("Instrument.Layout*", "*", "Instrument.Layout*|Instrument.Pitch|Channels*", "A layout knows no sound, no Link and no MIDI, nor the gestures (owner, 2026-12-19)."),
            ("*", "Instrument*", "Instrument*", "Nothing is built on Virtual Instrument."),
            ("*", "XR*", "XR*", "Nothing is built on XR Interaction (its Phase 1, Design §4)."),
            ("XR*", "*", "XR*|Channels.XR|Channels.Interaction.Runtime|Channels.Runtime", "A rig knows the channels a hand touches; what knows an instrument is in a package of its own."),
            ("*", "Testing", "", "Only tests refer to the test support."),
            ("Json", "*", "", "A leaf refers to nothing."),
            ("Pitch", "*", "", "A leaf refers to nothing."),
        };

        /// <summary>The bridges: the assemblies that meet two sections on purpose.</summary>
        internal static readonly (string bridge, string other)[] Bridges =
        {
            ("Channels.Signals*", "Signals*"),
            ("Sound.Midi*", "Midi*"),
            ("Sound.Channels*", "Channels.Runtime"),
            ("Midi.Channels*", "Channels.Runtime"),
            ("ProcGeo.Channels*", "Channels.Runtime"),
            ("ProcGeo.Signals*", "Signals.Runtime"),
            ("XR.Instrument*", "Instrument*"),
        };

        internal static readonly PackageRule[] Packages =
        {
            Package("testing", Uses())
                .Runtime("Testing"),

            // Under every section
            Package("json", Uses())
                .Runtime("Json").WithoutEngine(),
            Package("pitch", Uses())
                .Runtime("Pitch").WithoutEngine(),

            // Control Channels
            Package("channels", Uses())
                .Runtime("Channels.Runtime")
                .Editor("Channels.Editor", "Channels.Runtime"),
            Package("channels.interaction", Uses("channels"), "Channels.Tests.EditMode")
                .Runtime("Channels.Interaction.Runtime", "Channels.Runtime")
                .Runtime("Channels.Interaction.Pointer", "Channels.Runtime", "Channels.Interaction.Runtime")
                .Editor("Channels.Interaction.Editor", "Channels.Runtime", "Channels.Interaction.Runtime"),
            Package("channels.r3", Uses("channels"), "Channels.Tests.EditMode")
                .Runtime("Channels.R3", "Channels.Runtime", "R3"),
            Package("channels.xr", Uses("channels", "channels.interaction"))
                .Runtime("Channels.XR", "Channels.Runtime", "Channels.Interaction.Runtime")
                .Runtime("Channels.XR.Hands", "Channels.XR"),
            Package("channels.signals", Uses("channels", "signals"))
                .Runtime("Channels.Signals.Runtime", "Channels.Runtime", "Signals.Runtime")
                .Editor("Channels.Signals.Editor", "Channels.Runtime", "Channels.Signals.Runtime", "Signals.Runtime", "Signals.Editor"),

            // Control Signals and the analyses
            Package("xas", Uses("json"))
                .Runtime("Xas.Runtime", "Json"),
            Package("signals", Uses("pitch"))
                .Runtime("Signals.Runtime")
                .Runtime("Signals.Slots.Runtime", "Signals.Runtime", "Pitch")
                .Editor("Signals.Editor", "Signals.Runtime"),
            Package("signals.timeline", Uses("signals"))
                .Runtime("Signals.Timeline.Runtime", "Signals.Runtime")
                .Editor("Signals.Timeline.Editor", "Signals.Runtime", "Signals.Timeline.Runtime"),
            Package("signals.xas", Uses("signals", "xas"))
                .Runtime("Signals.Xas.Runtime", "Signals.Runtime", "Xas.Runtime")
                .Runtime("Signals.Xas.Text.Runtime", "Signals.Runtime", "Signals.Xas.Runtime", "Xas.Runtime")
                .Editor("Signals.Xas.Editor", "Signals.Runtime", "Signals.Editor", "Signals.Xas.Runtime", "Signals.Xas.Text.Runtime", "Xas.Runtime"),

            // Reactive Geometry and the model importer
            Package("procgeo", Uses())
                .Runtime("ProcGeo.Runtime")
                .Runtime("ProcGeo.Generators", "ProcGeo.Runtime")
                .Runtime("ProcGeo.Runtime.URP", "ProcGeo.Runtime")
                .Editor("ProcGeo.Editor", "ProcGeo.Runtime", "ProcGeo.Runtime.URP")
                .Editor("ProcGeo.Generators.Editor", "ProcGeo.Runtime", "ProcGeo.Generators", "ProcGeo.Editor"),
            Package("procgeo.signals", Uses("procgeo", "signals"), "ProcGeo.Generators", "ProcGeo.Runtime.URP")
                .Runtime("ProcGeo.Signals", "ProcGeo.Runtime", "Signals.Runtime")
                .Editor("ProcGeo.Signals.Editor", "ProcGeo.Runtime", "ProcGeo.Signals", "Signals.Runtime"),
            Package("procgeo.channels", Uses("procgeo", "channels", "pitch"), "ProcGeo.Generators")
                .Runtime("ProcGeo.Channels", "ProcGeo.Runtime", "ProcGeo.Runtime.URP", "Channels.Runtime")
                .Editor("ProcGeo.Channels.Editor", "ProcGeo.Runtime", "ProcGeo.Runtime.URP", "ProcGeo.Channels", "Channels.Runtime", "Pitch"),
            Package("modelimporter", Uses("procgeo"), "ProcGeo.Generators")
                .Runtime("ModelImporter.Runtime", "ProcGeo.Runtime")
                .Editor("ModelImporter.Format", "Newtonsoft.Json").WithoutEngine()
                .Editor("ModelImporter.Editor", "ModelImporter.Format", "ModelImporter.Runtime", "ProcGeo.Runtime", "ProcGeo.Runtime.URP"),

            // MIDI
            Package("midi", Uses())
                .Runtime("Midi").WithoutEngine()
                .Runtime("Midi.Unity", "Midi"),
            Package("midi.channels", Uses("midi", "channels"), "Midi.Tests.EditMode", "Channels.Tests.Runtime")
                .Runtime("Midi.Channels", "Midi", "Midi.Unity", "Channels.Runtime")
                .Editor("Midi.Channels.Editor", "Midi.Channels"),
            Package("midi.rtmidi", Uses("midi", "jp.keijiro.rtmidi"))
                .Runtime("Midi.RtMidi", "Midi", "Midi.Unity", "RtMidi.Runtime"),

            // Link
            Package("link", Uses("midi", "pitch"), "Json")
                .Runtime("Link", "Midi", "Pitch").WithoutEngine()
                .Runtime("Link.Unity", "Link", "Midi", "Midi.Unity")
                .Runtime("Link.UI", "Link", "Link.Unity"),
            Package("link.graph", Uses("channels", "json"))
                .Runtime("Link.Graph", "Json").WithoutEngine()
                .Runtime("Link.Graph.Channels", "Link.Graph", "Json", "Channels.Runtime")
                .Editor("Link.Graph.Editor", "Link.Graph", "Link.Graph.Channels", "Json", "Channels.Runtime"),
            Package("link.channels", Uses("link", "link.graph", "midi", "channels", "json"), "Link.Tests.EditMode", "Link.Tests.Runtime")
                .Runtime("Link.Channels", "Link", "Link.Unity", "Link.Graph", "Midi", "Channels.Runtime")
                .Editor("Link.Channels.Editor", "Link", "Link.Unity", "Link.Channels", "Link.Graph", "Link.Graph.Channels", "Link.Graph.Editor", "Json", "Midi", "Channels.Runtime"),

            // Sound
            Package("sound", Uses())
                .Runtime("Sound.Dsp")
                .Runtime("Sound.Engine", "Sound.Dsp")
                .Runtime("Sound.Unity", "Sound.Dsp", "Sound.Engine")
                .Runtime("Sound.Measure", "Sound.Dsp", "Sound.Engine", "Sound.Unity")
                .Editor("Sound.Editor", "Sound.Dsp", "Sound.Engine", "Sound.Unity"),
            Package("sound.channels", Uses("sound", "channels"), "Channels.Tests.EditMode")
                .Runtime("Sound.Channels", "Channels.Runtime", "Sound.Engine", "Sound.Unity")
                .Editor("Sound.Channels.Editor", "Sound.Channels", "Channels.Runtime", "Sound.Engine", "Sound.Unity"),
            Package("sound.ui", Uses("sound", "pitch"), "Sound.Editor")
                .Runtime("Sound.UI", "Pitch")
                .Runtime("Sound.UI.Synth", "Sound.UI", "Sound.Dsp", "Sound.Engine", "Sound.Unity", "Sound.Measure")
                .Editor("Sound.UI.Editor", "Sound.UI", "Sound.UI.Synth", "Sound.Engine", "Sound.Unity"),
            Package("sound.graph", Uses("sound", "sound.ui"), "Sound.Tests", "Sound.PlayTests", "Sound.UI.Tests")
                .Runtime("Sound.Graph", "Sound.Dsp", "Sound.Engine")
                .Runtime("Sound.Graph.Unity", "Sound.Dsp", "Sound.Engine", "Sound.Unity", "Sound.Graph")
                .Runtime("Sound.Graph.UI", "Sound.Engine", "Sound.Unity", "Sound.UI", "Sound.UI.Synth", "Sound.Graph", "Sound.Graph.Unity")
                .Editor("Sound.Graph.Editor", "Sound.Engine", "Sound.Unity", "Sound.Editor", "Sound.UI", "Sound.UI.Synth", "Sound.Graph", "Sound.Graph.Unity", "Sound.Graph.UI"),
            Package("sound.midi", Uses("sound", "midi", "midi.rtmidi"), "Sound.PlayTests", "Sound.Tests")
                .Runtime("Sound.Midi", "Sound.Engine", "Sound.Unity", "Midi", "Midi.Unity", "Midi.RtMidi"),

            // Virtual Instrument
            Package("instrument", Uses("channels", "channels.interaction", "sound", "sound.channels", "json", "pitch"), "Channels.Tests.EditMode")
                .Runtime("Instrument.Pitch", "Json", "Pitch").WithoutEngine()
                .Runtime("Instrument.Layout", "Instrument.Pitch", "Channels.Runtime", "Channels.Interaction.Runtime")
                .Runtime("Instrument.Layout.Splines", "Instrument.Layout")
                .Runtime("Instrument", "Channels.Runtime", "Channels.Interaction.Runtime", "Sound.Channels", "Sound.Engine", "Sound.Unity")
                .Runtime("Instrument.Measure", "Instrument", "Channels.Runtime", "Sound.Channels", "Sound.Dsp", "Sound.Engine", "Sound.Unity")
                .Editor("Instrument.Editor", "Instrument", "Channels.Runtime")
                .Editor("Instrument.Layout.Editor", "Instrument.Layout", "Instrument.Pitch", "Pitch", "Channels.Runtime", "Channels.Interaction.Runtime")
                .Editor("Instrument.Layout.Splines.Editor", "Instrument.Layout", "Instrument.Layout.Editor", "Instrument.Layout.Splines"),

            // Visuals
            Package("visuals", Uses("signals", "channels"))
                .Runtime("Visuals")
                .Runtime("Visuals.Signals", "Visuals", "Signals.Runtime")
                .Runtime("Visuals.Channels", "Visuals", "Channels.Runtime")
                .Editor("Visuals.Editor", "Visuals", "Visuals.Signals", "Visuals.Channels", "Signals.Runtime", "Channels.Runtime"),

            // XR Interaction
            Package("xr", Uses("channels.interaction", "channels.xr"), "Channels.Runtime")
                .Runtime("XR")
                .Runtime("XR.Toolkit", "XR")
                .Runtime("XR.UI", "XR", "XR.Toolkit")
                .Runtime("XR.Simulation", "XR")
                .Runtime("XR.Channels", "XR", "XR.Toolkit", "Channels.XR", "Channels.Interaction.Runtime"),
            Package("xr.instrument", Uses("xr", "instrument", "pitch"), "XR.Tests.PlayMode", "XR.Simulation", "Channels.Runtime", "Channels.Interaction.Runtime")
                .Runtime("XR.Instrument", "XR", "XR.Toolkit", "XR.UI", "Instrument.Layout", "Instrument.Pitch", "Pitch"),
        };

        // ------------------------------------------------------------------ how a row is written

        private static string[] Uses(params string[] packages) => packages;

        private static PackageBuilder Package(string name, string[] uses, params string[] tests) =>
            new(new PackageRule { Name = name, Packages = uses, Tests = tests });

        internal readonly struct PackageBuilder
        {
            private readonly PackageRule _rule;
            private readonly AssemblyRule _last;

            public PackageBuilder(PackageRule rule, AssemblyRule last = null)
            {
                _rule = rule;
                _last = last;
            }

            public PackageBuilder Runtime(string name, params string[] references) => Add(name, references, false);
            public PackageBuilder Editor(string name, params string[] references) => Add(name, references, true);

            /// <summary>The assembly named last has no engine references.</summary>
            public PackageBuilder WithoutEngine()
            {
                _last.NoEngine = true;
                return this;
            }

            private PackageBuilder Add(string name, string[] references, bool editorOnly)
            {
                AssemblyRule rule = new() { References = references, EditorOnly = editorOnly };
                _rule.Assemblies.Add(name, rule);
                return new PackageBuilder(_rule, rule);
            }

            public static implicit operator PackageRule(PackageBuilder builder) => builder._rule;
        }
    }
}
