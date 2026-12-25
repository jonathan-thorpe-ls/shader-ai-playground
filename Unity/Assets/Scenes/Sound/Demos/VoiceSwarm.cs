// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.5, M8).

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Mathematics;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// The <c>VoiceSwarm</c> scene (phase 4 plan §5.5): six bodies move on the paths of
    /// <see cref="VoiceSwarmTrajectory"/>, each holding one voice of an open chord, and every frame
    /// stream four offsets from their transforms through <see cref="mapping"/>. Every few seconds
    /// one body's voice is released and started again a moment later. Back from the synth through
    /// <see cref="NoteSynthState"/>: a body's scale follows its voice's output peak, its colour the
    /// envelope stage, its brightness the cutoff; the bars follow the band energies; a ring flashes
    /// on a body when its voice starts. Time is the engine's: positions are a function of the
    /// stream frame, so the motion and the sound share one clock.
    /// </summary>
    public sealed class VoiceSwarm : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public SubtractiveSynthGenerator synth;
        public NoteSynthState state;
        [Tooltip("The six bodies, in voice order.")]
        public Transform[] bodies = new Transform[VoiceSwarmTrajectory.Voices];
        [Tooltip("One ring per body, flashed when the body's voice starts.")]
        public LineRenderer[] rings = new LineRenderer[VoiceSwarmTrajectory.Voices];
        [Tooltip("The eight bars that follow the band energies, lowest band first.")]
        public Transform[] bars = new Transform[BandEnergyMeter.Bands];
        [Tooltip("The centre of the box the bodies move in; its half-extents are VoiceSwarmTrajectory.Extent.")]
        public Vector3 boxCentre;
        public SwarmMapping mapping = SwarmMapping.Default;

        [Header("Motion and notes")]
        [Tooltip("Speed of the paths: 1 plays VoiceSwarmTrajectory at its own rate.")]
        public float timeScale = 0.6f;
        public float velocity = 0.7f;
        [Tooltip("Seconds over which the speed of a body is smoothed before it drives the cutoff.")]
        public float speedSmoothing = 0.05f;
        [Tooltip("Seconds before the first release.")]
        public float firstRelease = 3f;
        [Tooltip("Seconds between releases; each releases the next body in turn.")]
        public float releaseEvery = 3f;
        [Tooltip("Seconds a released body stays silent before its voice starts again.")]
        public float restSeconds = 1.2f;

        [Header("Followers")]
        [Tooltip("Diameter of a silent body, in metres.")]
        public float bodyDiameter = 0.45f;
        [Tooltip("Extra scale at an output peak of 1.")]
        public float peakScale = 1.2f;
        [Tooltip("Release of the peak follower, in seconds.")]
        public float peakRelease = 0.05f;
        public Color idleColour = new Color(0.25f, 0.27f, 0.3f);
        public Color attackColour = new Color(1f, 0.55f, 0.15f);
        public Color decayColour = new Color(1f, 0.85f, 0.25f);
        public Color sustainColour = new Color(0.2f, 0.85f, 0.75f);
        public Color releaseColour = new Color(0.45f, 0.4f, 1f);
        [Tooltip("Cutoff, in Hz, that gives the darkest and the brightest body.")]
        public Vector2 cutoffRange = new Vector2(1000f, 16000f);
        public float emission = 0.8f;
        [Tooltip("Height of a bar at 0 dB, in metres.")]
        public float barHeight = 4f;
        [Tooltip("Band level, in dB, of an empty bar.")]
        public float barFloorDb = -60f;
        [Tooltip("Seconds a ring flash lasts.")]
        public float flashSeconds = 0.45f;
        public Color ringColour = Color.white;

        int[] _ids;
        /// <summary>The note a released body still shows while it fades, until it starts again.</summary>
        int[] _shownIds;
        float3[] _previous;
        float[] _speeds;
        float[] _peaks;
        float[] _flashes;
        float[] _barLevels;
        SwarmOffsets[] _sent;
        MaterialPropertyBlock _block;
        long _firstFrame = -1, _lastFrame = -1;
        int _sampleRate;
        double _nextRelease;
        int _nextBody;
        int _resting = -1;
        double _restartAt;

        /// <summary>The engine frame the bodies started on; -1 before the synth runs.</summary>
        public long FirstFrame => _firstFrame;
        /// <summary>The note body <paramref name="body"/> holds, or 0 while it rests.</summary>
        public int VoiceId(int body) => _ids != null ? _ids[body] : 0;
        /// <summary>The offsets body <paramref name="body"/> streamed this frame.</summary>
        public SwarmOffsets SentOffsets(int body) => _sent != null ? _sent[body] : default;
        /// <summary>The smoothed speed of body <paramref name="body"/>, in metres per second.</summary>
        public float Speed(int body) => _speeds != null ? _speeds[body] : 0f;
        /// <summary>Body <paramref name="body"/>'s position relative to <see cref="boxCentre"/>.</summary>
        public float3 BoxPosition(int body) => (float3)(bodies[body].position - boxCentre);
        /// <summary>Releases so far.</summary>
        public int Releases { get; private set; }
        /// <summary>Ring flashes so far (one per <c>VoiceStarted</c> of a body's note).</summary>
        public int Flashes { get; private set; }

        void Awake()
        {
            int n = VoiceSwarmTrajectory.Voices;
            _ids = new int[n];
            _shownIds = new int[n];
            _previous = new float3[n];
            _speeds = new float[n];
            _peaks = new float[n];
            _flashes = new float[n];
            _sent = new SwarmOffsets[n];
            _barLevels = new float[BandEnergyMeter.Bands];
            _block = new MaterialPropertyBlock();
            if (synth == null) synth = GetComponent<SubtractiveSynthGenerator>();
            if (state == null) state = GetComponent<NoteSynthState>();
            for (int i = 0; i < n; i++) Place(i, 0.0);
            // The bars from warm (low bands) to cool (high bands).
            for (int b = 0; b < bars.Length; b++)
            {
                if (bars[b] == null || !bars[b].TryGetComponent(out Renderer bar)) continue;
                Color c = Color.HSVToRGB(math.lerp(0.02f, 0.62f, b / (float)math.max(1, bars.Length - 1)), 0.65f, 0.55f);
                _block.Clear();
                _block.SetColor(BaseColorId, c);
                _block.SetColor(EmissionColorId, c * 0.3f);
                bar.SetPropertyBlock(_block);
            }
        }

        void OnEnable()
        {
            if (state != null) state.VoiceStarted += OnVoiceStarted;
        }

        void OnDisable()
        {
            if (state != null) state.VoiceStarted -= OnVoiceStarted;
            if (synth != null && _ids != null)
                for (int i = 0; i < _ids.Length; i++)
                    if (_ids[i] > 0) synth.NoteOff(_ids[i]);
            if (_ids != null) System.Array.Clear(_ids, 0, _ids.Length);
            _firstFrame = -1;
        }

        void OnVoiceStarted(VoiceEvent e)
        {
            for (int i = 0; i < _ids.Length; i++)
            {
                if (_ids[i] != e.voiceId) continue;
                _flashes[i] = 1f;
                Flashes++;
            }
        }

        float3 Place(int body, double seconds)
        {
            float3 p = VoiceSwarmTrajectory.Position(body, seconds * timeScale);
            if (bodies[body] != null) bodies[body].position = boxCentre + (Vector3)p;
            return p;
        }

        void Update()
        {
            if (synth == null) return;
            long frame = synth.StreamFrame;
            if (frame >= 0)
            {
                if (_firstFrame < 0) Begin(frame);
                Stream(frame);
            }
            Follow(Time.unscaledDeltaTime);
        }

        void Begin(long frame)
        {
            _firstFrame = _lastFrame = frame;
            _sampleRate = synth.SampleRate;
            _nextRelease = firstRelease;
            _nextBody = 0;
            _resting = -1;
            for (int i = 0; i < _ids.Length; i++)
            {
                _previous[i] = Place(i, 0.0);
                _speeds[i] = 0f;
                _ids[i] = _shownIds[i] = synth.NoteOnAt(VoiceSwarmTrajectory.BaseNote(i), velocity, frame);
            }
        }

        void Stream(long frame)
        {
            double t = (frame - _firstFrame) / (double)_sampleRate;
            float dt = (frame - _lastFrame) / (float)_sampleRate;
            _lastFrame = frame;
            if (t >= _nextRelease && _resting < 0)
            {
                _resting = _nextBody;
                if (_ids[_resting] > 0) synth.NoteOffAt(_ids[_resting], frame);
                _ids[_resting] = 0;
                _restartAt = t + restSeconds;
                _nextRelease += releaseEvery;
                _nextBody = (_nextBody + 1) % _ids.Length;
                Releases++;
            }
            else if (_resting >= 0 && t >= _restartAt)
            {
                _ids[_resting] = _shownIds[_resting] = synth.NoteOnAt(VoiceSwarmTrajectory.BaseNote(_resting), velocity, frame);
                _resting = -1;
            }
            float smoothing = speedSmoothing > 0f ? 1f - math.exp(-dt / speedSmoothing) : 1f;
            for (int i = 0; i < _ids.Length; i++)
            {
                float3 p = Place(i, t);
                if (dt > 0f) _speeds[i] += (math.length(p - _previous[i]) / dt - _speeds[i]) * smoothing;
                _previous[i] = p;
                // From the transform, as any scene object would: the body may be moved by something else.
                float3 position = BoxPosition(i);
                _sent[i] = mapping.Map(position, _speeds[i]);
                if (_ids[i] <= 0) continue;
                for (int k = 0; k < VoiceSwarmTrajectory.Destinations.Length; k++)
                    synth.StreamVoiceParameter(_ids[i], VoiceSwarmTrajectory.Destinations[k], VoiceSwarmTrajectory.Value(_sent[i], k));
            }
        }

        Color StageColour(EnvelopeStage stage)
        {
            switch (stage)
            {
                case EnvelopeStage.Attack: return attackColour;
                case EnvelopeStage.Decay: return decayColour;
                case EnvelopeStage.Sustain: return sustainColour;
                case EnvelopeStage.Release: return releaseColour;
                default: return idleColour;
            }
        }

        void Follow(float dt)
        {
            float peakFall = peakRelease > 0f ? math.exp(-dt / peakRelease) : 0f;
            float flashFall = flashSeconds > 0f ? dt / flashSeconds : 1f;
            for (int i = 0; i < _ids.Length; i++)
            {
                if (bodies[i] == null) continue;
                VoiceState voice = default;
                bool sounding = state != null && _shownIds[i] > 0 && state.TryGetVoice(_shownIds[i], out voice);
                float peak = sounding ? voice.outputPeak : 0f;
                _peaks[i] = math.max(peak, _peaks[i] * peakFall);
                float scale = bodyDiameter * (1f + peakScale * _peaks[i]);
                bodies[i].localScale = new Vector3(scale, scale, scale);

                float brightness = 0.35f;
                if (sounding && voice.cutoffHz > 0f)
                {
                    float x = math.unlerp(math.log2(cutoffRange.x), math.log2(cutoffRange.y), math.log2(voice.cutoffHz));
                    brightness = math.lerp(0.35f, 1f, math.saturate(x));
                }
                Color colour = StageColour(sounding ? voice.stage : EnvelopeStage.Idle) * brightness;
                colour.a = 1f;
                if (bodies[i].TryGetComponent(out Renderer body))
                {
                    _block.Clear();
                    _block.SetColor(BaseColorId, colour);
                    _block.SetColor(EmissionColorId, colour * emission);
                    body.SetPropertyBlock(_block);
                }

                LineRenderer ring = rings != null && i < rings.Length ? rings[i] : null;
                if (ring == null) continue;
                _flashes[i] = math.max(0f, _flashes[i] - flashFall);
                float f = _flashes[i];
                ring.enabled = f > 0f;
                if (f <= 0f) continue;
                ring.transform.position = bodies[i].position;
                float radius = scale * (0.6f + 0.9f * (1f - f));
                ring.transform.localScale = new Vector3(radius, radius, radius);
                ring.widthMultiplier = 0.06f * f;
                Color c = ringColour * f;
                c.a = f;
                ring.startColor = ring.endColor = c;
            }

            if (bars == null || state == null) return;
            float barFall = math.exp(-dt / 0.12f);
            for (int b = 0; b < bars.Length && b < BandEnergyMeter.Bands; b++)
            {
                if (bars[b] == null) continue;
                float level = math.saturate((state.BandDb(b) - barFloorDb) / -barFloorDb);
                _barLevels[b] = math.max(level, _barLevels[b] * barFall);
                float h = math.max(0.02f, barHeight * _barLevels[b]);
                Vector3 s = bars[b].localScale;
                bars[b].localScale = new Vector3(s.x, h, s.z);
                Vector3 p = bars[b].localPosition;
                bars[b].localPosition = new Vector3(p.x, h * 0.5f, p.z);
            }
        }
    }
}
