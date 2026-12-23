// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// What the managed code around an engine asks of any of them: the offline renderer and the
    /// host's monitor. The real-time code calls each engine by its type, for Burst's sake.
    /// </summary>
    public unsafe interface IRenderedEngine
    {
        /// <summary>The next frame to render.</summary>
        long Frame { get; }

        /// <summary>Queues an event; false when the queue is full.</summary>
        bool Enqueue(in SynthEvent e);

        /// <summary>The voice events not taken yet.</summary>
        VoiceEventSink* VoiceEvents { get; }
    }
}
