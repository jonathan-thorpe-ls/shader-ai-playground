using System;
using UnityEngine;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// An output in a scene (Design §4): a port, a display, a feed of the Link hub. A component
    /// finds its output by reference, or else on its own object or above it (<see cref="Find"/>).
    /// </summary>
    [ExecuteAlways]
    public abstract class MidiOutputComponent : MonoBehaviour, IMidiOutput
    {
        public abstract string OutputName { get; }
        public abstract IMidiClock Clock { get; }
        public abstract void Send(in TimedMidiMessage message);
        public abstract void Silence();

        string IMidiOutput.Name => OutputName;

        /// <summary>Sends a message now.</summary>
        public void SendNow(MidiMessage message) => Send(new TimedMidiMessage(Clock.Now, message));

        /// <summary>The output a component uses: the one given, or else the first on its object or above it.</summary>
        public static MidiOutputComponent Find(Component owner, MidiOutputComponent assigned)
        {
            if (assigned != null) return assigned;
            return owner != null ? owner.GetComponentInParent<MidiOutputComponent>() : null;
        }
    }
}
