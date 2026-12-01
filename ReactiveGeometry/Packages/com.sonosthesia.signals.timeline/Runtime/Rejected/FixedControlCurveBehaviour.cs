using System;
using UnityEngine;
using UnityEngine.Playables;

namespace Sonosthesia.Signals.Timeline.Experimental
{
    [Serializable]
    public sealed class FixedControlCurveBehaviour :
        PlayableBehaviour,
        IControlCurveValueSource
    {
        public float channel00;
        public float channel01;
        public float channel02;
        public float channel03;
        public float channel04;
        public float channel05;
        public float channel06;
        public float channel07;
        public float channel08;
        public float channel09;
        public float channel10;
        public float channel11;
        public float channel12;
        public float channel13;
        public float channel14;
        public float channel15;

        public bool TryGet(int channel, out float value)
        {
            switch (channel)
            {
                case 0: value = channel00; return true;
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
                default: value = 0f; return false;
            }
        }

        public bool TrySet(int channel, float value)
        {
            switch (channel)
            {
                case 0: channel00 = value; return true;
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
                default: return false;
            }
        }
    }
}
