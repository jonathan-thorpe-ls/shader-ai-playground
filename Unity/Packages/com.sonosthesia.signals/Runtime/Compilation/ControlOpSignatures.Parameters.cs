namespace Sonosthesia.Signals
{
    /// <summary>
    /// The place of every named parameter in its operation's constant
    /// block: the opcode's name, then the parameter's. A signature declares
    /// its parameters with these and the executor reads with them, so a
    /// parameter moves in one place.
    /// </summary>
    public static partial class ControlOpSignatures
    {
        public const int DivideFallback = 0;

        public const int SelectThreshold = 0;

        public const int SmoothTime = 0;

        public const int AttackReleaseAttack = 0;
        public const int AttackReleaseRelease = 1;

        public const int SlewRate = 0;

        public const int DelayDelay = 0;
        public const int DelayMaximumRate = 1;

        public const int ChangeTolerance = 0;

        public const int SwitchNRest = 0;

        public const int SmoothstepEdge0 = 0;
        public const int SmoothstepEdge1 = 1;

        public const int ThresholdThreshold = 0;
        public const int ThresholdHysteresis = 1;

        public const int EaseCurve = 0;
        public const int EaseDirection = 1;

        public const int CurveSampleCount = 0;
        /// <summary>Where the values after the named parameters start.</summary>
        public const int CurveFixedCount = 1;

        public const int RampToCurve = 0;

        public const int RampFromCurve = 0;

        public const int PulseShapeRise = 0;
        public const int PulseShapeFall = 1;

        public const int QuantiseMode = 0;

        public const int PolarDegrees = 0;

        public const int CylindricalDegrees = 0;

        public const int SphericalDegrees = 0;

        public const int OscillatorPhaseB = 0;
        public const int OscillatorPhaseC = 1;

        public const int BrownianSeed = 0;
        public const int BrownianOctaves = 1;
        public const int BrownianPersistence = 2;
        public const int BrownianLacunarity = 3;

        public const int GradientWrap = 0;
        public const int GradientKeyCount = 1;
        /// <summary>Where the values after the named parameters start.</summary>
        public const int GradientFixedCount = 2;

        public const int PaletteColorCount = 0;
        /// <summary>Where the values after the named parameters start.</summary>
        public const int PaletteFixedCount = 1;

        public const int TintTintR = 0;
        public const int TintTintG = 1;
        public const int TintTintB = 2;
        public const int TintTintA = 3;

        public const int ThresholdCrossingThreshold = 0;
        public const int ThresholdCrossingHysteresis = 1;
        public const int ThresholdCrossingEdge = 2;
        public const int ThresholdCrossingPayload = 3;
        public const int ThresholdCrossingFixedValue = 4;

        public const int PeakPickThreshold = 0;
        public const int PeakPickMinimumInterval = 1;

        public const int ClockOffset = 0;

        public const int EnvelopeMode = 0;
        public const int EnvelopeOverlap = 1;
        public const int EnvelopeScale = 2;
        public const int EnvelopeAttack = 3;
        public const int EnvelopeDecay = 4;
        public const int EnvelopeSustainLevel = 5;
        public const int EnvelopeSustain = 6;
        public const int EnvelopeRelease = 7;
        public const int EnvelopeDuration = 8;
        public const int EnvelopeVoices = 9;
        public const int EnvelopeSampleCount = 10;
        /// <summary>Where the values after the named parameters start.</summary>
        public const int EnvelopeFixedCount = 11;

        public const int DecayRate = 0;
        public const int DecayMode = 1;

        public const int CounterModulo = 0;

        public const int GateDuration = 0;

        public const int RateWindow = 0;

        public const int GridTriggerMaximumPerFrame = 0;

        public const int FilterMinimum = 0;
        public const int FilterMaximum = 1;

        public const int EveryNthN = 0;
        public const int EveryNthOffset = 1;

        public const int ProbabilityProbability = 0;
        public const int ProbabilitySeed = 1;

        public const int DelayEventsDelay = 0;
        public const int DelayEventsCapacity = 1;

        public const int DispatchMode = 0;
        public const int DispatchSeed = 1;

        public const int EventGateThreshold = 0;
    }
}
