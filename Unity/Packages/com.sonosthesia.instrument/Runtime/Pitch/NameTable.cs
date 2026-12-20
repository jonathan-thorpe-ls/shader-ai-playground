using System;
using System.Collections.Generic;

namespace Sonosthesia.Instrument.Pitch
{
    /// <summary>
    /// Names that stand for note numbers (plan §5.3): one table ships, the percussion keys of
    /// General MIDI (35 to 81), with a few short names (Kick, Snare, Hi-Hat, Crash, Ride, Tom).
    /// A name is matched with its case, spaces and hyphens ignored.
    /// </summary>
    public sealed class NameTable
    {
        private readonly Dictionary<string, double> _notes = new();
        private readonly Dictionary<int, string> _names = new();

        public string Name { get; }

        public NameTable(string name) => Name = name;

        /// <summary>Adds a name; the first name given to a whole note is the one <see cref="NameOf"/> gives back.</summary>
        public NameTable Add(string name, double note)
        {
            _notes[PitchNotation.Normalise(name)] = note;
            int whole = (int)Math.Round(note);
            if (Math.Abs(whole - note) < 1e-9 && !_names.ContainsKey(whole)) _names[whole] = name;
            return this;
        }

        public bool TryGet(string name, out double note) => _notes.TryGetValue(PitchNotation.Normalise(name ?? ""), out note);

        public string NameOf(int note) => _names.TryGetValue(note, out string name) ? name : null;

        public int Count => _notes.Count;

        /// <summary>
        /// The percussion keys of General MIDI, channel 10: from Acoustic Bass Drum (35) to Open
        /// Triangle (81). Made at each call: the assembly refers to nothing, so it keeps no static
        /// state (Unity's analyzer asks for a cleanup attribute it cannot see).
        /// </summary>
        public static NameTable GeneralMidiPercussion() => MakeGeneralMidi();

        private static NameTable MakeGeneralMidi()
        {
            string[] keys =
            {
                "Acoustic Bass Drum", "Bass Drum 1", "Side Stick", "Acoustic Snare", "Hand Clap", "Electric Snare",
                "Low Floor Tom", "Closed Hi-Hat", "High Floor Tom", "Pedal Hi-Hat", "Low Tom", "Open Hi-Hat",
                "Low-Mid Tom", "Hi-Mid Tom", "Crash Cymbal 1", "High Tom", "Ride Cymbal 1", "Chinese Cymbal",
                "Ride Bell", "Tambourine", "Splash Cymbal", "Cowbell", "Crash Cymbal 2", "Vibraslap", "Ride Cymbal 2",
                "Hi Bongo", "Low Bongo", "Mute Hi Conga", "Open Hi Conga", "Low Conga", "High Timbale", "Low Timbale",
                "High Agogo", "Low Agogo", "Cabasa", "Maracas", "Short Whistle", "Long Whistle", "Short Guiro",
                "Long Guiro", "Claves", "Hi Wood Block", "Low Wood Block", "Mute Cuica", "Open Cuica", "Mute Triangle",
                "Open Triangle",
            };
            NameTable table = new("General MIDI percussion");
            for (int i = 0; i < keys.Length; i++) table.Add(keys[i], 35 + i);
            // Short names, after the full ones so that NameOf gives the full name back.
            (string name, int note)[] shortNames =
            {
                ("Kick", 36), ("Bass Drum", 36), ("Snare", 38), ("Rim", 37), ("Clap", 39), ("Hi-Hat", 42), ("Hat", 42),
                ("Open Hat", 46), ("Pedal Hat", 44), ("Floor Tom", 41), ("Tom", 47), ("Mid Tom", 47), ("Crash", 49),
                ("Ride", 51), ("Splash", 55), ("China", 52), ("Triangle", 81), ("Wood Block", 76),
            };
            foreach (var (name, note) in shortNames) table.Add(name, note);
            return table;
        }
    }
}
