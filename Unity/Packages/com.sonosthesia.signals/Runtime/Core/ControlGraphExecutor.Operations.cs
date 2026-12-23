using System;
using UnityEngine;
using P = Sonosthesia.Signals.ControlOpSignatures;

namespace Sonosthesia.Signals
{
    public sealed partial class ControlGraphExecutor
    {
        private const float Epsilon = 0.0001f;

        private Span<float> In(in ControlOp op, int port, int width) =>
            _registers.AsSpan(ControlOperand.IndexOf(_operands[op.OperandOffset + port]), width);

        private float InF(in ControlOp op, int port) =>
            _registers[ControlOperand.IndexOf(_operands[op.OperandOffset + port])];

        private int InPort(in ControlOp op, int port)
        {
            int operand = _operands[op.OperandOffset + port];
            return ControlOperand.IsEvent(operand) ? ControlOperand.IndexOf(operand) : -1;
        }

        private Span<float> Out(in ControlOp op, int port, int width) =>
            _registers.AsSpan(ControlOperand.IndexOf(_results[op.ResultOffset + port]), width);

        private ref float OutF(in ControlOp op, int port) =>
            ref _registers[ControlOperand.IndexOf(_results[op.ResultOffset + port])];

        private int OutPort(in ControlOp op, int port) => ControlOperand.IndexOf(_results[op.ResultOffset + port]);

        private float K(in ControlOp op, int index) => _constants[op.ConstantOffset + index];

        private Span<float> S(in ControlOp op, int offset, int length) => _state.AsSpan(op.StateOffset + offset, length);

