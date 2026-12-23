using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Midi.Ports
{
    /// <summary>The bytes of one message, on the thread of the library that received them.</summary>
    public delegate void MidiPortBytesHandler(ReadOnlySpan<byte> bytes);

    /// <summary>An open input port. Disposing it stops its callbacks before it returns.</summary>
    public interface IMidiInputPort : IDisposable
    {
        string Name { get; }
    }

    /// <summary>An open output port.</summary>
    public interface IMidiOutputPort : IDisposable
    {
        string Name { get; }

        /// <summary>Sends the bytes of one message at once; false when the port refused them.</summary>
        bool Send(ReadOnlySpan<byte> bytes);
    }

    /// <summary>
    /// Where the port components find ports (Design §7): RtMidi, or a scripted library in tests.
    /// Every member is called on the main thread; an open input calls its handler on a thread of
    /// the library's own.
    /// </summary>
    public interface IMidiPortLibrary
    {
        /// <summary>How many input ports there are now. Cheap and allocates nothing: the components poll it.</summary>
        int InputCount { get; }

        int OutputCount { get; }

        /// <summary>Fills <paramref name="names"/> with the input ports present now (allocates their names).</summary>
        void ListInputs(List<string> names);

        void ListOutputs(List<string> names);

        /// <summary>Opens the input of that name; null when it cannot, with the reason in <paramref name="problem"/>.</summary>
        IMidiInputPort OpenInput(string name, MidiPortBytesHandler handler, out string problem);

        /// <summary>Opens the output of that name; null when it cannot, with the reason in <paramref name="problem"/>.</summary>
        IMidiOutputPort OpenOutput(string name, out string problem);
    }

    /// <summary>
    /// The library the port components use: RtMidi's unless a test or a scene sets another. Made
    /// at first use; a missing native plug-in leaves it null and the components report it.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class MidiPorts
    {
        // Kept at Play: loading RtMidi once per Editor session is enough, and it holds no open port.
        private static IMidiPortLibrary _library;
        private static string _problem;

        /// <summary>Raised when <see cref="Library"/> is set: open components close and look again.</summary>
        public static int Generation { get; private set; }

        /// <summary>Why there is no library (the RtMidi plug-in could not load), or null.</summary>
        public static string Problem
        {
            get
            {
                _ = Library;
                return _problem;
            }
        }

        public static IMidiPortLibrary Library
        {
            get
            {
                if (_library != null || _problem != null) return _library;
                try
                {
                    _library = new RtMidiPortLibrary();
                }
                catch (Exception exception)
                {
                    _problem = $"RtMidi could not start: {exception.Message}";
                }
                return _library;
            }
            set
            {
                _library = value;
                _problem = null;
                Generation++;
            }
        }

        /// <summary>The name a component asks for that means "the first port there is".</summary>
        public const string FirstPort = "*";

        /// <summary>The port of <paramref name="names"/> that <paramref name="wanted"/> chooses, or null: empty means none, <see cref="FirstPort"/> the first.</summary>
        public static string Choose(List<string> names, string wanted)
        {
            if (string.IsNullOrEmpty(wanted) || names.Count == 0) return null;
            if (wanted == FirstPort) return names[0];
            foreach (string name in names)
                if (name == wanted) return name;
            return null;
        }
    }
}
