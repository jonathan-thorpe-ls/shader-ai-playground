// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 6 plan §2.2 D5, M7).

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// One destination of a note instrument and a value for one note's offset there, in the
    /// destination's real unit (sound phase 6, D5): what a note sent with its shape carries, and a
    /// release sent with its note-off. The instruments make them from their own destinations
    /// (<see cref="WavetableSynthGenerator.Offset"/>, <see cref="SubtractiveSynthGenerator.Offset"/>).
    /// </summary>
    public readonly struct VoiceOffset
    {
        /// <summary>The destination's index, 1 to the instrument's <see cref="NoteSynthGeneratorBase.VoiceDestinationCount"/>.</summary>
        public readonly int destination;
        public readonly float value;

        public VoiceOffset(int destination, float value)
        {
            this.destination = destination;
            this.value = value;
        }

        public override string ToString() => destination + "=" + value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