        private void Execute(int index, ref ControlOp op)
        {
            int w = op.Width;
            bool reset = _step.Reset;
            float dt = _step.Integrate;

            switch ((ControlOpcode)op.Opcode)
            {
                case ControlOpcode.Constant:
                    _constants.AsSpan(op.ConstantOffset, w).CopyTo(Out(op, 0, w));
                    break;

                case ControlOpcode.Add:
                    {
                        Span<float> a = In(op, 0, w), b = In(op, 1, w), o = Out(op, 0, w);
                        for (int c = 0; c < w; c++) o[c] = a[c] + b[c];
                        break;
                    }
                case ControlOpcode.Subtract:
                    {
                        Span<float> a = In(op, 0, w), b = In(op, 1, w), o = Out(op, 0, w);
                        for (int c = 0; c < w; c++) o[c] = a[c] - b[c];
                        break;
                    }
                case ControlOpcode.Multiply:
                    {
                        Span<float> a = In(op, 0, w), b = In(op, 1, w), o = Out(op, 0, w);
                        for (int c = 0; c < w; c++) o[c] = a[c] * b[c];
                        break;
                    }
                case ControlOpcode.Divide:
                    {
                        Span<float> a = In(op, 0, w), b = In(op, 1, w), o = Out(op, 0, w);
                        float fallback = K(op, P.DivideFallback);
                        for (int c = 0; c < w; c++) o[c] = b[c] == 0f ? fallback : a[c] / b[c];
                        break;
                    }
                case ControlOpcode.Scale:
                    {
                        Span<float> a = In(op, 0, w), o = Out(op, 0, w);
                        float s = InF(op, 1);
                        for (int c = 0; c < w; c++) o[c] = a[c] * s;
                        break;
                    }
                case ControlOpcode.Min:
                    {
                        Span<float> a = In(op, 0, w), b = In(op, 1, w), o = Out(op, 0, w);
                        for (int c = 0; c < w; c++) o[c] = Mathf.Min(a[c], b[c]);
                        break;
                    }
                case ControlOpcode.Max:
                    {
                        Span<float> a = In(op, 0, w), b = In(op, 1, w), o = Out(op, 0, w);
                        for (int c = 0; c < w; c++) o[c] = Mathf.Max(a[c], b[c]);
                        break;
                    }
                case ControlOpcode.Clamp:
                    {
                        Span<float> v = In(op, 0, w), lo = In(op, 1, w), hi = In(op, 2, w), o = Out(op, 0, w);
                        for (int c = 0; c < w; c++) o[c] = Mathf.Clamp(v[c], lo[c], hi[c]);
                        break;
                    }
                case ControlOpcode.Remap:
                    {
                        Span<float> v = In(op, 0, w), inMin = In(op, 1, w), inMax = In(op, 2, w),
                            outMin = In(op, 3, w), outMax = In(op, 4, w), o = Out(op, 0, w);
                        for (int c = 0; c < w; c++)
                        {
                            float range = inMax[c] - inMin[c];
                            float t = Mathf.Abs(range) < 0.000001f ? 0f : (v[c] - inMin[c]) / range;
                            o[c] = outMin[c] + (outMax[c] - outMin[c]) * t;
                        }
                        break;
                    }
                case ControlOpcode.Lerp:
                    {
                        Span<float> a = In(op, 0, w), b = In(op, 1, w), o = Out(op, 0, w);
                        float t = Mathf.Clamp01(InF(op, 2));
                        if (op.ValueType == ControlValueType.Quaternion)
                            Nlerp(a, b, t, o);
                        else
                            for (int c = 0; c < w; c++) o[c] = a[c] + (b[c] - a[c]) * t;
                        break;
                    }
                case ControlOpcode.Select:
                    (InF(op, 2) >= K(op, P.SelectThreshold) ? In(op, 1, w) : In(op, 0, w)).CopyTo(Out(op, 0, w));
                    break;
                case ControlOpcode.Smooth:
                    {
                        Span<float> v = In(op, 0, w), s = S(op, 0, w);
                        if (reset)
                            v.CopyTo(s);
                        else if (dt > 0f)
                        {
                            float time = K(op, P.SmoothTime);
                            float alpha = time <= 0f ? 1f : 1f - Mathf.Exp(-dt / time);
                            for (int c = 0; c < w; c++) s[c] += (v[c] - s[c]) * alpha;
                        }
                        s.CopyTo(Out(op, 0, w));
                        break;
                    }
                case ControlOpcode.AttackRelease:
                    {
                        Span<float> v = In(op, 0, w), s = S(op, 0, w);
                        if (reset)
                            v.CopyTo(s);
                        else if (dt > 0f)
                        {
                            for (int c = 0; c < w; c++)
                            {
                                float time = v[c] >= s[c] ? K(op, P.AttackReleaseAttack) : K(op, P.AttackReleaseRelease);
                                float alpha = time <= 0f ? 1f : 1f - Mathf.Exp(-dt / time);
                                s[c] += (v[c] - s[c]) * alpha;
                            }
                        }
                        s.CopyTo(Out(op, 0, w));
                        break;
                    }
                case ControlOpcode.Slew:
                    {
                        Span<float> v = In(op, 0, w), s = S(op, 0, w);
                        if (reset)
                            v.CopyTo(s);
                        else if (dt > 0f)
                        {
                            float maxDelta = K(op, P.SlewRate) * dt;
                            for (int c = 0; c < w; c++) s[c] += Mathf.Clamp(v[c] - s[c], -maxDelta, maxDelta);
                        }
                        s.CopyTo(Out(op, 0, w));
                        break;
                    }
                case ControlOpcode.Delay:
                    ExecuteDelay(op, w, reset, dt);
                    break;
                case ControlOpcode.SampleAndHold:
                    {
                        Span<float> s = S(op, 0, w);
                        if (reset || EventCount(InPort(op, 1)) > 0)
                            In(op, 0, w).CopyTo(s);
                        s.CopyTo(Out(op, 0, w));
                        break;
                    }
                case ControlOpcode.Change:
                    {
                        Span<float> v = In(op, 0, w), s = S(op, 0, w);
                        ref int has = ref _intState[op.IntStateOffset];
                        if (reset || has == 0)
                        {
                            has = 1;
                            v.CopyTo(s);
                            break;
                        }
                        bool changed = false;
                        float tolerance = K(op, P.ChangeTolerance);
                        for (int c = 0; c < w; c++)
                            changed |= Mathf.Abs(v[c] - s[c]) > tolerance;
                        if (changed)
                        {
                            v.CopyTo(s);
                            if (_step.Advancing)
                                AddEvent(OutPort(op, 0), 0f, v);
                        }
                        break;
                    }
                case ControlOpcode.SwitchN:
                    {
                        Span<float> v = In(op, 0, w);
                        int n = op.Count;
                        int selected = Mathf.Clamp(Mathf.RoundToInt(InF(op, 1)), 0, n - 1);
                        bool hold = (int)K(op, P.SwitchNRest) == (int)ControlSwitchRest.Hold;
                        ReadOnlySpan<float> fallback = ControlValueTypes.Get(op.ValueType).Default;
                        for (int output = 0; output < n; output++)
                        {
                            Span<float> s = S(op, output * w, w);
                            if (reset || output == selected)
                                v.CopyTo(s);
                            if (output == selected || hold)
                                s.CopyTo(Out(op, output, w));
                            else
                                fallback.CopyTo(Out(op, output, w));
                        }
                        break;
                    }
                case ControlOpcode.SelectN:
                    {
                        int n = op.Count;
                        int selected = Mathf.Clamp(Mathf.RoundToInt(InF(op, n)), 0, n - 1);
                        In(op, selected, w).CopyTo(Out(op, 0, w));
                        break;
                    }
                case ControlOpcode.Split:
                    {
                        Span<float> v = In(op, 0, w);
                        for (int c = 0; c < w; c++) OutF(op, c) = v[c];
                        break;
                    }
                case ControlOpcode.Compose:
                    {
                        Span<float> o = Out(op, 0, w);
                        for (int c = 0; c < w; c++) o[c] = InF(op, c);
                        break;
                    }

                case ControlOpcode.Smoothstep:
                    {
                        float e0 = K(op, P.SmoothstepEdge0), e1 = K(op, P.SmoothstepEdge1);
                        float range = e1 - e0;
                        float t = Mathf.Abs(range) < 0.000001f ? (InF(op, 0) >= e1 ? 1f : 0f) : Mathf.Clamp01((InF(op, 0) - e0) / range);
                        OutF(op, 0) = t * t * (3f - 2f * t);
                        break;
                    }
                case ControlOpcode.Invert:
                    OutF(op, 0) = 1f - InF(op, 0);
                    break;
                case ControlOpcode.Abs:
                    OutF(op, 0) = Mathf.Abs(InF(op, 0));
                    break;
                case ControlOpcode.Pow:
                    OutF(op, 0) = Mathf.Pow(InF(op, 0), InF(op, 1));
                    break;
                case ControlOpcode.Sin:
                    OutF(op, 0) = Mathf.Sin(InF(op, 0));
                    break;
                case ControlOpcode.Cos:
                    OutF(op, 0) = Mathf.Cos(InF(op, 0));
                    break;
                case ControlOpcode.Threshold:
                    {
                        float v = InF(op, 0), threshold = K(op, P.ThresholdThreshold), hysteresis = K(op, P.ThresholdHysteresis);
                        ref float s = ref _state[op.StateOffset];
                        if (reset)
                            s = v >= threshold ? 1f : 0f;
                        else if (s > 0.5f)
                        {
                            if (v < threshold - hysteresis) s = 0f;
                        }
                        else if (v >= threshold + hysteresis)
                            s = 1f;
                        OutF(op, 0) = s;
                        break;
                    }
                case ControlOpcode.Ease:
                    {
                        var curve = (ControlEaseCurve)(int)K(op, P.EaseCurve);
                        OutF(op, 0) = (int)K(op, P.EaseDirection) == (int)ControlEaseDirection.Fall
                            ? (float)ControlEase.Fall(InF(op, 0), curve)
                            : (float)ControlEase.Rise(InF(op, 0), curve);
                        break;
                    }
                case ControlOpcode.Curve:
                    {
                        float low = InF(op, 1), range = InF(op, 2) - low;
                        float u = Mathf.Abs(range) < 0.000001f ? (InF(op, 0) >= low ? 1f : 0f) : Mathf.Clamp01((InF(op, 0) - low) / range);
                        int samples = (int)K(op, P.CurveSampleCount);
                        if (samples < 2)
                        {
                            OutF(op, 0) = u;
                            break;
                        }
                        int curveBase = op.ConstantOffset + P.CurveFixedCount;
                        float position = u * (samples - 1);
                        int left = (int)position;
                        OutF(op, 0) = left >= samples - 1
                            ? _constants[curveBase + samples - 1]
                            : Mathf.Lerp(_constants[curveBase + left], _constants[curveBase + left + 1], position - left);
                        break;
                    }
                case ControlOpcode.RampTo:
                    OutF(op, 0) = (float)ControlEase.RampTo(InF(op, 0), InF(op, 1), (ControlEaseCurve)(int)K(op, P.RampToCurve));
                    break;
                case ControlOpcode.RampFrom:
                    OutF(op, 0) = (float)ControlEase.RampFrom(InF(op, 0), InF(op, 1), (ControlEaseCurve)(int)K(op, P.RampFromCurve));
                    break;
                case ControlOpcode.PulseShape:
                    OutF(op, 0) = (float)ControlEase.Pulse(
                        InF(op, 0), InF(op, 1), InF(op, 2), InF(op, 3), InF(op, 4), InF(op, 5), InF(op, 6),
                        (ControlEaseCurve)(int)K(op, P.PulseShapeRise), (ControlEaseCurve)(int)K(op, P.PulseShapeFall));
                    break;
                case ControlOpcode.Fract:
                    {
                        float v = InF(op, 0);
                        OutF(op, 0) = v - Mathf.Floor(v);
                        break;
                    }
                case ControlOpcode.Floor:
                    OutF(op, 0) = Mathf.Floor(InF(op, 0));
                    break;
                case ControlOpcode.Modulo:
                    {
                        float v = InF(op, 0), divisor = InF(op, 1);
                        OutF(op, 0) = divisor == 0f ? 0f : v - divisor * Mathf.Floor(v / divisor);
                        break;
                    }
                case ControlOpcode.Quantise:
                    {
                        float v = InF(op, 0), step = InF(op, 1);
                        if (!(step > 0f))
                        {
                            OutF(op, 0) = v;
                            break;
                        }
                        float steps = v / step;
                        steps = (ControlQuantiseMode)(int)K(op, P.QuantiseMode) switch
                        {
                            ControlQuantiseMode.Round => Mathf.Floor(steps + 0.5f),
                            ControlQuantiseMode.Ceiling => Mathf.Ceil(steps),
                            _ => Mathf.Floor(steps)
                        };
                        OutF(op, 0) = steps * step;
                        break;
                    }
                case ControlOpcode.Phase:
                    {
                        double v = (double)InF(op, 0) * InF(op, 1) + InF(op, 2);
                        OutF(op, 0) = (float)(v - Math.Floor(v));
                        break;
                    }

                case ControlOpcode.Normalize:
                    {
                        Span<float> v = In(op, 0, w), o = Out(op, 0, w);
                        float length = Length(v);
                        if (length > 0.000001f)
                            for (int c = 0; c < w; c++) o[c] = v[c] / length;
                        else
                            for (int c = 0; c < w; c++) o[c] = c == w - 1 ? 1f : 0f;
                        break;
                    }
                case ControlOpcode.Length:
                    OutF(op, 0) = Length(In(op, 0, w));
                    break;
                case ControlOpcode.Dot:
                    {
                        Span<float> a = In(op, 0, w), b = In(op, 1, w);
                        float sum = 0f;
                        for (int c = 0; c < w; c++) sum += a[c] * b[c];
                        OutF(op, 0) = sum;
                        break;
                    }
                case ControlOpcode.Cross:
                    {
                        Vector3 r = Vector3.Cross(V3(In(op, 0, 3)), V3(In(op, 1, 3)));
                        W3(r, Out(op, 0, 3));
                        break;
                    }
                case ControlOpcode.Polar:
                    {
                        float angle = InF(op, 0) * (K(op, P.PolarDegrees) != 0f ? Mathf.Deg2Rad : 1f);
                        float radius = InF(op, 1);
                        Span<float> o = Out(op, 0, 2);
                        o[0] = Mathf.Cos(angle) * radius;
                        o[1] = Mathf.Sin(angle) * radius;
                        break;
                    }
                case ControlOpcode.Cylindrical:
                    {
                        float angle = InF(op, 0) * (K(op, P.CylindricalDegrees) != 0f ? Mathf.Deg2Rad : 1f);
                        float radius = InF(op, 1);
                        Span<float> o = Out(op, 0, 3);
                        o[0] = Mathf.Cos(angle) * radius;
                        o[1] = InF(op, 2);
                        o[2] = Mathf.Sin(angle) * radius;
                        break;
                    }
                case ControlOpcode.Spherical:
                    {
                        float scale = K(op, P.SphericalDegrees) != 0f ? Mathf.Deg2Rad : 1f;
                        float azimuth = InF(op, 0) * scale, elevation = InF(op, 1) * scale, radius = InF(op, 2);
                        Span<float> o = Out(op, 0, 3);
                        o[0] = Mathf.Cos(elevation) * Mathf.Cos(azimuth) * radius;
                        o[1] = Mathf.Sin(elevation) * radius;
                        o[2] = Mathf.Cos(elevation) * Mathf.Sin(azimuth) * radius;
                        break;
                    }
                case ControlOpcode.DirectionWithLength:
                    {
                        Span<float> v = In(op, 0, w), o = Out(op, 0, w);
                        float length = Length(v);
                        float target = InF(op, 1);
                        if (length > 0.000001f)
                            for (int c = 0; c < w; c++) o[c] = v[c] / length * target;
                        else
                            for (int c = 0; c < w; c++) o[c] = c == w - 1 ? target : 0f;
                        break;
                    }
                case ControlOpcode.Oscillator:
                    {
                        float t = (float)_step.Time * Mathf.Max(InF(op, 0), 0f) * Mathf.PI * 2f + InF(op, 3);
                        float scale = Mathf.Max(InF(op, 1), 0f) * Mathf.Max(InF(op, 2), 0f);
                        Span<float> o = Out(op, 0, w);
                        if (w == 2)
                        {
                            o[0] = Mathf.Sin(t) * scale;
                            o[1] = Mathf.Cos(t + K(op, P.OscillatorPhaseB)) * scale;
                        }
                        else
                        {
                            o[0] = Mathf.Sin(t) * scale;
                            o[1] = Mathf.Sin(t * 2f + K(op, P.OscillatorPhaseB)) * scale;
                            o[2] = Mathf.Cos(t + K(op, P.OscillatorPhaseC)) * scale;
                        }
                        break;
                    }
                case ControlOpcode.Brownian:
                    {
                        float strength = Mathf.Max(InF(op, 0), 0f) * Mathf.Max(InF(op, 2), 0f);
                        float x = (float)_step.Time * InF(op, 1);
                        float seed = K(op, P.BrownianSeed);
                        int octaves = Mathf.Clamp((int)K(op, P.BrownianOctaves), 1, 8);
                        float persistence = Mathf.Clamp01(K(op, P.BrownianPersistence));
                        float lacunarity = Mathf.Max(K(op, P.BrownianLacunarity), 1f);
                        Span<float> o = Out(op, 0, w);
                        o[0] = FractalNoise(x, seed, octaves, persistence, lacunarity) * strength;
                        o[1] = FractalNoise(x, seed + 17.13f, octaves, persistence, lacunarity) * strength;
                        if (w == 3)
                            o[2] = FractalNoise(x, seed + 41.71f, octaves, persistence, lacunarity) * strength;
                        break;
                    }

                case ControlOpcode.FromEuler:
                    WQ(Quaternion.Euler(V3(In(op, 0, 3))), Out(op, 0, 4));
                    break;
                case ControlOpcode.ToEuler:
                    W3(Q(In(op, 0, 4)).eulerAngles, Out(op, 0, 3));
                    break;
                case ControlOpcode.AxisAngle:
                    {
                        Vector3 axis = V3(In(op, 0, 3));
                        WQ(axis.sqrMagnitude > 0.000001f ? Quaternion.AngleAxis(InF(op, 1), axis) : Quaternion.identity, Out(op, 0, 4));
                        break;
                    }
                case ControlOpcode.LookRotation:
                    {
                        Vector3 forward = V3(In(op, 0, 3));
                        Vector3 up = V3(In(op, 1, 3));
                        WQ(forward.sqrMagnitude > 0.000001f ? Quaternion.LookRotation(forward, up) : Quaternion.identity, Out(op, 0, 4));
                        break;
                    }
                case ControlOpcode.RotationMultiply:
                    WQ(Q(In(op, 0, 4)) * Q(In(op, 1, 4)), Out(op, 0, 4));
                    break;
                case ControlOpcode.Inverse:
                    WQ(Quaternion.Inverse(Q(In(op, 0, 4))), Out(op, 0, 4));
                    break;
                case ControlOpcode.Slerp:
                    WQ(Quaternion.Slerp(Q(In(op, 0, 4)), Q(In(op, 1, 4)), Mathf.Clamp01(InF(op, 2))), Out(op, 0, 4));
                    break;
                case ControlOpcode.Rotate:
                    W3(Q(In(op, 0, 4)) * V3(In(op, 1, 3)), Out(op, 0, 3));
                    break;

                case ControlOpcode.FromHsv:
                    {
                        Color color = Color.HSVToRGB(Mathf.Repeat(InF(op, 0), 1f), Mathf.Clamp01(InF(op, 1)), Mathf.Max(0f, InF(op, 2)), true);
                        color.a = InF(op, 3);
                        WC(color, Out(op, 0, 4));
                        break;
                    }
                case ControlOpcode.ToHsv:
                    {
                        Span<float> v = In(op, 0, 4);
                        Color.RGBToHSV(new Color(v[0], v[1], v[2], v[3]), out float h, out float s, out float value);
                        float alpha = v[3];
                        OutF(op, 0) = h;
                        OutF(op, 1) = s;
                        OutF(op, 2) = value;
                        OutF(op, 3) = alpha;
                        break;
                    }
                case ControlOpcode.Gradient:
                    EvaluateGradient(op, InF(op, 0), Out(op, 0, 4));
                    break;
                case ControlOpcode.Palette:
                    EvaluatePalette(op, InF(op, 0), Out(op, 0, 4));
                    break;
                case ControlOpcode.Tint:
                    {
                        Span<float> v = In(op, 0, 4), o = Out(op, 0, 4);
                        float amount = Mathf.Clamp01(InF(op, 1));
                        for (int c = 0; c < 4; c++) o[c] = v[c] + (K(op, P.TintTintR + c) - v[c]) * amount;
                        break;
                    }
                case ControlOpcode.MultiplyScalar:
                    {
                        Span<float> v = In(op, 0, 4), o = Out(op, 0, 4);
                        float s = InF(op, 1);
                        o[0] = v[0] * s;
                        o[1] = v[1] * s;
                        o[2] = v[2] * s;
                        o[3] = v[3];
                        break;
                    }

                case ControlOpcode.ThresholdCrossing:
                    ExecuteThresholdCrossing(op, reset);
                    break;
                case ControlOpcode.PeakPick:
                    ExecutePeakPick(op, reset, dt);
                    break;
                case ControlOpcode.Clock:
                    ExecuteClock(op, reset);
                    break;
                case ControlOpcode.Envelope:
                    ExecuteEnvelope(index, op, reset);
                    break;
                case ControlOpcode.Decay:
                    ExecuteDecay(op, reset, dt);
                    break;
                case ControlOpcode.Counter:
                    {
                        ref int count = ref _intState[op.IntStateOffset];
                        if (reset) count = 0;
                        count += EventCount(InPort(op, 0));
                        int modulo = (int)K(op, P.CounterModulo);
                        if (modulo > 0) count %= modulo;
                        OutF(op, 0) = count;
                        break;
                    }
                case ControlOpcode.Toggle:
                    {
                        ref int value = ref _intState[op.IntStateOffset];
                        if (reset) value = 0;
                        value = (value + EventCount(InPort(op, 0))) & 1;
                        OutF(op, 0) = value;
                        break;
                    }
                case ControlOpcode.Gate:
                    {
                        ref double last = ref _doubleState[op.DoubleStateOffset];
                        ref int has = ref _intState[op.IntStateOffset];
                        if (reset) has = 0;
                        int port = InPort(op, 0);
                        int count = EventCount(port);
                        if (count > 0)
                        {
                            last = _step.Time + _eventTimes[port * _capacity + count - 1];
                            has = 1;
                        }
                        double elapsed = _step.Time - last;
                        OutF(op, 0) = has != 0 && elapsed >= 0 && elapsed < K(op, P.GateDuration) ? 1f : 0f;
                        break;
                    }
                case ControlOpcode.Rate:
                    ExecuteRate(op, reset);
                    break;
                case ControlOpcode.Hold:
                    {
                        Span<float> s = S(op, 0, w);
                        if (reset)
                            ControlValueTypes.Get(op.ValueType).Default.CopyTo(s);
                        int port = InPort(op, 0);
                        int count = EventCount(port);
                        if (count > 0)
                            EventPayload(port, count - 1, out _).CopyTo(s);
                        s.CopyTo(Out(op, 0, w));
                        break;
                    }
                case ControlOpcode.GridTrigger:
                    ExecuteGridTrigger(op, reset, dt);
                    break;

                case ControlOpcode.Merge:
                    {
                        int output = OutPort(op, 0);
                        for (int input = 0; input < op.Count; input++)
                        {
                            int port = InPort(op, input);
                            int count = EventCount(port);
                            for (int e = 0; e < count; e++)
                            {
                                ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                                AddEvent(output, offset, payload);
                            }
                        }
                        break;
                    }
                case ControlOpcode.Filter:
                    {
                        int port = InPort(op, 0), output = OutPort(op, 0);
                        float min = K(op, P.FilterMinimum), max = K(op, P.FilterMaximum);
                        int count = EventCount(port);
                        for (int e = 0; e < count; e++)
                        {
                            ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                            if (payload[0] >= min && payload[0] <= max)
                                AddEvent(output, offset, payload);
                        }
                        break;
                    }
                case ControlOpcode.EveryNth:
                    {
                        ref int counter = ref _intState[op.IntStateOffset];
                        if (reset) counter = 0;
                        int n = Mathf.Max(1, (int)K(op, P.EveryNthN));
                        int offsetIndex = (int)K(op, P.EveryNthOffset);
                        int port = InPort(op, 0), output = OutPort(op, 0);
                        int count = EventCount(port);
                        for (int e = 0; e < count; e++)
                        {
                            ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                            if (Modulo(counter - offsetIndex, n) == 0)
                                AddEvent(output, offset, payload);
                            counter++;
                        }
                        break;
                    }
                case ControlOpcode.Probability:
                    {
                        ref int counter = ref _intState[op.IntStateOffset];
                        if (reset) counter = 0;
                        float probability = K(op, P.ProbabilityProbability);
                        int seed = (int)K(op, P.ProbabilitySeed);
                        int port = InPort(op, 0), output = OutPort(op, 0);
                        int count = EventCount(port);
                        for (int e = 0; e < count; e++)
                        {
                            ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                            if (Random01(seed, counter++) < probability)
                                AddEvent(output, offset, payload);
                        }
                        break;
                    }
                case ControlOpcode.DelayEvents:
                    ExecuteDelayEvents(index, op, reset);
                    break;
                case ControlOpcode.MapPayload:
                    {
                        int port = InPort(op, 0), output = OutPort(op, 0);
                        Span<float> gain = In(op, 1, w), bias = In(op, 2, w);
                        Span<float> mapped = stackalloc float[w];
                        int count = EventCount(port);
                        for (int e = 0; e < count; e++)
                        {
                            ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                            for (int c = 0; c < w; c++) mapped[c] = payload[c] * gain[c] + bias[c];
                            AddEvent(output, offset, mapped);
                        }
                        break;
                    }
                case ControlOpcode.Dispatch:
                    {
                        ref int position = ref _intState[op.IntStateOffset];
                        ref int draws = ref _intState[op.IntStateOffset + 1];
                        if (reset)
                        {
                            position = 0;
                            draws = 0;
                        }
                        int n = op.Count;
                        var mode = (ControlDispatchMode)(int)K(op, P.DispatchMode);
                        int seed = (int)K(op, P.DispatchSeed);
                        int port = InPort(op, 0);
                        int count = EventCount(port);
                        for (int e = 0; e < count; e++)
                        {
                            ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                            int target;
                            switch (mode)
                            {
                                case ControlDispatchMode.Random:
                                    target = Mathf.Min(n - 1, (int)(Random01(seed, draws++) * n));
                                    break;
                                case ControlDispatchMode.ByPayload:
                                    target = Mathf.Clamp(Mathf.FloorToInt(payload[0]), 0, n - 1);
                                    break;
                                default:
                                    target = position;
                                    position = (position + 1) % n;
                                    break;
                            }
                            AddEvent(OutPort(op, target), offset, payload);
                        }
                        break;
                    }
                case ControlOpcode.EventGate:
                    {
                        if (!(InF(op, 1) >= K(op, P.EventGateThreshold)))
                            break;
                        int port = InPort(op, 0), output = OutPort(op, 0);
                        int count = EventCount(port);
                        for (int e = 0; e < count; e++)
                        {
                            ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                            AddEvent(output, offset, payload);
                        }
                        break;
                    }
                default:
                    throw new InvalidOperationException($"Unsupported control opcode {op.Opcode}.");
            }
        }

