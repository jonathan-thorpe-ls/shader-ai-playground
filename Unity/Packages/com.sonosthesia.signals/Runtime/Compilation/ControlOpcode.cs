namespace Sonosthesia.Signals
{
    /// <summary>
    /// Compiled operation codes. Values are serialized; they are append-only
    /// and never reused. Ranges: 1-39 width-generic, 40-59 float,
    /// 60-79 vector, 80-89 quaternion, 90-99 colour, 100-119 kind
    /// conversion, 120-139 event to event.
    /// </summary>
    public enum ControlOpcode : ushort
    {
        None = 0,

        Constant = 1,
        Add = 2,
        Subtract = 3,
        Multiply = 4,
        Divide = 5,
        Scale = 6,
        Min = 7,
        Max = 8,
        Clamp = 9,
        Remap = 10,
        Lerp = 11,
        Select = 12,
        Smooth = 13,
        AttackRelease = 14,
        Slew = 15,
        Delay = 16,
        SampleAndHold = 17,
        Change = 18,
        SwitchN = 19,
        SelectN = 20,
        Split = 21,
        Compose = 22,

        Smoothstep = 40,
        Invert = 41,
        Abs = 42,
        Pow = 43,
        Sin = 44,
        Cos = 45,
        Threshold = 46,
        Ease = 47,
        Curve = 48,
        RampTo = 49,
        RampFrom = 50,
        PulseShape = 51,
        Fract = 52,
        Floor = 53,
        Modulo = 54,
        Quantise = 55,
        Phase = 56,

        Normalize = 60,
        Length = 61,
        Dot = 62,
        Cross = 63,
        Polar = 64,
        Cylindrical = 65,
        Spherical = 66,
        DirectionWithLength = 67,
        Oscillator = 68,
        Brownian = 69,

        FromEuler = 80,
        ToEuler = 81,
        AxisAngle = 82,
        LookRotation = 83,
        RotationMultiply = 84,
        Inverse = 85,
        Slerp = 86,
        Rotate = 87,

        FromHsv = 90,
        ToHsv = 91,
        Gradient = 92,
        Palette = 93,
        Tint = 94,
        MultiplyScalar = 95,

        ThresholdCrossing = 100,
        PeakPick = 101,
        Clock = 102,
        Envelope = 103,
        Decay = 104,
        Counter = 105,
        Toggle = 106,
        Gate = 107,
        Rate = 108,
        Hold = 109,
        GridTrigger = 110,

        Merge = 120,
        Filter = 121,
        EveryNth = 122,
        Probability = 123,
        DelayEvents = 124,
        MapPayload = 125,
        Dispatch = 126,
        EventGate = 127
    }

    public enum ControlEdge : byte
    {
        Rising = 0,
        Falling = 1,
        Both = 2
    }

    public enum ControlCrossingPayload : byte
    {
        Value = 0,
        Fixed = 1
    }

    public enum ControlEnvelopeMode : byte
    {
        Adsr = 0,
        CustomCurve = 1
    }

    public enum ControlEnvelopeOverlap : byte
    {
        Max = 0,
        Add = 1
    }

    public enum ControlEnvelopeScale : byte
    {
        None = 0,
        Payload = 1
    }

    public enum ControlDecayMode : byte
    {
        Linear = 0,
        Exponential = 1
    }

    public enum ControlDispatchMode : byte
    {
        RoundRobin = 0,
        Random = 1,
        ByPayload = 2
    }

    public enum ControlSwitchRest : byte
    {
        Hold = 0,
        Default = 1
    }

    public enum ControlGradientWrap : byte
    {
        Clamp = 0,
        Repeat = 1,
        PingPong = 2
    }
}
