// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.7, D13, M14).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Plays a <see cref="ResonatorGenerator"/> from a <see cref="TouchPad"/> (phase 4 plan §5.7,
    /// D13): a touch is a contact, a tap a strike (<see cref="ResonatorTouchMapping"/>). While a
    /// touch could still be a tap it makes no contact (a still contact is silent, so nothing is
    /// lost); once it has lasted longer or moved further, its contact begins at the generator's
    /// <c>StreamFrame</c> and streams its speed, pressure and position every frame. A tap, when it
    /// lifts, is a strike at that frame. <see cref="Update"/>, once per frame, flushes the pad,
    /// streams, sizes each mark by its contact's excitation, and draws the standing wave of the
    /// modes behind the marks: the sum over the sounding modes of level × sin(π k x), scaled to the
    /// pad's height. The pad's grid shows the quarters of the body. Sets the pad model's tap time
    /// and distance while it is attached and puts them back when disposed.
    /// </summary>
    public sealed class ResonatorTouchSurface : IDisposable
    {
        /// <summary>Points of the standing wave across the pad.</summary>
        public const int WavePoints = 97;
        /// <summary>A sum of mode levels under this fills less than the pad's height: the wave is scaled by the larger of its peak and this.</summary>
        public const float WaveFloor = 0.05f;

        readonly ResonatorGenerator _resonator;
        readonly TouchPad _pad;
        readonly float _padTapSeconds, _padTapDistance;
        readonly Dictionary<int, int> _contactIds = new Dictionary<int, int>();
        readonly ContactState[] _contacts = new ContactState[ScrapedResonator.ContactSlots];
        readonly float[] _levels = new float[SynthMonitor.MaxModes];
        readonly float[] _frequencies = new float[SynthMonitor.MaxModes];
        readonly float[] _wave = new float[WavePoints];
        readonly List<int> _ending = new List<int>();
        ResonatorTouchMapping _mapping;

        public ResonatorTouchMapping Mapping
        {
            get => _mapping;
            set
            {
                _mapping = value;
                _pad.Model.TapSeconds = value.tapSeconds;
                _pad.Model.TapDistance = value.tapDistance;
            }
        }

        /// <summary>A mark's size at an excitation peak of 0 and of 1 (a factor of the pad's mark radius).</summary>
        public Vector2 MarkSizes { get; set; } = new Vector2(0.7f, 2.2f);
        public Color TouchingColour { get; set; } = new Color(1f, 0.7f, 0.25f);
        public Color WaitingColour { get; set; } = new Color(0.55f, 0.59f, 0.64f);

        public TouchPad Pad => _pad;
        public ResonatorGenerator Resonator => _resonator;
        /// <summary>The contact of each touch that has one, by pointer identifier.</summary>
        public IReadOnlyDictionary<int, int> ContactIds => _contactIds;
        /// <summary>Strikes sent since the surface was made.</summary>
        public int StrikesSent { get; private set; }
        /// <summary>The standing wave drawn last, <see cref="WavePoints"/> values in -1..1.</summary>
        public IReadOnlyList<float> Wave => _wave;
        /// <summary>The largest |sum of mode levels| across the pad in the last update, before scaling.</summary>
        public float WavePeak { get; private set; }

        public ResonatorTouchSurface(ResonatorGenerator resonator, TouchPad pad, ResonatorTouchMapping mapping)
        {
            _resonator = resonator ? resonator : throw new ArgumentNullException(nameof(resonator));
            _pad = pad ?? throw new ArgumentNullException(nameof(pad));
            _padTapSeconds = pad.Model.TapSeconds;
            _padTapDistance = pad.Model.TapDistance;
            Mapping = mapping;
            _pad.Model.ended += OnEnded;
            _pad.SetGrid(new[] { 0.25f, 0.5f, 0.75f }, new[] { 0.5f }, new[] { 0.5f });
        }

        public void Dispose()
        {
            _pad.Model.ended -= OnEnded;
            _pad.Model.TapSeconds = _padTapSeconds;
            _pad.Model.TapDistance = _padTapDistance;
            _pad.SetWave(null, 0);
            _ending.Clear();
            _ending.AddRange(_contactIds.Values);
            _contactIds.Clear();
            if (_resonator != null) foreach (int id in _ending) _resonator.ContactOff(id);
        }

        void OnEnded(PadTouch touch)
        {
            long frame = _resonator.StreamFrame;
            if (_contactIds.TryGetValue(touch.pointerId, out int id))
            {
                _contactIds.Remove(touch.pointerId);
                if (frame >= 0) _resonator.ContactOffAt(id, frame);
                else _resonator.ContactOff(id);
                return;
            }
            if (!touch.isTap) return;
            float x = Mathf.Clamp01(touch.position.x), strength = _mapping.StrikeStrength(touch.position.y);
            if (frame >= 0) _resonator.StrikeAt(x, strength, frame);
            else _resonator.Strike(x, strength);
            StrikesSent++;
        }

        /// <summary>Once per frame: flushes the pad, begins and streams the contacts, sets the marks and the standing wave.</summary>
        public void Update()
        {
            _pad.Flush();
            IReadOnlyList<PadTouch> touches = _pad.Model.Touches;
            long frame = touches.Count > 0 ? _resonator.StreamFrame : -1;
            for (int i = 0; i < touches.Count; i++)
            {
                PadTouch t = touches[i];
                TouchContact c = _mapping.Map(t);
                if (!_contactIds.TryGetValue(t.pointerId, out int id))
                {
                    if (t.isTap || frame < 0) continue;
                    id = _resonator.ContactOnAt(c.position, c.pressure, frame);
                    if (id <= 0) continue;
                    _contactIds[t.pointerId] = id;
                }
                _resonator.StreamContact(id, ContactParam.Speed, c.speed);
                _resonator.StreamContact(id, ContactParam.Pressure, c.pressure);
                _resonator.StreamContact(id, ContactParam.Position, c.position);
            }

            int n = touches.Count > 0 ? _resonator.ReadContacts(_contacts, out _) : 0;
            for (int i = 0; i < touches.Count; i++)
            {
                PadTouch t = touches[i];
                if (!_contactIds.TryGetValue(t.pointerId, out int id))
                {
                    _pad.SetMark(t.pointerId, MarkSizes.x, WaitingColour);
                    continue;
                }
                float peak = 0f;
                for (int s = 0; s < n; s++)
                    if (_contacts[s].contactId == id) { peak = _contacts[s].excitationPeak; break; }
                _pad.SetMark(t.pointerId, Mathf.Lerp(MarkSizes.x, MarkSizes.y, Mathf.Clamp01(peak)), TouchingColour);
            }
            UpdateWave();
        }

        void UpdateWave()
        {
            int modes = _resonator.ReadModes(_levels, _frequencies, out _);
            float largest = 0f;
            for (int i = 0; i < WavePoints; i++)
            {
                float x = i / (float)(WavePoints - 1);
                float sum = 0f;
                for (int k = 0; k < modes; k++) sum += _levels[k] * Mathf.Sin(Mathf.PI * (k + 1) * x);
                _wave[i] = sum;
                largest = Mathf.Max(largest, Mathf.Abs(sum));
            }
            WavePeak = largest;
            float scale = 1f / Mathf.Max(largest, WaveFloor);
            for (int i = 0; i < WavePoints; i++) _wave[i] *= scale;
            _pad.SetWave(_wave, modes > 0 ? WavePoints : 0);
        }
    }
}