        // ---- Stateful helpers ---------------------------------------------

        private void ExecuteDelay(in ControlOp op, int w, bool reset, float dt)
        {
            int capacity = op.DoubleStateCount;
            ref int write = ref _intState[op.IntStateOffset];
            ref int count = ref _intState[op.IntStateOffset + 1];
            Span<float> v = In(op, 0, w);
            double now = _step.Time;
            if (reset)
            {
                // Fill with the current value: one entry is enough, older targets clamp to it.
                write = 0;
                count = 0;
            }
            if (reset || dt > 0f)
            {
                _doubleState[op.DoubleStateOffset + write] = now;
                v.CopyTo(S(op, write * w, w));
                write = (write + 1) % capacity;
                count = Math.Min(count + 1, capacity);
            }

            double target = now - K(op, P.DelayDelay);
            Span<float> o = Out(op, 0, w);
            int newest = Modulo(write - 1, capacity);
            int oldest = Modulo(write - count, capacity);
            if (target >= _doubleState[op.DoubleStateOffset + newest])
            {
                S(op, newest * w, w).CopyTo(o);
                return;
            }
            int later = newest;
            for (int step = 1; step < count; step++)
            {
                int entry = Modulo(newest - step, capacity);
                double time = _doubleState[op.DoubleStateOffset + entry];
                if (time <= target)
                {
                    double laterTime = _doubleState[op.DoubleStateOffset + later];
                    float t = laterTime > time ? (float)((target - time) / (laterTime - time)) : 0f;
                    Span<float> a = S(op, entry * w, w), b = S(op, later * w, w);
                    if (op.ValueType == ControlValueType.Quaternion)
                        Nlerp(a, b, t, o);
                    else
                        for (int c = 0; c < w; c++) o[c] = a[c] + (b[c] - a[c]) * t;
                    return;
                }
                later = entry;
            }
            S(op, oldest * w, w).CopyTo(o);
        }

