using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.XR.Channels
{
    /// <summary>
    /// Switches objects on in <i>Perform</i> and off in <i>Edit</i>: the rig's touch actors, so that
    /// a hand that arranges an instrument does not play it. Switching an actor off ends its streams
    /// as a lost hand does, so no note is left sounding.
    /// </summary>
    [DefaultExecutionOrder(-190)]
    [AddComponentMenu("Sonosthesia/XR/Perform Only")]
    public sealed class PerformOnly : MonoBehaviour
    {
        [SerializeField] private List<GameObject> objects = new();

        [NonSerialized] private XRWorkspace _workspace;

        public void Configure(params GameObject[] switched)
        {
            objects.Clear();
            objects.AddRange(switched);
        }

        private void OnEnable()
        {
            _workspace = XRWorkspace.Of(gameObject.scene);
            if (_workspace == null) return;
            _workspace.ModeChanged += Apply;
            Apply(_workspace.Mode);
        }

        private void OnDisable()
        {
            if (_workspace != null) _workspace.ModeChanged -= Apply;
        }

        private void Apply(XRMode mode)
        {
            foreach (GameObject o in objects)
                if (o != null) o.SetActive(mode == XRMode.Perform);
        }
    }
}
