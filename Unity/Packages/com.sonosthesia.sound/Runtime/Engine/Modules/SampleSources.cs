// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and D8, M9). Grains of a recording under a
// window, a moment held for as long as wanted: C. Roads, "Microsound", MIT Press, 2001.

using Sonosthesia.Sound.Dsp;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>A sample tuned to the note. Cells: start, key follow, sample, loop.</summary>
    unsafe struct SampleModule : ISourceModule
    {
        /// <summary>The fade in when the start is not the sample's own.</summary>
        const float EntrySeconds = 0.002f;

        float* _kernel;
        SampleDescriptor _sample;
        double _at;
        float _stepFrom, _stepTo, _levelFrom, _levelTo, _entry, _entryStep, _cycle;
        bool _looped, _over;

        public void Init(float* lines, float sampleRate)
        {
            _kernel = WavetableKernel.Table;
            _entryStep = 1f / (EntrySeconds * sampleRate);
        }

        public void Reset(uint seed) => _over = false;

        public void Begin(in ModuleContext c)
        {
            if (c.fresh)
            {
                _sample = c.Sample(c.Choice(2));
                _looped = _sample.IsLooped && c.Choice(3) == 0;
                _over = _sample.IsEmpty;
                if (_over) return;
                float start = c.To(0);
                _at = start * (double)(_sample.frames - 1);
                _entry = start > 0f ? 0f : 1f;
                _cycle = _sample.sampleRate / _sample.rootHz;
            }
            if (_over) return;
            float follow = c.To(1), hz = _sample.rootHz * math.exp2(follow * math.log2(math.max(c.hz, 1f) / _sample.rootHz));
            float step = math.min(_sample.Step(hz, c.sampleRate), MaxStep);
            float level = SampleDescriptor.LevelFor(step, c.sampleRate) + TableVoices.CrossLevels(c, hz, 0.5f * c.sampleRate);
            _stepFrom = c.fresh ? step : _stepTo;
            _stepTo = step;
            _levelFrom = c.fresh ? level : math.max(_levelTo, level);
            _levelTo = level;
        }

        /// <summary>As fast as the last level can be read.</summary>
        public const float MaxStep = 1 << (SampleDescriptor.LevelCount - 1);

        public void Process(in ModuleContext c, float* mod, float* output, int step, int n)
        {
            float cross = c.modFrom, crossSlope = c.modTo - c.modFrom;
            double length = _looped ? _sample.frames - _sample.loopStart : 0.0;
            for (int s = 0; s < n; s++)
            {
                if (_over)
                {
                    output[s] = 0f;
                    continue;
                }
                float ramp = (step + s + 1) * ModuleContext.InvBlock;
                double at = _at;
                if (mod != null) at += mod[s] * (cross + crossSlope * ramp) * _cycle;
                if (_looped)
                {
                    if (at >= _sample.frames) at -= length * math.floor((at - _sample.loopStart) / length);
                }
                else if (at > _sample.frames) at = _sample.frames;
                at = math.max(at, 0.0);
                int level = SampleDescriptor.Split(_levelFrom + (_levelTo - _levelFrom) * ramp, out float upper);
                double scaled = at / (1 << level);
                float y = SampleDescriptor.Read12(_sample.Level(level), scaled, _kernel);
                if (upper > 0f) y += (SampleDescriptor.Read12(_sample.Level(level + 1), 0.5 * scaled, _kernel) - y) * upper;
                output[s] = y * _entry;
                _entry = math.min(1f, _entry + _entryStep);
                _at += _stepFrom + (_stepTo - _stepFrom) * ramp;
                if (_at < _sample.frames) continue;
                if (_looped) _at -= length * math.floor((_at - _sample.loopStart) / length);
                else _over = true;
            }
        }
    }

    /// <summary>
    /// Up to sixteen grains of a sample at the note's pitch, from a place that moves at a speed of its
    /// own, or stands still. Cells: position, speed, size, scatter, overlap, pitch scatter, sample, key follow.
    /// </summary>
    unsafe struct GrainsModule : ISourceModule
    {
        const int Grains = 16;
        /// <summary>The mean square of the window 16 u² (1 - u)².</summary>
        const float WindowPower = 0.4063f;

        struct Grain
        {
            public double at;
            public float age, inverse, gain, factor;
            public bool on;
        }

        Grain* _grains;
        SampleDescriptor _sample;
        double _head, _wait;
        float _rateFrom, _rateTo, _place, _size, _scatter, _overlap, _pitch, _cycle, _extra;
        Random _random;

        public static long LineFloats => (long)Grains * sizeof(Grain) / sizeof(float) + 4;

        public void Init(float* lines, float sampleRate)
        {
            _grains = (Grain*)lines;
            Reset(0);
        }

        public void Reset(uint seed)
        {
            for (int g = 0; g < Grains; g++) _grains[g].on = false;
            _random = Random.CreateFromIndex(seed);
            _head = _wait = 0;
        }

        public void Begin(in ModuleContext c)
        {
            _sample = c.Sample(c.Choice(6));
            if (_sample.IsEmpty) return;
            _head += c.To(1) * EngineLimits.ControlBlockFrames / c.sampleRate * _sample.sampleRate / _sample.frames;
            _head -= math.floor(_head);
            float place = c.To(0) + (float)_head;
            _place = place > 1f ? place - 1f : place;
            _size = c.To(2) * c.sampleRate;
            _scatter = c.To(3);
            _overlap = c.To(4);
            _pitch = c.To(5);
            _cycle = _sample.sampleRate / _sample.rootHz;
            float hz = _sample.rootHz * math.exp2(c.To(7) * math.log2(math.max(c.hz, 1f) / _sample.rootHz));
            float rate = math.min(_sample.Step(hz, c.sampleRate), SampleModule.MaxStep);
            _rateFrom = c.fresh ? rate : _rateTo;
            _rateTo = rate;
            _extra = SampleDescriptor.LevelFor(1f, c.sampleRate) + TableVoices.CrossLevels(c, hz, 0.5f * c.sampleRate);
        }

        void Start()
        {
            for (int g = 0; g < Grains; g++)
            {
                ref Grain grain = ref _grains[g];
                if (grain.on) continue;
                grain.factor = _pitch > 0f ? math.exp2(_pitch * (1f / 12f) * _random.NextFloat(-1f, 1f)) : 1f;
                float rate = _rateTo * grain.factor, size = math.min(_size, (_sample.frames - 1) / rate);
                float place = _place + 0.5f * _scatter * _random.NextFloat(-1f, 1f);
                place -= math.floor(place);
                grain.at = math.clamp(place * (double)_sample.frames - 0.5 * size * rate, 0.0, math.max(0.0, _sample.frames - 1 - size * (double)rate));
                grain.age = 0f;
                grain.inverse = 1f / math.max(16f, size);
                grain.gain = math.rsqrt(WindowPower * math.max(1f, _overlap));
                grain.on = true;
                return;
            }
        }

        public void Process(in ModuleContext c, float* mod, float* output, int step, int n)
        {
            for (int s = 0; s < n; s++) output[s] = 0f;
            if (_sample.IsEmpty) return;
            // A piece ends where a grain starts.
            int done = 0;
            while (done < n)
            {
                if (_wait <= 0.0)
                {
                    Start();
                    // Uneven, or their rate would be heard as a note.
                    _wait += math.max(1f, _size / _overlap * (1f + 0.5f * _random.NextFloat(-1f, 1f)));
                }
                int until = done + math.min(n - done, (int)math.ceil(_wait));
                Run(c, mod, output, step, done, until);
                _wait -= until - done;
                done = until;
            }
        }

        void Run(in ModuleContext c, float* mod, float* output, int step, int from, int to)
        {
            float cross = c.modFrom, crossSlope = c.modTo - c.modFrom;
            for (int g = 0; g < Grains; g++)
            {
                if (!_grains[g].on) continue;
                Grain grain = _grains[g];
                // One level for the block, the higher of its two ends.
                float highest = math.max(_rateFrom, _rateTo) * grain.factor;
                int level = SampleDescriptor.Split(math.log2(math.max(highest, 1e-6f)) + _extra, out float upper);
                float* low = _sample.Level(level), high = _sample.Level(math.min(level + 1, SampleDescriptor.LevelCount - 1));
                double scale = 1.0 / (1 << level);
                for (int s = from; s < to; s++)
                {
                    float u = grain.age * grain.inverse;
                    if (u >= 1f)
                    {
                        grain.on = false;
                        break;
                    }
                    float ramp = (step + s + 1) * ModuleContext.InvBlock, w = 4f * u * (1f - u);
                    double at = grain.at;
                    if (mod != null) at += mod[s] * (cross + crossSlope * ramp) * _cycle;
                    at = math.clamp(at, 0.0, _sample.frames) * scale;
                    float y = SampleDescriptor.Read4(low, at);
                    if (upper > 0f) y += (SampleDescriptor.Read4(high, 0.5 * at) - y) * upper;
                    output[s] += y * w * w * grain.gain;
                    grain.at += (_rateFrom + (_rateTo - _rateFrom) * ramp) * grain.factor;
                    grain.age += 1f;
                }
                _grains[g] = grain;
            }
        }
    }
}
