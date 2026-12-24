using System;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.UI
{
    /// <summary>A name and a value, all of it one button that opens the list the value is chosen from.</summary>
    public sealed class OpenRow : PressButton
    {
        private readonly Label _value;

        public OpenRow(string label, Action open) : base("", open)
        {
            AddToClassList("xr-row");
            AddToClassList("xr-open");
            Label title = new(label) { pickingMode = PickingMode.Ignore };
            title.AddToClassList("xr-row__label");
            Add(title);
            _value = new Label { pickingMode = PickingMode.Ignore };
            _value.AddToClassList("xr-open__value");
            Add(_value);
            Label more = new("›") { pickingMode = PickingMode.Ignore };
            more.AddToClassList("xr-open__more");
            Add(more);
        }

        public string Value => _value.text;

        public void Show(string value)
        {
            if (_value.text != value) _value.text = value;
        }
    }
}
