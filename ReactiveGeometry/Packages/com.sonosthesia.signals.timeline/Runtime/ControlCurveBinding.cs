using System;
using UnityEngine;

namespace Sonosthesia.Signals.Timeline.Experimental
{
    [Serializable]
    public sealed class ControlCurveBinding
    {
        [SerializeField] private int channel;
        [SerializeField] private string signalName;
        [SerializeField] private float defaultValue;
        [SerializeField] private bool enabled = true;

        public int Channel => channel;
        public string SignalName => signalName;
        public float DefaultValue => defaultValue;
        public bool Enabled => enabled;

        public ControlCurveBinding(
            int channel,
            string signalName,
            float defaultValue = 0f,
            bool enabled = true)
        {
            this.channel = channel;
            this.signalName = signalName;
            this.defaultValue = defaultValue;
            this.enabled = enabled;
        }

        public void Configure(
            int newChannel,
            string newSignalName,
            float newDefaultValue = 0f,
            bool newEnabled = true)
        {
            channel = newChannel;
            signalName = newSignalName;
            defaultValue = newDefaultValue;
            enabled = newEnabled;
        }
    }
}
