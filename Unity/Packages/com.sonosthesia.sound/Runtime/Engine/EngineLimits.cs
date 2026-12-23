namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The sizes and times every engine shares. Memory that holds the slots of either note
    /// instrument (<c>SynthMonitor</c>) is sized from here, so the two cannot differ.
    /// </summary>
    public static class EngineLimits
    {
        /// <summary>Frames between two updates of the parameters, envelopes and filters.</summary>
        public const int ControlBlockFrames = 32;
        /// <summary>Notes that can sound at once.</summary>
        public const int MaxVoices = 8;
        /// <summary>
        /// Note slots: one more than <see cref="MaxVoices"/>, so a note started at full polyphony
        /// sounds from its own frame in the spare slot while the note it replaces fades in its own.
        /// </summary>
        public const int SlotCount = MaxVoices + 1;
        /// <summary>Unison voices per note at most.</summary>
        public const int MaxUnison = 4;
        /// <summary>Time for a note that is replaced to fade out.</summary>
        public const float StealFadeSeconds = 0.005f;
        /// <summary>Time for an effect's wet part to fade in or out when it is switched on or off.</summary>
        public const float EffectFadeSeconds = 0.02f;
        /// <summary>Time constant of a note's expressions.</summary>
        public const float ExpressionSeconds = 0.02f;
    }
}
