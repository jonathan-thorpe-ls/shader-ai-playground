using System;

// Kept at Play. The attribute that says so is Unity's, and this assembly has no engine references.
#pragma warning disable UAL0010, UAL0013
namespace Sonosthesia.Link.Graph
{
    /// <summary>An ease (Graphs.md §8.2).</summary>
    public enum LinkEase : byte
    {
        Linear,
        InQuad,
        OutQuad,
        InOutQuad,
        InCubic,
        OutCubic,
        InOutCubic
    }

    /// <summary>How a key of a curve joins the next (Graphs.md §8.1).</summary>
    public enum LinkKeyJoin : byte
    {
        Linear,
        Step,
        Smooth
    }

    /// <summary>One key of a curve of keys (Graphs.md §8.1).</summary>
    public struct LinkKey
    {
        public float T;
        public float V;
        public float SlopeIn;
        public float SlopeOut;
        public LinkKeyJoin To;
    }

    /// <summary>How a modulator is applied to a result (Channels.md §5, Graphs.md §7.3).</summary>
    public enum LinkModulation : byte
    {
        Multiply,
        Add,
        Max,
        Min
    }

    /// <summary>The functions of the nodes, as <c>link-channels</c> works them out, in single precision.</summary>
    public static class LinkGraphMath
    {
        /// <summary>Stage times below this are no time (Graphs.md §7.7).</summary>
        public const float NoTime = 0.001f;

        public static float Stage(float t) => t < NoTime ? 0f : t;

        public static bool TryEase(string name, out LinkEase e)
        {
            switch (name)
            {
                case "linear": e = LinkEase.Linear; return true;
                case "inQuad": e = LinkEase.InQuad; return true;
                case "outQuad": e = LinkEase.OutQuad; return true;
                case "inOutQuad": e = LinkEase.InOutQuad; return true;
                case "inCubic": e = LinkEase.InCubic; return true;
                case "outCubic": e = LinkEase.OutCubic; return true;
                case "inOutCubic": e = LinkEase.InOutCubic; return true;
                default: e = default; return false;
            }
        }

        public static float Ease(LinkEase e, float u)
        {
            u = Math.Clamp(u, 0f, 1f);
            switch (e)
            {
                case LinkEase.InQuad: return u * u;
                case LinkEase.OutQuad: return 1f - (1f - u) * (1f - u);
                case LinkEase.InOutQuad:
                    if (u < 0.5f) return 2f * u * u;
                    else
                    {
                        float k = 2f - 2f * u;
                        return 1f - k * k / 2f;
                    }
                case LinkEase.InCubic: return u * u * u;
                case LinkEase.OutCubic: return 1f - (1f - u) * (1f - u) * (1f - u);
                case LinkEase.InOutCubic:
                    if (u < 0.5f) return 4f * u * u * u;
                    else
                    {
                        float k = 2f - 2f * u;
                        return 1f - k * k * k / 2f;
                    }
                default: return u;
            }
        }

        /// <summary><c>keys(t)</c> (Graphs.md §8.1); the keys are one or more, in rising <c>t</c>.</summary>
        public static float Keys(LinkKey[] k, float t)
        {
            int n = k.Length;
            if (n == 0) return 0f;
            if (t <= k[0].T) return k[0].V;
            if (t >= k[n - 1].T) return k[n - 1].V;
            for (int i = 0; i < n - 1; i++)
            {
                LinkKey a = k[i], b = k[i + 1];
                if (t < b.T)
                {
                    float h = b.T - a.T;
                    float u = (t - a.T) / h;
                    switch (a.To)
                    {
                        case LinkKeyJoin.Linear: return a.V + u * (b.V - a.V);
                        case LinkKeyJoin.Step: return a.V;
                        default:
                            float u2 = u * u, u3 = u * u * u;
                            return (2f * u3 - 3f * u2 + 1f) * a.V + (u3 - 2f * u2 + u) * h * a.SlopeOut + (-2f * u3 + 3f * u2) * b.V + (u3 - u2) * h * b.SlopeIn;
                    }
                }
            }
            return k[n - 1].V;
        }

        public static bool TryModulation(string name, out LinkModulation m)
        {
            switch (name)
            {
                case "multiply": m = LinkModulation.Multiply; return true;
                case "add": m = LinkModulation.Add; return true;
                case "max": m = LinkModulation.Max; return true;
                case "min": m = LinkModulation.Min; return true;
                default: m = default; return false;
            }
        }

        public static float Modulate(LinkModulation op, float r, float amount, float m) => op switch
        {
            LinkModulation.Multiply => r * (1f - amount + amount * m),
            LinkModulation.Add => r + amount * m,
            LinkModulation.Max => Max(r, amount * m),
            _ => Min(r, amount * m)
        };

