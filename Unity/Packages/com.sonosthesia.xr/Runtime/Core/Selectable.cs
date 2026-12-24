using UnityEngine;

namespace Sonosthesia.XR
{
    /// <summary>
    /// Says that an object can be the selected one, and what it is called. The Toolkit's word
    /// <i>select</i> is a hold here; this is what stays when the hand has let go (Design §1).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/Selectable")]
    public sealed class Selectable : MonoBehaviour
    {
        [Tooltip("What the panel calls it; the object's name if empty.")]
        [SerializeField] private string title = "";

        public string Title => string.IsNullOrEmpty(title) ? name : title;

        public void Configure(string displayedTitle) => title = displayedTitle ?? "";

        private void OnDisable() => XRWorkspace.ForgetEverywhere(this);
    }
}
