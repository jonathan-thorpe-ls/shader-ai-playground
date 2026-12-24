using System;
using System.Globalization;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.UI
{
    /// <summary>For an object that no other page knows: where it is and how it is turned.</summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/Plain Page")]
    public sealed class PlainPage : XRPage
    {
        /// <summary>How often a move is looked for, in milliseconds.</summary>
        private const long Interval = 100;

        [NonSerialized] private Transform _shown;
        [NonSerialized] private Label _place, _turn;
        [NonSerialized] private Vector3 _position;
        [NonSerialized] private Quaternion _rotation;
        [NonSerialized] private IVisualElementScheduledItem _look;

        public override int Priority => -100;

        public string Place => _place?.text ?? "";
        public string Turn => _turn?.text ?? "";

        public override bool AppliesTo(Selectable selected) => selected != null;

        public override void Fill(VisualElement root, Selectable selected, XRWorkspace workspace)
        {
            _shown = selected.transform;
            _place = Line(root, "Place");
            _turn = Line(root, "Turn");
            Show();
            _look = root.schedule.Execute(Look).Every(Interval);
        }

        public override void Leave()
        {
            _look?.Pause();
            _look = null;
            _shown = null;
        }

        /// <summary>Writes the place again if the object moved.</summary>
        public void Look()
        {
            if (_shown == null || _shown.position == _position && _shown.rotation == _rotation) return;
            Show();
        }

        private void Show()
        {
            _position = _shown.position;
            _rotation = _shown.rotation;
            CultureInfo plain = CultureInfo.InvariantCulture;
            Vector3 p = _position, r = _rotation.eulerAngles;
            _place.text = string.Format(plain, "{0:0.00}   {1:0.00}   {2:0.00} m", p.x, p.y, p.z);
            _turn.text = string.Format(plain, "{0:0}°   {1:0}°   {2:0}°", r.x, r.y, r.z);
        }

        private static Label Line(VisualElement root, string label)
        {
            VisualElement row = new();
            row.AddToClassList("xr-row");
            Label title = new(label);
            title.AddToClassList("xr-row__label");
            row.Add(title);
            Label value = new();
            value.AddToClassList("xr-row__text");
            row.Add(value);
            root.Add(row);
            return value;
        }
    }
}
