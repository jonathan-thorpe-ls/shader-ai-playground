// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.5, M10).

using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// A <see cref="NoteTouchSurface"/> for either note instrument (phase 4 plan §5.5; phase 5, M10):
    /// each touch streams four offsets (<see cref="SynthTouchMapping"/>: pitch and pan from x, cutoff
    /// from y, level from speed) on the destinations the instrument has for them. The line across
    /// the middle of the pad is the patch's cutoff. <see cref="SubtractiveSynthPanel"/> makes one when
    /// its document has a pad named <c>pad</c>.
    /// </summary>
    public sealed class SubtractiveTouchSurface : NoteTouchSurface
    {
        readonly NoteSynthGeneratorBase _synth;
        /// <summary>The instrument's destinations; 0 where it has none, which is not sent.</summary>
        readonly int _pitch, _cutoff, _level, _pan;

        public SynthTouchMapping Mapping { get; set; }

        public SubtractiveTouchSurface(NoteSynthGeneratorBase synth, TouchPad pad, SynthTouchMapping mapping) : base(synth, pad)
        {
            _synth = synth;
            _pitch = synth.VoiceDestination(ModDestination.Pitch);
            _cutoff = synth.VoiceDestination(ModDestination.Cutoff);
            _level = synth.VoiceDestination(ModDestination.Level);
            _pan = synth.VoiceDestination(ModDestination.Pan);
            Mapping = mapping;
            ShowGrid();
        }

        /// <summary>The pad's grid for the mapping, to call again when it changed.</summary>
        public void ShowGrid() => ShowGrid(Mapping.lowestNote, Mapping.semitonesAcross);

        protected override float StartNote(PadTouch touch, out float velocity)
        {
            velocity = Mapping.velocity;
            return Mapping.StartNote(touch.startPosition);
        }

        protected override void Stream(PadTouch touch, int voiceId)
        {
            TouchOffsets o = Mapping.Map(touch);
            StreamOne(voiceId, _pitch, o.pitch);
            StreamOne(voiceId, _cutoff, o.cutoff);
            StreamOne(voiceId, _level, o.level);
            StreamOne(voiceId, _pan, o.pan);
        }

        void StreamOne(int voiceId, int destination, float value)
        {
            if (destination > 0) _synth.StreamVoiceParameter(voiceId, destination, value);
        }
    }
}
