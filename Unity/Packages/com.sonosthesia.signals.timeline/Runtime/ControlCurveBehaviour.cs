using System;
using UnityEngine.Playables;

namespace Sonosthesia.Signals.Timeline
{
    /// <summary>
    /// Fixed animatable slots of a <see cref="ControlCurveClip"/>. Timeline
    /// curves bind to <c>slotNN</c> on the clip; the clip's channel table
    /// gives each slot a signal name, type and component.
    /// </summary>
    [Serializable]
    public sealed class ControlCurveBehaviour : PlayableBehaviour
    {
        public const int SlotCount = 64;

        [NonSerialized] public ControlCurveClip Clip;

        public float slot00;
        public float slot01;
        public float slot02;
        public float slot03;
        public float slot04;
        public float slot05;
        public float slot06;
        public float slot07;
        public float slot08;
        public float slot09;
        public float slot10;
        public float slot11;
        public float slot12;
        public float slot13;
        public float slot14;
        public float slot15;
        public float slot16;
        public float slot17;
        public float slot18;
        public float slot19;
        public float slot20;
        public float slot21;
        public float slot22;
        public float slot23;
        public float slot24;
        public float slot25;
        public float slot26;
        public float slot27;
        public float slot28;
        public float slot29;
        public float slot30;
        public float slot31;
        public float slot32;
        public float slot33;
        public float slot34;
        public float slot35;
        public float slot36;
        public float slot37;
        public float slot38;
        public float slot39;
        public float slot40;
        public float slot41;
        public float slot42;
        public float slot43;
        public float slot44;
        public float slot45;
        public float slot46;
        public float slot47;
        public float slot48;
        public float slot49;
        public float slot50;
        public float slot51;
        public float slot52;
        public float slot53;
        public float slot54;
        public float slot55;
        public float slot56;
        public float slot57;
        public float slot58;
        public float slot59;
        public float slot60;
        public float slot61;
        public float slot62;
        public float slot63;

        public float Get(int slot)
        {
            switch (slot)
            {
                case 0: return slot00;
                case 1: return slot01;
                case 2: return slot02;
                case 3: return slot03;
                case 4: return slot04;
                case 5: return slot05;
                case 6: return slot06;
                case 7: return slot07;
                case 8: return slot08;
                case 9: return slot09;
                case 10: return slot10;
                case 11: return slot11;
                case 12: return slot12;
                case 13: return slot13;
                case 14: return slot14;
                case 15: return slot15;
                case 16: return slot16;
                case 17: return slot17;
                case 18: return slot18;
                case 19: return slot19;
                case 20: return slot20;
                case 21: return slot21;
                case 22: return slot22;
                case 23: return slot23;
                case 24: return slot24;
                case 25: return slot25;
                case 26: return slot26;
                case 27: return slot27;
                case 28: return slot28;
                case 29: return slot29;
                case 30: return slot30;
                case 31: return slot31;
                case 32: return slot32;
                case 33: return slot33;
                case 34: return slot34;
                case 35: return slot35;
                case 36: return slot36;
                case 37: return slot37;
                case 38: return slot38;
                case 39: return slot39;
                case 40: return slot40;
                case 41: return slot41;
                case 42: return slot42;
                case 43: return slot43;
                case 44: return slot44;
                case 45: return slot45;
                case 46: return slot46;
                case 47: return slot47;
                case 48: return slot48;
                case 49: return slot49;
                case 50: return slot50;
                case 51: return slot51;
                case 52: return slot52;
                case 53: return slot53;
                case 54: return slot54;
                case 55: return slot55;
                case 56: return slot56;
                case 57: return slot57;
                case 58: return slot58;
                case 59: return slot59;
                case 60: return slot60;
                case 61: return slot61;
                case 62: return slot62;
                case 63: return slot63;
                default: throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }

        public void Set(int slot, float value)
        {
            switch (slot)
            {
                case 0: slot00 = value; return;
                case 1: slot01 = value; return;
                case 2: slot02 = value; return;
                case 3: slot03 = value; return;
                case 4: slot04 = value; return;
                case 5: slot05 = value; return;
                case 6: slot06 = value; return;
                case 7: slot07 = value; return;
                case 8: slot08 = value; return;
                case 9: slot09 = value; return;
                case 10: slot10 = value; return;
                case 11: slot11 = value; return;
                case 12: slot12 = value; return;
                case 13: slot13 = value; return;
                case 14: slot14 = value; return;
                case 15: slot15 = value; return;
                case 16: slot16 = value; return;
                case 17: slot17 = value; return;
                case 18: slot18 = value; return;
                case 19: slot19 = value; return;
                case 20: slot20 = value; return;
                case 21: slot21 = value; return;
                case 22: slot22 = value; return;
                case 23: slot23 = value; return;
                case 24: slot24 = value; return;
                case 25: slot25 = value; return;
                case 26: slot26 = value; return;
                case 27: slot27 = value; return;
                case 28: slot28 = value; return;
                case 29: slot29 = value; return;
                case 30: slot30 = value; return;
                case 31: slot31 = value; return;
                case 32: slot32 = value; return;
                case 33: slot33 = value; return;
                case 34: slot34 = value; return;
                case 35: slot35 = value; return;
                case 36: slot36 = value; return;
                case 37: slot37 = value; return;
                case 38: slot38 = value; return;
                case 39: slot39 = value; return;
                case 40: slot40 = value; return;
                case 41: slot41 = value; return;
                case 42: slot42 = value; return;
                case 43: slot43 = value; return;
                case 44: slot44 = value; return;
                case 45: slot45 = value; return;
                case 46: slot46 = value; return;
                case 47: slot47 = value; return;
                case 48: slot48 = value; return;
                case 49: slot49 = value; return;
                case 50: slot50 = value; return;
                case 51: slot51 = value; return;
                case 52: slot52 = value; return;
                case 53: slot53 = value; return;
                case 54: slot54 = value; return;
                case 55: slot55 = value; return;
                case 56: slot56 = value; return;
                case 57: slot57 = value; return;
                case 58: slot58 = value; return;
                case 59: slot59 = value; return;
                case 60: slot60 = value; return;
                case 61: slot61 = value; return;
                case 62: slot62 = value; return;
                case 63: slot63 = value; return;
                default: throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }
    }
}
