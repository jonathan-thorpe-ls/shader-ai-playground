using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels
{
    public enum SmoothMethod
    {
        /// <summary>The adaptive low-pass filter of Casiez, Roussel and Vogel (2012): smooth when still, quick when moving.</summary>
        OneEuro,
        /// <summary>An exponential filter with one time constant in seconds.</summary>
        TimeConstant,
    }

    /// <summary>
    /// Filters the changing fields named in <see cref="Fields"/>, per component, for each stream of
    /// its input, and copies the rest by name and type (Design §9.2, plan §5.4). Each filter starts
    /// at the stream's first value, integrates with the hub's time step and holds on a frame with
    /// no time; a second stream on the same strand starts from its own values.
    /// <para>
    /// The One Euro filter follows the reference implementation of its authors, Géry Casiez,
    /// Nicolas Roussel and Daniel Vogel, "1€ Filter: A Simple Speed-based Low-pass Filter for
    /// Noisy Input in Interactive Systems", CHI 2012 (github.com/casiez/OneEuroFilter, BSD 3-Clause,
    /// javascript/OneEuroFilter.js, linked from gery.casiez.net/1euro): a low-pass filter of
    /// smoothing factor alpha = 1 / (1 + tau / dt), tau = 1 / (2 pi cutoff); the derivative is taken
    /// from the previous filtered value and filtered at <see cref="DerivativeCutoff"/>; the cutoff is
    /// <see cref="MinimumCutoff"/> + <see cref="Beta"/> × |derivative|. The code here is written
    /// from that description, not copied.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Channel Smooth")]
    public sealed class ChannelSmooth : FollowOperation
    {
        private struct Filtered
        {
            public ChannelFieldHandle Output;
            public int Source;   // offset in the input row
            public int State;    // offset in a slot's state
        }

        [Tooltip("The channel read.")]
        [SerializeField] private string input = "input";

        [Tooltip("The channel written: a row of the same hub, written by this operation only.")]
        [SerializeField] private string output = "output";

        [Tooltip("The changing fields filtered: each is read from the input field of the same name and type. Others are copied.")]
        [SerializeField] private List<string> fields = new() { "position" };

        [Tooltip("One Euro: smooth when still, quick when moving. Time Constant: an exponential filter.")]
        [SerializeField] private SmoothMethod method = SmoothMethod.OneEuro;

        [Tooltip("One Euro: the cutoff in hertz when the value is still. Lower is smoother.")]
        [Min(0.0001f)] [SerializeField] private float minimumCutoff = 1f;

        [Tooltip("One Euro: how much the cutoff rises with speed. Higher follows fast moves more closely.")]
        [Min(0f)] [SerializeField] private float beta;

        [Tooltip("One Euro: the cutoff in hertz of the filter on the speed.")]
        [Min(0.0001f)] [SerializeField] private float derivativeCutoff = 1f;

        [Tooltip("Time Constant: seconds to cover about 63% of a step.")]
        [Min(0f)] [SerializeField] private float timeConstant = 0.1f;

        private Filtered[] _filtered = Array.Empty<Filtered>();
        [NonSerialized] private int _stateWidth;     // components filtered per stream
        [NonSerialized] private float[] _value = Array.Empty<float>();
        [NonSerialized] private float[] _speed = Array.Empty<float>();
        [NonSerialized] private double[] _last = Array.Empty<double>();

        public string Input => input;
        public string Output => output;
        public IReadOnlyList<string> Fields => fields;
        public SmoothMethod Method => method;
        public float MinimumCutoff => minimumCutoff;
        public float Beta => beta;
        public float DerivativeCutoff => derivativeCutoff;
        public float TimeConstantSeconds => timeConstant;

        /// <summary>Sets a One Euro filter; for builders and tests.</summary>
        public void ConfigureOneEuro(string inputChannel, string outputChannel, float minCutoff, float speedBeta,
            float speedCutoff = 1f, params string[] filteredFields)
        {
            Set(inputChannel, outputChannel, SmoothMethod.OneEuro, filteredFields);
            minimumCutoff = Mathf.Max(0.0001f, minCutoff);
            beta = Mathf.Max(0f, speedBeta);
            derivativeCutoff = Mathf.Max(0.0001f, speedCutoff);
            MarkChanged();
        }

        /// <summary>Sets an exponential filter; for builders and tests.</summary>
        public void ConfigureTimeConstant(string inputChannel, string outputChannel, float seconds, params string[] filteredFields)
        {
            Set(inputChannel, outputChannel, SmoothMethod.TimeConstant, filteredFields);
            timeConstant = Mathf.Max(0f, seconds);
            MarkChanged();
        }

        private void Set(string inputChannel, string outputChannel, SmoothMethod smoothMethod, string[] filteredFields)
        {
            input = inputChannel;
            output = outputChannel;
            method = smoothMethod;
            fields = new List<string>(filteredFields ?? Array.Empty<string>());
        }

        protected override void DeclareChannels(List<string> inputs, List<string> outputs)
        {
            inputs.Add(input);
            outputs.Add(output);
        }

        // ---------------------------------------------------------------- configuration

        protected override void OnConfigureFollow(List<string> problems)
        {
            ChannelSchema source = GetInput(0).Schema;
            ChannelSchema destination = GetOutput(0).Schema;
            List<Filtered> list = new();
            int width = 0;
            HashSet<string> seen = new();
            foreach (string entry in fields)
            {
                string name = entry?.Trim();
                if (string.IsNullOrEmpty(name) || !seen.Add(name)) continue;
                if (!destination.TryGetHandle(name, out ChannelFieldHandle to))
                {
                    problems.Add($"The field '{name}' is not in the output schema '{destination.Name}'.");
                    continue;
                }
                if (to.Type == ChannelFieldType.Quaternion)
                {
                    problems.Add($"The field '{name}' is a quaternion: quaternions are not filtered yet; it is copied.");
                    continue;
                }
                if (to.Type == ChannelFieldType.Id)
                {
                    problems.Add($"The field '{name}' is an id: an id is not filtered; it is copied.");
                    continue;
                }
                if (to.Mode != ChannelFieldMode.Changing)
                {
                    problems.Add($"The field '{name}' is {to.Mode.ToString().ToLowerInvariant()}; only a changing field is filtered.");
                    continue;
                }
                if (!source.TryGetHandle(name, to.Type, out ChannelFieldHandle from))
                {
                    problems.Add($"The input schema '{source.Name}' has no {to.Type.TextName()} field '{name}' to filter.");
                    continue;
                }
                ExcludeFromCopy(0, to);
                list.Add(new Filtered { Output = to, Source = from.Offset, State = width });
                width += to.Width;
            }
            _filtered = list.ToArray();
            _stateWidth = width;
            Size(SlotCapacity);
        }

        protected override void OnSlotCapacityChanged(int capacity) => Size(capacity);

        private void Size(int slots)
        {
            if (_last.Length < slots)
                Array.Resize(ref _last, slots);
            if (_value.Length < slots * _stateWidth)
            {
                Array.Resize(ref _value, slots * _stateWidth);
                Array.Resize(ref _speed, slots * _stateWidth);
            }
        }

        // ---------------------------------------------------------------- filtering

        private static float Alpha(double dt, double cutoff)
        {
            double tau = 1.0 / (2.0 * Math.PI * cutoff);
            return (float)(1.0 / (1.0 + tau / dt));
        }

        /// <summary>One step of the filter for one component; <paramref name="dt"/> is greater than 0.</summary>
        private float Filter(float x, ref float value, ref float speed, double dt)
        {
            if (method == SmoothMethod.TimeConstant)
            {
                float a = timeConstant > 0 ? (float)(1.0 - Math.Exp(-dt / timeConstant)) : 1f;
                value += a * (x - value);
                return value;
            }
            float raw = (float)((x - value) / dt);
            speed += Alpha(dt, derivativeCutoff) * (raw - speed);
            float alpha = Alpha(dt, minimumCutoff + beta * Math.Abs(speed));
            value += alpha * (x - value);
            return value;
        }

        protected override void OnFollowBegin(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            base.OnFollowBegin(slot, stream, writer, id);
            _last[slot] = BeginTimeOf(slot);
            int state = slot * _stateWidth;
            ReadOnlySpan<float> values = stream.Values;
            foreach (Filtered f in _filtered)
            {
                for (int c = 0; c < f.Output.Width; c++)
                {
                    _value[state + f.State + c] = values[f.Source + c];
                    _speed[state + f.State + c] = 0f;
                }
                writer.Set(id, f.Output, _value.AsSpan(state + f.State, f.Output.Width));
            }
        }

        protected override void OnFollowUpdate(int slot, in StreamView stream, in ChannelWriter writer, StreamId id, double time)
        {
            base.OnFollowUpdate(slot, stream, writer, id, time);
            double dt = time - _last[slot];
            if (!stream.IsValid || !(dt > 0)) return; // in the tail with no input, or no time: hold
            _last[slot] = time;
            int state = slot * _stateWidth;
            ReadOnlySpan<float> values = stream.Values;
            foreach (Filtered f in _filtered)
            {
                for (int c = 0; c < f.Output.Width; c++)
                {
                    int k = state + f.State + c;
                    Filter(values[f.Source + c], ref _value[k], ref _speed[k], dt);
                }
                writer.Set(id, f.Output, _value.AsSpan(state + f.State, f.Output.Width));
            }
        }
    }
}