        private void ExecuteThresholdCrossing(in ControlOp op, bool reset)
        {
            float v = InF(op, 0), threshold = K(op, P.ThresholdCrossingThreshold), hysteresis = K(op, P.ThresholdCrossingHysteresis);
            var edge = (ControlEdge)(int)K(op, P.ThresholdCrossingEdge);
            bool fixedPayload = (int)K(op, P.ThresholdCrossingPayload) == (int)ControlCrossingPayload.Fixed;
            ref int state = ref _intState[op.IntStateOffset]; // 0 unknown, 1 low, 2 high
            if (reset || state == 0)
            {
                state = v >= threshold ? 2 : 1;
                return;
            }
            bool rose = false, fell = false;
            if (state == 2 && v < threshold - hysteresis)
            {
                state = 1;
                fell = true;
            }
            else if (state == 1 && v >= threshold + hysteresis)
            {
                state = 2;
                rose = true;
            }
            if (!_step.Advancing)
                return;
            if ((rose && edge != ControlEdge.Falling) || (fell && edge != ControlEdge.Rising))
                AddEvent(OutPort(op, 0), 0f, fixedPayload ? K(op, P.ThresholdCrossingFixedValue) : v);
        }

        private void ExecutePeakPick(in ControlOp op, bool reset, float dt)
        {
            float v = InF(op, 0);
            ref float previous = ref _state[op.StateOffset];
            ref float beforePrevious = ref _state[op.StateOffset + 1];
            ref double lastPeak = ref _doubleState[op.DoubleStateOffset];
            ref int samples = ref _intState[op.IntStateOffset];
            if (reset)
            {
                previous = v;
                beforePrevious = v;
                lastPeak = double.NegativeInfinity;
                samples = 1;
                return;
            }
            if (!_step.Advancing)
                return;
            double peakTime = _step.Time - dt;
            if (samples >= 2
                && previous > beforePrevious
                && previous >= v
                && previous >= K(op, P.PeakPickThreshold)
                && peakTime - lastPeak >= K(op, P.PeakPickMinimumInterval))
            {
                AddEvent(OutPort(op, 0), -dt, previous);
                lastPeak = peakTime;
            }
            beforePrevious = previous;
            previous = v;
            samples = Math.Min(samples + 1, 2);
        }

