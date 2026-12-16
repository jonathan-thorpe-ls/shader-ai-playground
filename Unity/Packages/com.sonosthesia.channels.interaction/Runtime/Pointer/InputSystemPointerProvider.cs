using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// Pointers from the Input System (plan §5.7): the mouse's left button, the pen's tip and every
    /// finger on the touch screen. Gives only the pointers that are pressed. Identifiers:
    /// <see cref="MouseId"/>, <see cref="PenId"/>, and <see cref="TouchBase"/> plus the touch's own
    /// identifier for a finger. The only type of the section that needs the Input System; its
    /// assembly compiles only when the Input System package is present.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Input System Pointer Provider")]
    public sealed class InputSystemPointerProvider : MonoBehaviour, IPointerProvider
    {
        public const int MouseId = 1;
        public const int PenId = 2;
        public const int TouchBase = 16;

        [SerializeField] private bool useMouse = true;
        [SerializeField] private bool usePen = true;
        [SerializeField] private bool useTouch = true;

        public void Configure(bool mouse, bool pen, bool touch)
        {
            useMouse = mouse;
            usePen = pen;
            useTouch = touch;
        }

        public int Fill(Span<PointerSample> samples, double now)
        {
            int count = 0;
            if (useMouse && Mouse.current is { } mouse && mouse.leftButton.isPressed && count < samples.Length)
                samples[count++] = new PointerSample(MouseId, mouse.position.ReadValue(), true, 1f, now);

            if (usePen && Pen.current is { } pen && pen.tip.isPressed && count < samples.Length)
            {
                float pressure = pen.pressure.ReadValue();
                samples[count++] = new PointerSample(PenId, pen.position.ReadValue(), true, pressure > 0f ? pressure : 1f, now);
            }

            if (useTouch && Touchscreen.current is { } screen)
            {
                var touches = screen.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    TouchControl touch = touches[i];
                    if (count == samples.Length) break;
                    if (!touch.press.isPressed) continue;
                    float pressure = touch.pressure.ReadValue();
                    samples[count++] = new PointerSample(TouchBase + touch.touchId.ReadValue(), touch.position.ReadValue(),
                        true, pressure > 0f ? pressure : 1f, now);
                }
            }
            return count;
        }
    }
}
