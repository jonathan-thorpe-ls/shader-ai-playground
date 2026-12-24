using System;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.UI
{
    /// <summary>
    /// A button for a ray or a fingertip. It never takes the keyboard, whose keys move the simulated
    /// controllers, and it can be pressed by a script, where there is no panel to send it a pointer.
    /// </summary>
    public class PressButton : Button
    {
        private readonly Action _pressed;

        public PressButton(string text, Action pressed)
        {
            _pressed = pressed;
            this.text = text;
            focusable = false;
            AddToClassList("xr-button");
            clicked += Press;
        }

        /// <summary>Does what a press does; nothing while it is switched off.</summary>
        public void Press()
        {
            if (enabledSelf) _pressed?.Invoke();
        }

        /// <summary>Changes the text only when it is another.</summary>
        public void Say(string words)
        {
            if (text != words) text = words;
        }
    }
}
