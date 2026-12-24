using System;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.UI
{
    /// <summary>A name, a value, and a button on each side of it that goes one step down or up.</summary>
    public sealed class StepRow : VisualElement
    {
        private readonly Label _value;

        public StepRow(string label, Action<int> step)
        {
            AddToClassList("xr-row");
            Label title = new(label);
            title.AddToClassList("xr-row__label");
            Add(title);
            Down = new PressButton("‹", () => step(-1));
            Down.AddToClassList("xr-step");
            Add(Down);
            _value = new Label();
            _value.AddToClassList("xr-row__value");
            Add(_value);
            Up = new PressButton("›", () => step(1));
            Up.AddToClassList("xr-step");
            Add(Up);
        }

        public PressButton Down { get; }
        public PressButton Up { get; }
        public string Value => _value.text;

        /// <summary>Shows a value, and whether the buttons work.</summary>
        public void Show(string value, bool works = true)
        {
            if (_value.text != value) _value.text = value;
            Down.SetEnabled(works);
            Up.SetEnabled(works);
        }
    }
}
