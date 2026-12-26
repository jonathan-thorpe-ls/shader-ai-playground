using System;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>
    /// What a player of a channel plays its voices on: a note instrument (<see cref="SynthVoiceTarget"/>),
    /// the resonator (<see cref="ResonatorVoiceTarget"/>), or a recording of the events one would
    /// get, which tests check and render offline. Times are on the channel hub's clock; the target
    /// turns them into engine frames. Main thread only.
    /// </summary>
    public interface IVoiceTarget
    {
        /// <summary>False while voices cannot be played (no audio instance yet).</summary>
        bool IsReady { get; }

        /// <summary>A new step of the channel: what was begun or ended in it lies between the two times.</summary>
        void BeginStep(double previousStepTime, double stepTime);

        /// <summary>A voice with its shape, in force from its first sample. Its identifier, or −1 when it was not played.</summary>
        int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape);

        /// <summary>One frame's value of what changes while the voice lasts.</summary>
        void Stream(int voice, int destination, float value);

        /// <summary>The release's offsets, then the end, at one time.</summary>
        void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release);

        /// <summary>A voice the instrument took away (stolen) or that fell silent since the last call; false when there is none left.</summary>
        bool TryTakeLost(out int voice);
    }
}