        private void ExecuteClock(in ControlOp op, bool reset)
        {
            ref double previous = ref _doubleState[op.DoubleStateOffset];
            ref int initialized = ref _intState[op.IntStateOffset];
            double now = _step.Time;
            float interval = InF(op, 0);
            double offset = K(op, P.ClockOffset);
            int output = OutPort(op, 0);
            if (interval > 0.000001f)
            {
                if (reset || initialized == 0)
                {
                    double k = Math.Round((now - offset) / interval);
                    if (Math.Abs(k * interval + offset - now) < 1e-6)
                        AddEvent(output, 0f, (float)k);
                }
                else if (_step.Advancing)
                {
                    long first = (long)Math.Floor((previous - offset) / interval + 1e-9) + 1;
                    long last = (long)Math.Floor((now - offset) / interval + 1e-9);
                    long end = Math.Min(last, first + _capacity);
                    for (long k = first; k <= end; k++)
                        AddEvent(output, (float)(k * interval + offset - now), k);
                }
            }
            previous = now;
            initialized = 1;
        }

        /// <summary>
        /// One event per multiple of Division the position crossed since the
        /// previous frame, placed within the frame by linear interpolation.
        /// Nothing on a reset, when the position did not advance, or when
        /// the frame crossed more grid lines than Maximum Per Frame (a jump).
        /// </summary>
        private void ExecuteGridTrigger(in ControlOp op, bool reset, float dt)
        {
            ref double previous = ref _doubleState[op.DoubleStateOffset];
            ref int initialized = ref _intState[op.IntStateOffset];
            double position = InF(op, 0);
            double division = InF(op, 1);
            double offset = InF(op, 2);
            if (!reset && initialized != 0 && dt > 0f && division > 0.000001 && position > previous)
            {
                // Grid line k is at k * division + offset; those in (previous, position] fire.
                double first = Math.Floor((previous - offset) / division) + 1.0;
                double last = Math.Floor((position - offset) / division);
                double crossed = last - first + 1.0;
                if (crossed >= 1.0 && crossed <= (int)K(op, P.GridTriggerMaximumPerFrame))
                {
                    int output = OutPort(op, 0);
                    double span = position - previous;
                    for (double k = first; k <= last; k += 1.0)
                    {
                        double fraction = (k * division + offset - previous) / span;
                        fraction = fraction < 0 ? 0 : fraction > 1 ? 1 : fraction;
                        AddEvent(output, (float)(-dt * (1.0 - fraction)), (float)k);
                    }
                }
            }
            if (!double.IsNaN(position))
                previous = position;
            initialized = 1;
        }

