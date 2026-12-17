using System;
using System.Collections.Generic;

namespace Sonosthesia.Midi.Ports
{
    /// <summary>
    /// A port library in code, for tests and for scenes run without devices: ports appear and go,
    /// bytes are played into an open input (on the calling thread, as a library thread would),
    /// and what is sent to an output is kept. Opens a port once only, as Windows does.
    /// </summary>
    public sealed class ScriptedPortLibrary : IMidiPortLibrary
    {
        private readonly List<string> _inputs = new();
        private readonly List<string> _outputs = new();
        private readonly Dictionary<string, Input> _openInputs = new();
        private readonly Dictionary<string, Output> _openOutputs = new();

        /// <summary>When true, a port already open cannot be opened again (the Windows rule of spike S2).</summary>
        public bool OnePerPort = true;

        /// <summary>When false, what is sent is counted and not kept (allocation tests).</summary>
        public bool KeepSent = true;

        /// <summary>Messages sent to every output.</summary>
        public long SentCount { get; private set; }

        public int InputCount => _inputs.Count;
        public int OutputCount => _outputs.Count;
        public int InputsOpened { get; private set; }
        public int OutputsOpened { get; private set; }

        public void ListInputs(List<string> names)
        {
            names.Clear();
            names.AddRange(_inputs);
        }

        public void ListOutputs(List<string> names)
        {
            names.Clear();
            names.AddRange(_outputs);
        }

        public void AddInput(string name) => _inputs.Add(name);
        public void AddOutput(string name) => _outputs.Add(name);

        /// <summary>The port goes away: it is closed under its owner, as an unplugged device is.</summary>
        public void RemoveInput(string name)
        {
            _inputs.Remove(name);
            if (_openInputs.TryGetValue(name, out Input input)) input.Lost = true;
        }

        public void RemoveOutput(string name)
        {
            _outputs.Remove(name);
            if (_openOutputs.TryGetValue(name, out Output output)) output.Lost = true;
        }

        public bool IsInputOpen(string name) => _openInputs.ContainsKey(name);
        public bool IsOutputOpen(string name) => _openOutputs.ContainsKey(name);

        /// <summary>Plays bytes into the open input of that name; false when it is not open or was lost.</summary>
        public bool Play(string name, params byte[] bytes) => Play(name, (ReadOnlySpan<byte>)bytes);

        public bool Play(string name, ReadOnlySpan<byte> bytes)
        {
            if (!_openInputs.TryGetValue(name, out Input input) || input.Lost) return false;
            input.Handler(bytes);
            return true;
        }

        /// <summary>The bytes sent to an output since it was made, each message as one array.</summary>
        public IReadOnlyList<byte[]> Sent(string name) =>
            _sent.TryGetValue(name, out List<byte[]> list) ? list : Array.Empty<byte[]>();

        private readonly Dictionary<string, List<byte[]>> _sent = new();

        private sealed class Input : IMidiInputPort
        {
            public string Name { get; set; }
            public MidiPortBytesHandler Handler;
            public ScriptedPortLibrary Library;
            public bool Lost;

            public void Dispose()
            {
                if (Library == null) return;
                Library._openInputs.Remove(Name);
                Library = null;
            }
        }

        private sealed class Output : IMidiOutputPort
        {
            public string Name { get; set; }
            public ScriptedPortLibrary Library;
            public bool Lost;

            public bool Send(ReadOnlySpan<byte> bytes)
            {
                if (Library == null || Lost) return false;
                Library.SentCount++;
                if (!Library.KeepSent) return true;
                if (!Library._sent.TryGetValue(Name, out List<byte[]> list))
                    Library._sent[Name] = list = new List<byte[]>();
                list.Add(bytes.ToArray());
                return true;
            }

            public void Dispose()
            {
                if (Library == null) return;
                Library._openOutputs.Remove(Name);
                Library = null;
            }
        }

        public IMidiInputPort OpenInput(string name, MidiPortBytesHandler handler, out string problem)
        {
            problem = null;
            if (!_inputs.Contains(name))
            {
                problem = $"No input port \"{name}\".";
                return null;
            }
            if (OnePerPort && _openInputs.ContainsKey(name))
            {
                problem = $"Could not open input \"{name}\": it is in use.";
                return null;
            }
            Input input = new() { Name = name, Handler = handler, Library = this };
            _openInputs[name] = input;
            InputsOpened++;
            return input;
        }

        public IMidiOutputPort OpenOutput(string name, out string problem)
        {
            problem = null;
            if (!_outputs.Contains(name))
            {
                problem = $"No output port \"{name}\".";
                return null;
            }
            if (OnePerPort && _openOutputs.ContainsKey(name))
            {
                problem = $"Could not open output \"{name}\": it is in use.";
                return null;
            }
            Output output = new() { Name = name, Library = this };
            _openOutputs[name] = output;
            OutputsOpened++;
            return output;
        }
    }
}
