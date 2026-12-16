using System;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// One pointer as a provider sees it in a frame (plan §5.7): a mouse, a pen, a finger, or a
    /// scripted stroke. Positions are screen pixels.
    /// </summary>
    public struct PointerSample
    {
        /// <summary>Which pointer: stable while it is pressed, distinct from the others pressed at the same time.</summary>
        public int Id;
        public Vector2 ScreenPosition;
        public bool Pressed;
        /// <summary>0 to 1; 1 for a device that has no pressure.</summary>
        public float Pressure;
        /// <summary>When it was read, on the channel's clock (the <c>now</c> passed to <see cref="IPointerProvider.Fill"/>, or earlier).</summary>
        public double Time;

        public PointerSample(int id, Vector2 screenPosition, bool pressed = true, float pressure = 1f, double time = 0)
        {
            Id = id;
            ScreenPosition = screenPosition;
            Pressed = pressed;
            Pressure = pressure;
            Time = time;
        }
    }

    /// <summary>
    /// Where pointers come from (Design §10.1, rule 4): the Input System
    /// (<c>InputSystemPointerProvider</c>, in the assembly <c>Sonosthesia.Channels.Interaction.Pointer</c>)
    /// or a script (<see cref="ScriptedPointerProvider"/>), so that no test needs a device.
    /// </summary>
    public interface IPointerProvider
    {
        /// <summary>
        /// Writes the pointers of this frame into <paramref name="samples"/> and returns how many.
        /// A pointer that is not written, or is written with <see cref="PointerSample.Pressed"/>
        /// false, is not pressed. Called once per frame by each source that uses the provider.
        /// </summary>
        int Fill(Span<PointerSample> samples, double now);
    }
}