        private void ExecuteEnvelope(int index, in ControlOp op, bool reset)
        {
            int voices = op.DoubleStateCount;
            int triggerBase = op.DoubleStateOffset;
            int scaleBase = op.StateOffset;
            ReadOnlySpan<float> parameters = _constants.AsSpan(op.ConstantOffset, op.ConstantCount);
            float length = P.EnvelopeLength(parameters);
            double now = _step.Time;

            if (reset)
            {
                for (int voice = 0; voice < voices; voice++)
                    _doubleState[triggerBase + voice] = double.NegativeInfinity;
            }

            // Retire finished voices.
            for (int voice = 0; voice < voices; voice++)
            {
                double elapsed = now - _doubleState[triggerBase + voice];
                if (elapsed >= length)
                    _doubleState[triggerBase + voice] = double.NegativeInfinity;
            }

            bool scaleByPayload = (int)parameters[P.EnvelopeScale] == (int)ControlEnvelopeScale.Payload;
            int port = InPort(op, 0);
            int count = EventCount(port);
            for (int e = 0; e < count; e++)
            {
                ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                int target = -1;
                int oldest = 0;
                for (int voice = 0; voice < voices; voice++)
                {
                    double trigger = _doubleState[triggerBase + voice];
                    if (double.IsNegativeInfinity(trigger))
                    {
                        target = voice;
                        break;
                    }
                    if (trigger < _doubleState[triggerBase + oldest])
                        oldest = voice;
                }
                if (target < 0)
                {
                    target = oldest;
                    _counters[index]++;
                }
                float scale = scaleByPayload ? payload[0] : 1f;
                _doubleState[triggerBase + target] = now + offset;
                _state[scaleBase + target] = float.IsFinite(scale) ? Mathf.Max(0f, scale) : 0f;
            }

            bool add = (int)parameters[P.EnvelopeOverlap] == (int)ControlEnvelopeOverlap.Add;
            float merged = 0f;
            int active = 0;
            for (int voice = 0; voice < voices; voice++)
            {
                double trigger = _doubleState[triggerBase + voice];
                if (double.IsNegativeInfinity(trigger))
                    continue;
                double elapsed = now - trigger;
                if (elapsed < 0 || elapsed >= length)
                    continue;
                float value = EnvelopeValue(parameters, (float)elapsed) * _state[scaleBase + voice];
                merged = add ? merged + value : Mathf.Max(merged, value);
                active++;
            }
            _activity[index] = active;
            OutF(op, 0) = merged;
        }