        /// <summary>Rust's <c>f32::min</c>: a NaN gives the other.</summary>
        public static float Min(float a, float b) => float.IsNaN(a) ? b : float.IsNaN(b) ? a : a < b ? a : b;

        /// <summary>Rust's <c>f32::max</c>: a NaN gives the other.</summary>
        public static float Max(float a, float b) => float.IsNaN(a) ? b : float.IsNaN(b) ? a : a > b ? a : b;

        /// <summary>Rust's <c>f32::clamp</c>.</summary>
        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }

    /// <summary>The stages of an envelope (Graphs.md §7.7).</summary>
    public sealed class LinkStages
    {
        public float Attack;
        public LinkEase AttackEase;
        public float Decay;
        public LinkEase DecayEase;
        public float Sustain;
        public float Hold;
        public float Release;
        public LinkEase ReleaseEase;

        /// <summary>Attack, decay and sustain at an age, with the attack and decay times scaled.</summary>
        public float Ads(float age, float time)
        {
            // Every sum is cast to float: the Editor's Mono works out float sums in double, and an
            // age compared with the end of a stage must be compared as link-channels compares it.
            float a = LinkGraphMath.Stage((float)(Attack * time)), d = LinkGraphMath.Stage((float)(Decay * time));
            if (age < a) return LinkGraphMath.Ease(AttackEase, (float)(age / a));
            if (age < (float)(a + d)) return (float)(1f + (float)(Sustain - 1f) * LinkGraphMath.Ease(DecayEase, (float)((float)(age - a) / d)));
            return Sustain;
        }

        /// <summary>The whole shape of an Envelope at an age: the weight, and whether it is finished.</summary>
        public float Pulse(float age, float time, out bool done)
        {
            float a = LinkGraphMath.Stage((float)(Attack * time)), d = LinkGraphMath.Stage((float)(Decay * time)),
                h = LinkGraphMath.Stage((float)(Hold * time)), r = LinkGraphMath.Stage((float)(Release * time));
            float ad = (float)(a + d), adh = (float)(ad + h), adhr = (float)(adh + r);
            done = false;
            if (age < ad) return Ads(age, time);
            if (age < adh) return Sustain;
            if (age < adhr)
            {
                float since = (float)((float)((float)(age - a) - d) - h);
                return (float)(Sustain * (float)(1f - LinkGraphMath.Ease(ReleaseEase, (float)(since / r))));
            }
            done = true;
            return 0f;
        }
    }

    public enum LinkCurveKind : byte
    {
        Linear,
        Power,
        Smooth,
        Steps,
        Keys
    }

    /// <summary>The shape of a Curve node (Graphs.md §7.2).</summary>
    public sealed class LinkCurve
    {
        public LinkCurveKind Kind;
        /// <summary>The exponent of a power, the count of steps.</summary>
        public float Parameter;
        public LinkKey[] Keys;

        public static readonly LinkCurve Linear = new() { Kind = LinkCurveKind.Linear };

        public float Apply(float t)
        {
            switch (Kind)
            {
                case LinkCurveKind.Power: return MathF.Pow(LinkGraphMath.Max(t, 0f), Parameter);
                case LinkCurveKind.Smooth: return t * t * (3f - 2f * t);
                case LinkCurveKind.Steps: return t >= 1f ? 1f : (float)(MathF.Floor((float)(t * Parameter)) / Parameter);
                case LinkCurveKind.Keys: return LinkGraphMath.Keys(Keys, t);
                default: return t;
            }
        }
    }

    /// <summary>The step of a Quantise node (Graphs.md §7.2): a size, or the degrees of a scale.</summary>
    public sealed class LinkStep
    {
        /// <summary>The size of a step; used when <see cref="Degrees"/> is null.</summary>
        public float Size;
        public float Root;
        public float[] Degrees;

        public float Apply(float v)
        {
            if (Degrees == null)
                return Size > 0f ? (float)(MathF.Round((float)(v / Size), MidpointRounding.AwayFromZero) * Size) : v;
            if (Degrees.Length == 0) return v;
            float rel = (float)(v - Root);
            float octave = MathF.Floor((float)(rel / 12f));
            float best = float.MaxValue, bestD = float.MaxValue;
            for (int k = -1; k <= 1; k++)
            {
                float o = (float)(octave + k);
                foreach (float d in Degrees)
                {
                    float c = (float)((float)(Root + (float)(o * 12f)) + d);
                    float dist = MathF.Abs((float)(c - v));
                    if (dist < (float)(bestD - 1e-6f) || (MathF.Abs((float)(dist - bestD)) <= 1e-6f && c < best))
                    {
                        best = c;
                        bestD = dist;
                    }
                }
            }
            return best;
        }
    }
}
