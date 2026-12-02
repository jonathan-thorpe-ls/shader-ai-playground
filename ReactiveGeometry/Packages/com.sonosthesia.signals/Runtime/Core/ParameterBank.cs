using System;
using UnityEngine;

namespace Sonosthesia.Signals
{
    [Serializable]
    public sealed class ParameterBinding
    {
        [SerializeField, Range(1, ParameterBank.ChannelCount)]
        [Tooltip("One-based ParameterBank channel, from 1 to 16.")]
        private int channel = 1;
        [SerializeField]
        [Tooltip("Graph input name. Leave the bindings array empty to use channelXX.")]
        private string signalName;
        [SerializeField]
        [Tooltip("Disabled bindings do not override automatic channelXX mapping.")]
        private bool enabled = true;

        public int Channel => channel;
        public string SignalName => signalName;
        public bool Enabled => enabled;

        public ParameterBinding(
            int channel,
            string signalName,
            bool enabled = true)
        {
            this.channel = Mathf.Clamp(
                channel,
                1,
                ParameterBank.ChannelCount);
            this.signalName = signalName;
            this.enabled = enabled;
        }
    }

    [DisallowMultipleComponent]
    public sealed class ParameterBank : MonoBehaviour
    {
        public const int ChannelCount = 16;

        [SerializeField] private float channel01;
        [SerializeField] private float channel02;
        [SerializeField] private float channel03;
        [SerializeField] private float channel04;
        [SerializeField] private float channel05;
        [SerializeField] private float channel06;
        [SerializeField] private float channel07;
        [SerializeField] private float channel08;
        [SerializeField] private float channel09;
        [SerializeField] private float channel10;
        [SerializeField] private float channel11;
        [SerializeField] private float channel12;
        [SerializeField] private float channel13;
        [SerializeField] private float channel14;
        [SerializeField] private float channel15;
        [SerializeField] private float channel16;
        public bool TryGet(int channel, out float value)
        {
            switch (channel)
            {
                case 1: value = channel01; return true;
                case 2: value = channel02; return true;
                case 3: value = channel03; return true;
                case 4: value = channel04; return true;
                case 5: value = channel05; return true;
                case 6: value = channel06; return true;
                case 7: value = channel07; return true;
                case 8: value = channel08; return true;
                case 9: value = channel09; return true;
                case 10: value = channel10; return true;
                case 11: value = channel11; return true;
                case 12: value = channel12; return true;
                case 13: value = channel13; return true;
                case 14: value = channel14; return true;
                case 15: value = channel15; return true;
                case 16: value = channel16; return true;
                default: value = 0f; return false;
            }
        }

        public bool TrySet(int channel, float value)
        {
            switch (channel)
            {
                case 1: channel01 = value; return true;
                case 2: channel02 = value; return true;
                case 3: channel03 = value; return true;
                case 4: channel04 = value; return true;
                case 5: channel05 = value; return true;
                case 6: channel06 = value; return true;
                case 7: channel07 = value; return true;
                case 8: channel08 = value; return true;
                case 9: channel09 = value; return true;
                case 10: channel10 = value; return true;
                case 11: channel11 = value; return true;
                case 12: channel12 = value; return true;
                case 13: channel13 = value; return true;
                case 14: channel14 = value; return true;
                case 15: channel15 = value; return true;
                case 16: channel16 = value; return true;
                default: return false;
            }
        }
    }
}