        private static float EnvelopeValue(ReadOnlySpan<float> parameters, float elapsed)
        {
            if ((int)parameters[P.EnvelopeMode] == (int)ControlEnvelopeMode.CustomCurve)
            {
                int samples = (int)parameters[P.EnvelopeSampleCount];
                float duration = parameters[P.EnvelopeDuration];
                if (samples < 1 || duration <= 0f)
                    return 0f;
                ReadOnlySpan<float> curve = parameters.Slice(P.EnvelopeFixedCount, samples);
                if (samples == 1)
                    return curve[0];
                float position = Mathf.Clamp01(elapsed / duration) * (samples - 1);
                int left = (int)position;
                if (left >= samples - 1)
                    return curve[samples - 1];
                return Mathf.Lerp(curve[left], curve[left + 1], position - left);
            }

            float attack = parameters[P.EnvelopeAttack];
            float decay = parameters[P.EnvelopeDecay];
            float level = parameters[P.EnvelopeSustainLevel];
            float sustain = parameters[P.EnvelopeSustain];
            float release = parameters[P.EnvelopeRelease];
            if (attack > 0f && elapsed < attack)
                return elapsed / attack;
            elapsed -= attack;
            if (decay > 0f && elapsed < decay)
                return Mathf.Lerp(1f, level, elapsed / decay);
            elapsed -= decay;
            if (elapsed < sustain)
                return level;
            elapsed -= sustain;
            if (release > 0f && elapsed < release)
                return level * (1f - elapsed / release);
            return 0f;
        }

        private void ExecuteDecay(in ControlOp op, bool reset, float dt)
        {
            ref float value = ref _state[op.StateOffset];
            float rate = K(op, P.DecayRate);
            bool exponential = (int)K(op, P.DecayMode) == (int)ControlDecayMode.Exponential;
            if (reset)
                value = 0f;
            else if (dt > 0f)
                value = DecayBy(value, rate, dt, exponential);
            int port = InPort(op, 0);
            int count = EventCount(port);
            for (int e = 0; e < count; e++)
            {
                ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                value = DecayBy(payload[0], rate, Mathf.Max(0f, -offset), exponential);
            }
            OutF(op, 0) = value;
        }

        private static float DecayBy(float value, float rate, float seconds, bool exponential)
        {
            if (seconds <= 0f)
                return value;
            return exponential
                ? value * Mathf.Exp(-rate * seconds)
                : value > 0f ? Mathf.Max(0f, value - rate * seconds) : Mathf.Min(0f, value + rate * seconds);
        }

        private void ExecuteRate(in ControlOp op, bool reset)
        {
            int capacity = op.DoubleStateCount;
            ref int write = ref _intState[op.IntStateOffset];
            ref int count = ref _intState[op.IntStateOffset + 1];
            if (reset)
            {
                write = 0;
                count = 0;
            }
            int port = InPort(op, 0);
            int events = EventCount(port);
            for (int e = 0; e < events; e++)
            {
                EventPayload(port, e, out float offset);
                _doubleState[op.DoubleStateOffset + write] = _step.Time + offset;
                write = (write + 1) % capacity;
                count = Math.Min(count + 1, capacity);
            }
            float window = K(op, P.RateWindow);
            double from = _step.Time - window;
            int inside = 0;
            for (int entry = 0; entry < count; entry++)
            {
                double time = _doubleState[op.DoubleStateOffset + Modulo(write - 1 - entry, capacity)];
                if (time > from && time <= _step.Time)
                    inside++;
            }
            OutF(op, 0) = inside / window;
        }

        private void ExecuteDelayEvents(int index, in ControlOp op, bool reset)
        {
            int w = op.Width;
            int capacity = op.DoubleStateCount;
            ref int pending = ref _intState[op.IntStateOffset];
            if (reset)
                pending = 0;
            double now = _step.Time;
            float delay = K(op, P.DelayEventsDelay);

            int port = InPort(op, 0);
            int count = EventCount(port);
            for (int e = 0; e < count; e++)
            {
                ReadOnlySpan<float> payload = EventPayload(port, e, out float offset);
                if (pending == capacity)
                {
                    _counters[index]++;
                    continue;
                }
                _doubleState[op.DoubleStateOffset + pending] = now + offset + delay;
                payload.CopyTo(S(op, pending * w, w));
                pending++;
            }

            int output = OutPort(op, 0);
            int kept = 0;
            for (int entry = 0; entry < pending; entry++)
            {
                double fire = _doubleState[op.DoubleStateOffset + entry];
                if (fire <= now)
                {
                    AddEvent(output, (float)(fire - now), S(op, entry * w, w));
                    continue;
                }
                if (kept != entry)
                {
                    _doubleState[op.DoubleStateOffset + kept] = fire;
                    S(op, entry * w, w).CopyTo(S(op, kept * w, w));
                }
                kept++;
            }
            pending = kept;
            _activity[index] = pending;
        }

