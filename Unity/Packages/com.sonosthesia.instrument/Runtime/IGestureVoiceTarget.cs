using System;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// What <see cref="GestureVoices"/> plays its notes on (Design §8): a note instrument of the
    /// sound engine (<see cref="SynthVoiceTarget"/>), or a recording of the events it would get
    /// (<see cref="RecordingVoiceTarget"/>), which tests check and render offline. Times are on
    /// the channel hub's clock; the target turns them into engine frames. Main thread only.
    /// </summary>
    public interface IGestureVoiceTarget
    {
        /// <summary>False while notes cannot be played (no audio instance yet).</summary>
        bool IsReady { get; }

        /// <summary>A new step of the gesture channel: what was begun or ended in it lies between the two times.</summary>
        void BeginStep(double previousStepTime, double stepTime);

        /// <summary>A note with its shape, in force from its first sample. The voice's identifier, or −1 when it was not played.</summary>
        int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape);

        /// <summary>One frame's value of a per-voice offset that changes while the note lasts.</summary>
        void Stream(int voice, int destination, float value);

        /// <summary>The release's offsets, then the note-off, at one time.</summary>
        void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release);

        /// <summary>A voice the instrument took away (stolen) or that fell silent since the last call; false when there is none left.</summary>
        bool TryTakeLost(out int voice);
    }
}
