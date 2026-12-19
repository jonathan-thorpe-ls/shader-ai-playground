using Sonosthesia.Channels;
using UnityEngine;
using C = Sonosthesia.Channels.ChannelSchemas.CollisionFields;
using T = Sonosthesia.Channels.ChannelSchemas.TouchFields;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// The two default mappings (D6, Design §6): one for a <c>collision</c> channel and one for a
    /// <c>touch</c> channel, with the tendencies the design gives. Made in memory; a builder
    /// saves them as assets, which are then edited by ear. The ranges are first guesses, in the
    /// units of Control Channels Phase 6 (metres, seconds, kilograms, degrees).
    /// </summary>
    public static class GestureMappings
    {
        /// <summary>The momentum (kg·m/s) of the softest and the strongest strike, on a logarithmic scale.</summary>
        public const float MomentumFrom = 0.01f, MomentumTo = 2f;
        /// <summary>The force (N) of a light and a firm hold of a collision.</summary>
        public const float ForceTo = 10f;
        /// <summary>The depth (m) of a firm touch.</summary>
        public const float DepthTo = 0.03f;
        /// <summary>The slide speed (m/s) of a full movement.</summary>
        public const float SlideTo = 1f;
        /// <summary>A quarter turn either way is full scale.</summary>
        public const float TwistTo = 90f;
        /// <summary>The speed across the normal (m/s) that adds the most edge.</summary>
        public const float GrazeTo = 2f;
        /// <summary>The parting speed (m/s) of a full lift.</summary>
        public const float PartTo = 2f;

        private static AnimationCurve Line(float atZero, float atOne) => AnimationCurve.Linear(0f, atZero, 1f, atOne);

        public static GestureMapping DefaultCollision() => Make(ChannelSchemas.CollisionName,
            "Default for collisions (D6): energy from momentum; hardness from both bodies' hardness, the striker's sharpness " +
            "and the incidence; brightness from the striker's sharpness raised by the graze; pressure from the force; damping " +
            "from the striker's bluntness and softness while it presses; position from the point on the object; lift from the parting speed.",
            C.Momentum, C.Force, ForceTo, C.SlideSpeed, C.Twist, C.GrazeSpeed, C.PartSpeed,
            C.SourceHardness, C.ActorHardness, C.ActorSharpness, C.Incidence);

        public static GestureMapping DefaultTouch() => Make(ChannelSchemas.TouchName,
            "Default for touches (D6): as for collisions, with the depth in place of the force.",
            T.Momentum, T.Depth, DepthTo, T.SlideSpeed, T.Twist, T.GrazeSpeed, T.PartSpeed,
            T.SourceHardness, T.ActorHardness, T.ActorSharpness, T.Incidence);

        private static GestureMapping Make(string schema, string notes, string momentum, string hold, float holdTo,
            string slideSpeed, string twist, string graze, string part,
            string sourceHardness, string actorHardness, string actorSharpness, string incidence)
        {
            GestureMapping mapping = ScriptableObject.CreateInstance<GestureMapping>();
            mapping.name = schema == ChannelSchemas.TouchName ? "Default Touch" : "Default Collision";
            mapping.Configure(schema, notes,
                new GestureFieldMapping(GestureField.Energy, GestureCombine.Largest,
                    new GestureTerm(momentum, MomentumFrom, MomentumTo, TermScale.Logarithmic)),
                new GestureFieldMapping(GestureField.Hardness, GestureCombine.Mean,
                    new GestureTerm(sourceHardness, 0f, 1f),
                    new GestureTerm(actorHardness, 0f, 1f),
                    new GestureTerm(actorSharpness, 0f, 1f),
                    new GestureTerm(incidence, 0f, 1f)),
                new GestureFieldMapping(GestureField.Brightness, GestureCombine.Sum,
                    new GestureTerm(actorSharpness, 0f, 1f, shape: Line(0.1f, 0.9f)),
                    new GestureTerm(graze, 0f, GrazeTo, shape: Line(0f, 0.4f))),
                new GestureFieldMapping(GestureField.Pressure, GestureCombine.Largest,
                    new GestureTerm(hold, 0f, holdTo)),
                new GestureFieldMapping(GestureField.Motion, GestureCombine.Largest,
                    new GestureTerm(slideSpeed, 0f, SlideTo)),
                new GestureFieldMapping(GestureField.Twist, GestureCombine.Largest,
                    new GestureTerm(twist, -TwistTo, TwistTo)),
                new GestureFieldMapping(GestureField.Damping, GestureCombine.Mean,
                    new GestureTerm(actorSharpness, 0f, 1f, inverted: true),
                    new GestureTerm(actorHardness, 0f, 1f, inverted: true),
                    new GestureTerm(hold, 0f, holdTo)),
                new GestureFieldMapping(GestureField.PositionX, GestureCombine.Largest,
                    new GestureTerm("surface.x", -1f, 1f)),
                new GestureFieldMapping(GestureField.PositionY, GestureCombine.Largest,
                    new GestureTerm("surface.y", -1f, 1f)),
                new GestureFieldMapping(GestureField.Lift, GestureCombine.Largest,
                    new GestureTerm(part, 0f, PartTo)));
            return mapping;
        }
    }
}
