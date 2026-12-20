using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Shows a target's <see cref="ContactPitch"/> as a number in its colour (Control Channels
    /// Phase 7, scene <c>1 Pitched Targets</c>), written again whenever the pitch changes, so that
    /// a pitch edited in the Inspector while the scene plays shows here at once, and in the flash
    /// of the next contact.
    /// </summary>
    [ExecuteAlways]
    public sealed class PitchLabel : MonoBehaviour
    {
        [SerializeField] private ContactPitch pitch;
        [SerializeField] private TextMesh text;

        private float _shown = float.NaN;

        public ContactPitch Source => pitch;
        public TextMesh Text => text;

        public void Configure(ContactPitch target, TextMesh label)
        {
            pitch = target;
            text = label;
            _shown = float.NaN;
            Refresh();
        }

        public void Refresh()
        {
            if (pitch == null || text == null || pitch.Pitch == _shown) return;
            _shown = pitch.Pitch;
            text.text = _shown.ToString("0.##");
            text.color = PitchFlash.ColorOf(_shown);
        }

        private void LateUpdate() => Refresh();
    }
}
