// SPDX-License-Identifier: MIT
// Origin: drawn from NoteSynthState and ResonatorState (phase 4), which held it twice.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// What <see cref="NoteSynthState"/> and <see cref="ResonatorState"/> share: a snapshot of the
    /// generator taken once a frame, early, so every reader of a frame sees the same block; the
    /// engine's events raised in order; and the output's band energies while they are asked for.
    /// Read from the generator's monitor without a lock; allocates nothing per frame.
    /// </summary>
    public abstract class SynthStateBase : MonoBehaviour
    {
        [Tooltip("Ask for the output's energy in eight octave bands (63 Hz to 8 kHz), measured on the audio thread while asked.")]
        public bool bands;

        readonly VoiceEvent[] _events = new VoiceEvent[SynthMonitor.EventRingLength];
        readonly float[] _bandValues = new float[Dsp.BandEnergyMeter.Bands];
        [NonSerialized] long _eventCursor;
        [NonSerialized] long _monitorId;
        [NonSerialized] long _eventsLost;
        [NonSerialized] long _eventsRaised;
        [NonSerialized] bool _fresh = true;
        [NonSerialized] long _bandsBlock = -1;
        /// <summary>The generator this component asked for bands, while it asks.</summary>
        [NonSerialized] SynthGeneratorBase _bandsAsked;
        [NonSerialized] long _blockFrame = -1;
        [NonSerialized] long _engineFrame = -1;
        [NonSerialized] int _sampleRate = -1;
        [NonSerialized] int _snapshots;

        /// <summary>The generator read; null for none.</summary>
        protected abstract SynthGeneratorBase Source { get; }
        /// <summary>With no generator named: the one on this object.</summary>
        protected abstract void FindSource();
        /// <summary>Reads the generator's slots; false when no instance runs. Called with a <see cref="Source"/>.</summary>
        protected abstract bool ReadSlots(out long blockFrame);
        /// <summary>Every slot free, as with no instance.</summary>
        protected abstract void ClearSlots();
        /// <summary>The C# event an engine event is raised by; null for none.</summary>
        protected abstract Action<VoiceEvent> Handler(VoiceEventKind kind);

        /// <summary>The engine frame at the end of the block the snapshot belongs to; -1 without one.</summary>
        public long BlockFrame => _blockFrame;

        /// <summary>The engine frame playing now, estimated at this frame's snapshot; -1 without an instance.</summary>
        public long EngineFrame => _engineFrame;

        /// <summary>The instance's sample rate at this frame's snapshot; -1 without one.</summary>
        public int SampleRate => _sampleRate;

        /// <summary>Frames in which a snapshot was read from a running instance.</summary>
        public int Snapshots => _snapshots;

        /// <summary>Events this component missed because it fell more than <see cref="SynthMonitor.EventRingLength"/> behind (a frame that long).</summary>
        public long EventsLost => _eventsLost;

        /// <summary>Events raised since it was enabled.</summary>
        public long EventsRaised => _eventsRaised;

        /// <summary>
        /// The output's energy in eight octave bands, 62.5 Hz to 8 kHz (mean squares over the latest
        /// block, a sine of amplitude A at a centre reading A² / 2): this frame's, while
        /// <see cref="bands"/> is set and measured; empty otherwise (phase 4, M7).
        /// </summary>
        public IReadOnlyList<float> Bands => _bandsBlock >= 0 && bands ? _bandValues : Array.Empty<float>();

        /// <summary>The block the band energies belong to; -1 when there are none.</summary>
        public long BandsBlock => bands ? _bandsBlock : -1;

        /// <summary>A band's energy in decibels (10 log10 of its mean square; a full-scale sine at its centre reads −3 dB); −120 when there is none or it is silent.</summary>
        public float BandDb(int band)
        {
            if (!bands || _bandsBlock < 0 || band < 0 || band >= _bandValues.Length) return -120f;
            float m = _bandValues[band];
            return m > 1e-12f ? 10f * Mathf.Log10(m) : -120f;
        }

        /// <summary>
        /// Seconds from an engine frame (a voice's <see cref="VoiceState.startFrame"/>, say) to the
        /// frame playing now, as estimated at this frame's snapshot; negative for a frame still ahead.
        /// 0 without an instance.
        /// </summary>
        public double SecondsSince(long engineFrame) =>
            _engineFrame < 0 || _sampleRate <= 0 ? 0.0 : (_engineFrame - engineFrame) / (double)_sampleRate;

        void Awake()
        {
            if (Source == null) FindSource();
            Clear();
        }

        void OnEnable() => _fresh = true;

        void OnDisable() => AskBands(null);

        /// <summary>Keeps the band request in step with <see cref="bands"/> and the generator: one request, to the generator read, while set.</summary>
        void AskBands(SynthGeneratorBase wanted)
        {
            if (wanted == _bandsAsked) return;
            if (_bandsAsked != null) _bandsAsked.ReleaseBands();
            _bandsAsked = wanted;
            if (_bandsAsked != null) _bandsAsked.RequestBands();
            _bandsBlock = -1;
        }

        void Update() => Refresh();

        /// <summary>Takes the snapshot now (done each frame in <c>Update</c>; tests may call it).</summary>
        public void Refresh()
        {
            SynthGeneratorBase source = Source;
            AskBands(bands && isActiveAndEnabled ? source : null);
            if (source == null || !ReadSlots(out long blockFrame))
            {
                Clear();
                _fresh = false;
                return;
            }
            _blockFrame = blockFrame;
            _engineFrame = source.EstimatedEngineFrame;
            _sampleRate = source.SampleRate;
            _snapshots++;
            if (bands && !source.ReadBands(_bandValues, out _bandsBlock)) _bandsBlock = -1;
            RaiseEvents(source);
        }

        void RaiseEvents(SynthGeneratorBase source)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                long cursor = _eventCursor;
                int n = source.ReadVoiceEvents(ref cursor, _events, out long lost, out long monitorId);
                if (monitorId != _monitorId)
                {
                    // Another instance: start again, from now on a first read, else from its first event.
                    _monitorId = monitorId;
                    _eventCursor = _fresh ? source.VoiceEventsWritten : 0;
                    _fresh = false;
                    continue;
                }
                _fresh = false;
                _eventCursor = cursor;
                _eventsLost += lost;
                for (int i = 0; i < n; i++) Raise(_events[i]);
                if (n < _events.Length) return;
            }
        }

        void Raise(in VoiceEvent e)
        {
            _eventsRaised++;
            Action<VoiceEvent> handler = Handler(e.kind);
            if (handler == null) return;
            // One listener's failure does not keep the others, or the next events, from being raised.
            try { handler(e); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        void Clear()
        {
            _bandsBlock = -1;
            ClearSlots();
            _blockFrame = _engineFrame = -1;
            _sampleRate = -1;
        }
    }
}
