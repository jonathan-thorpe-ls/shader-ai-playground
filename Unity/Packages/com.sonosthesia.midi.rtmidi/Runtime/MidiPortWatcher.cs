using System.Collections.Generic;

namespace Sonosthesia.Midi.Ports
{
    /// <summary>
    /// Decides when a port component lists the ports again. Listing allocates the names, so it
    /// is done when the number of ports changes, when the library changes, and, while the port
    /// wanted is missing, once per interval; an open port costs one count per poll.
    /// </summary>
    internal sealed class MidiPortWatcher
    {
        public readonly List<string> Names = new();
        private int _count = -1;
        private int _generation = -1;
        private double _nextScan = double.NegativeInfinity;

        public int Scans { get; private set; }

        /// <summary>Lists the ports again if it is time; true when it did.</summary>
        public bool Poll(IMidiPortLibrary library, bool output, bool waiting, double now, double interval)
        {
            int count = output ? library.OutputCount : library.InputCount;
            bool due = count != _count || _generation != MidiPorts.Generation || (waiting && now >= _nextScan);
            if (!due) return false;
            _count = count;
            _generation = MidiPorts.Generation;
            _nextScan = now + interval;
            if (output) library.ListOutputs(Names);
            else library.ListInputs(Names);
            Scans++;
            return true;
        }

        /// <summary>Forgets what was seen, so the next poll lists the ports.</summary>
        public void Invalidate()
        {
            _count = -1;
            _nextScan = double.NegativeInfinity;
        }
    }
}
