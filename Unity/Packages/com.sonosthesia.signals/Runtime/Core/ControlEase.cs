using System;

namespace Sonosthesia.Signals
{
    /// <summary>The curve names of XAS response recipes (specification 6.6).</summary>
    public enum ControlEaseCurve : byte
    {
        Linear = 0,
        EaseIn = 1,
        EaseOut = 2,
        EaseInOut = 3,
        Exponential = 4
    }

    public enum ControlEaseDirection : byte
    {
        /// <summary>0 to 1 as the input goes from 0 to 1.</summary>
        Rise = 0,
        /// <summary>1 to 0 as the input goes from 0 to 1.</summary>
        Fall = 1
    }

    public enum ControlQuantiseMode : byte
    {
        Floor = 0,
        Round = 1,
        Ceiling = 2
    }

    /// <summary>
    /// The rising and falling shapes shared with the XAS reader and the audio
    /// pipeline, so a shape built in a graph matches a baked or requested
    /// one. Pure functions of their input.
    /// </summary>
    public static class ControlEase
    {
        private static readonly double ExpFour = Math.Exp(4.0) - 1.0;
        private static readonly double ExpMinusFive = Math.Exp(-5.0);

        /// <summary>0..1 rising shape for u in 0..1; u is clamped.</summary>
        public static double Rise(double u, ControlEaseCurve curve)
        {
            // Written so NaN becomes 0.
            u = u > 0 ? (u > 1 ? 1 : u) : 0;
            switch (curve)
            {
                case ControlEaseCurve.EaseIn: return u * u;
                case ControlEaseCurve.EaseOut: return 1.0 - (1.0 - u) * (1.0 - u);
                case ControlEaseCurve.EaseInOut: return u * u * (3.0 - 2.0 * u);
                case ControlEaseCurve.Exponential: return (Math.Exp(4.0 * u) - 1.0) / ExpFour;
                default: return u;
            }
        }

        /// <summary>1..0 falling shape for u in 0..1; u is clamped.</summary>
        public static double Fall(double u, ControlEaseCurve curve)
        {
            if (curve == ControlEaseCurve.Exponential)
            {
                u = u > 0 ? (u > 1 ? 1 : u) : 0;
                return (Math.Exp(-5.0 * u) - ExpMinusFive) / (1.0 - ExpMinusFive);
            }
            return 1.0 - Rise(u, curve);
        }

        /// <summary>
        /// 0 rising to 1 as <paramref name="until"/> falls from
        /// <paramref name="length"/> to 0. 1 once the moment has passed.
        /// </summary>
        public static double RampTo(double until, double length, ControlEaseCurve curve)
        {
            if (!(length > 0))
                return until <= 0 ? 1.0 : 0.0;
            return Rise(1.0 - until / length, curve);
        }

        /// <summary>
        /// 1 falling to 0 as <paramref name="since"/> rises from 0 to
        /// <paramref name="length"/>. 0 before the moment.
        /// </summary>
        public static double RampFrom(double since, double length, ControlEaseCurve curve)
        {
            if (!(since >= 0))
                return 0.0;
            if (!(length > 0))
                return since <= 0 ? 1.0 : 0.0;
            return Fall(since / length, curve);
        }

        /// <summary>
        /// An envelope around the previous and the next moment, whichever is
        /// larger: the attack ends on the next moment, the hold and decay
        /// follow the previous one.
        /// </summary>
        public static double Pulse(
            double since, double until, double attack, double hold, double decay,
            double previousStrength, double nextStrength, ControlEaseCurve rise, ControlEaseCurve fall)
        {
            double after = 0.0;
            if (since >= 0)
            {
                hold = hold > 0 ? hold : 0;
                if (since <= hold)
                    after = 1.0;
                else if (decay > 0 && since - hold <= decay)
                    after = Fall((since - hold) / decay, fall);
                after *= previousStrength;
            }
            double before = 0.0;
            if (until >= 0)
            {
                if (attack > 0)
                    before = until <= attack ? Rise(1.0 - until / attack, rise) : 0.0;
                else
                    before = until <= 0 ? 1.0 : 0.0;
                before *= nextStrength;
            }
            return after > before ? after : before;
        }
    }
}