        // ---- Colour helpers -----------------------------------------------

        private void EvaluateGradient(in ControlOp op, float time, Span<float> output)
        {
            var wrap = (ControlGradientWrap)(int)K(op, P.GradientWrap);
            int keys = (int)K(op, P.GradientKeyCount);
            int keyBase = op.ConstantOffset + P.GradientFixedCount;
            if (keys == 0)
            {
                output.Clear();
                return;
            }
            time = wrap switch
            {
                ControlGradientWrap.Repeat => Mathf.Repeat(time, 1f),
                ControlGradientWrap.PingPong => Mathf.PingPong(time, 1f),
                _ => Mathf.Clamp01(time)
            };
            int right = 0;
            while (right < keys && _constants[keyBase + right * 5] < time)
                right++;
            if (right == 0 || right == keys)
            {
                int key = right == 0 ? 0 : keys - 1;
                _constants.AsSpan(keyBase + key * 5 + 1, 4).CopyTo(output);
                return;
            }
            int left = right - 1;
            float leftTime = _constants[keyBase + left * 5];
            float rightTime = _constants[keyBase + right * 5];
            float t = Mathf.Clamp01((time - leftTime) / Mathf.Max(rightTime - leftTime, 0.000001f));
            for (int c = 0; c < 4; c++)
            {
                float a = _constants[keyBase + left * 5 + 1 + c];
                float b = _constants[keyBase + right * 5 + 1 + c];
                output[c] = a + (b - a) * t;
            }
        }

        private void EvaluatePalette(in ControlOp op, float time, Span<float> output)
        {
            int colors = (int)K(op, P.PaletteColorCount);
            int colorBase = op.ConstantOffset + P.PaletteFixedCount;
            if (colors == 0)
            {
                output.Clear();
                return;
            }
            float scaled = Mathf.Repeat(time, 1f) * (colors - 1);
            int index = Mathf.Min((int)scaled, colors - 1);
            int next = Mathf.Min(index + 1, colors - 1);
            float t = scaled - index;
            for (int c = 0; c < 4; c++)
            {
                float a = _constants[colorBase + index * 4 + c];
                float b = _constants[colorBase + next * 4 + c];
                output[c] = a + (b - a) * t;
            }
        }

        // ---- Math helpers ---------------------------------------------------

        private static int Modulo(int value, int modulus)
        {
            int result = value % modulus;
            return result < 0 ? result + modulus : result;
        }

        /// <summary>Deterministic hash of (seed, counter) to [0, 1).</summary>
        internal static float Random01(int seed, int counter)
        {
            uint h = unchecked((uint)seed * 0x9E3779B1u ^ (uint)counter * 0x85EBCA77u);
            h ^= h >> 15;
            h = unchecked(h * 0x2C1B3C6Du);
            h ^= h >> 12;
            h = unchecked(h * 0x297A2D39u);
            h ^= h >> 15;
            return (h >> 8) * (1f / 16777216f);
        }

        private static float Length(ReadOnlySpan<float> value)
        {
            float sum = 0f;
            for (int c = 0; c < value.Length; c++) sum += value[c] * value[c];
            return Mathf.Sqrt(sum);
        }

        private static void Nlerp(ReadOnlySpan<float> a, ReadOnlySpan<float> b, float t, Span<float> output)
        {
            float dot = 0f;
            for (int c = 0; c < 4; c++) dot += a[c] * b[c];
            float sign = dot < 0f ? -1f : 1f;
            for (int c = 0; c < 4; c++) output[c] = a[c] + (b[c] * sign - a[c]) * t;
            float length = Length(output);
            if (length > 0.000001f)
                for (int c = 0; c < 4; c++) output[c] /= length;
            else
            {
                output[0] = output[1] = output[2] = 0f;
                output[3] = 1f;
            }
        }

        private static Vector3 V3(ReadOnlySpan<float> v) => new(v[0], v[1], v[2]);

        private static Quaternion Q(ReadOnlySpan<float> v)
        {
            float lengthSquared = v[0] * v[0] + v[1] * v[1] + v[2] * v[2] + v[3] * v[3];
            if (lengthSquared < 0.000001f)
                return Quaternion.identity;
            float inverse = 1f / Mathf.Sqrt(lengthSquared);
            return new Quaternion(v[0] * inverse, v[1] * inverse, v[2] * inverse, v[3] * inverse);
        }

        private static void W3(Vector3 value, Span<float> output)
        {
            output[0] = value.x;
            output[1] = value.y;
            output[2] = value.z;
        }

        private static void WQ(Quaternion value, Span<float> output)
        {
            output[0] = value.x;
            output[1] = value.y;
            output[2] = value.z;
            output[3] = value.w;
        }

        private static void WC(Color value, Span<float> output)
        {
            output[0] = value.r;
            output[1] = value.g;
            output[2] = value.b;
            output[3] = value.a;
        }

        private static float FractalNoise(float x, float seed, int octaves, float persistence, float lacunarity)
        {
            float amplitude = 1f, frequency = 1f, sum = 0f, normalization = 0f;
            for (int octave = 0; octave < octaves; octave++)
            {
                sum += Noise1D(x * frequency, seed + octave * 9.37f) * amplitude;
                normalization += amplitude;
                amplitude *= persistence;
                frequency *= lacunarity;
            }
            return normalization > 0f ? sum / normalization : 0f;
        }

        private static float Noise1D(float x, float seed)
        {
            float left = Mathf.Floor(x);
            float amount = Mathf.SmoothStep(0f, 1f, x - left);
            return Mathf.Lerp(Hash(left + seed), Hash(left + 1f + seed), amount);
        }

        private static float Hash(float value)
        {
            float result = Mathf.Sin(value * 12.9898f + 78.233f) * 43758.5453f;
            return (result - Mathf.Floor(result)) * 2f - 1f;
        }
    }
}
