// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13).

using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Binds the controls of a resonator panel to a <see cref="ResonatorGenerator"/> by parameter
    /// id (phase 4 plan §5.6), through the same <see cref="ParamControlBinder"/> as the synth's
    /// panel: an element with the class <see cref="ParamControlBinder.ParameterUssClassName"/>
    /// (or the class given, <see cref="ResonatorParameterUssClassName"/> on the touch surface)
    /// whose <c>name</c> is a <see cref="ResonatorParam"/> id. A
    /// <see cref="ResonatorGenerator.ParameterChanged"/> from elsewhere moves the control without
    /// raising its change event. <see cref="Poll"/> refreshes the monitors from the generator: the
    /// scope <c>#scope</c>, the meter <c>#meter</c>, and the contact lamps <c>#contacts</c> (one
    /// per contact, touching or fading, in slot order, brightness from its excitation). Main
    /// thread only.
    /// </summary>
    public sealed class ResonatorBinding : IDisposable
    {
        /// <summary>The class of the overlay's controls on the touch surface (phase 4, M14), kept apart from the synth's <c>sound-param</c> controls in the same document.</summary>
        public const string ResonatorParameterUssClassName = "resonator-param";
        /// <summary>The lamps of the panel: the four contacts that can touch at once.</summary>
        public const int LampCount = ScrapedResonator.MaxContacts;

        static readonly string[] ShapeNames = { "String", "Bar", "Plate" };

        readonly ResonatorGenerator _resonator;
        readonly ParamControlBinder _binder;
        readonly List<string> _unknown = new List<string>();
        readonly Scope _scope;
        readonly Meter _meter;
        readonly VoiceLamps _lamps;
        readonly float[] _scopeSamples = new float[2048];
        readonly ContactState[] _contacts = new ContactState[ScrapedResonator.ContactSlots];
        long _peakCursor;

        public ResonatorGenerator Resonator => _resonator;

        /// <summary>Parameters with a bound control, in the order found; a parameter bound twice appears twice.</summary>
        public List<ResonatorParam> BoundParameters { get; } = new List<ResonatorParam>();

        /// <summary>Names of elements marked as bound that name no parameter.</summary>
        public IReadOnlyList<string> UnknownNames => _unknown;

        public ResonatorBinding(VisualElement root, ResonatorGenerator resonator,
            Action<ResonatorParam> beforeChange = null, Action<ResonatorParam> afterChange = null, string parameterClassName = null)
        {
            _resonator = resonator ?? throw new ArgumentNullException(nameof(resonator));
            _binder = new ParamControlBinder(
                p => ResonatorParameters.Info((ResonatorParam)p),
                p => _resonator.GetParameterTarget((ResonatorParam)p),
                (p, v) => _resonator.SetParameter((ResonatorParam)p, v),
                beforeChange != null ? p => beforeChange((ResonatorParam)p) : (Action<int>)null,
                afterChange != null ? p => afterChange((ResonatorParam)p) : (Action<int>)null,
                (p, v) => Text((ResonatorParam)p, v));

            root.Query(className: parameterClassName ?? ParamControlBinder.ParameterUssClassName).ForEach(Bind);
            _scope = root.Q<Scope>("scope");
            _meter = root.Q<Meter>("meter");
            _lamps = root.Q<VoiceLamps>("contacts");
            if (_lamps != null) _lamps.count = LampCount;

            _resonator.ParameterChanged += OnParameterChanged;
            Refresh();
        }

        public void Dispose()
        {
            _resonator.ParameterChanged -= OnParameterChanged;
            _binder.Dispose();
        }

        void Bind(VisualElement element)
        {
            string id = element.name ?? "";
            if (!ResonatorParameters.TryParse(id, out ResonatorParam p) || !_binder.Bind(element, (int)p))
            {
                _unknown.Add(id);
                return;
            }
            BoundParameters.Add(p);
        }

        void OnParameterChanged(ResonatorParam p, float value)
        {
            if (_binder.IsSending((int)p)) return;
            _binder.Show((int)p, value);
        }

        /// <summary>Moves every control to the generator's current targets, without change events.</summary>
        public void Refresh()
        {
            for (int p = 0; p < ResonatorParameters.Count; p++)
                _binder.Show(p, _resonator.GetParameterTarget((ResonatorParam)p));
        }

        /// <summary>A value as text; the shape by its bodies' names ("Bar", or "Bar > Plate 40%" between two).</summary>
        public static string Text(ResonatorParam p, float value)
        {
            if (p != ResonatorParam.Shape) return ResonatorParameters.Info(p).Format(value);
            int lower = (int)Math.Floor(Math.Max(0f, Math.Min(2f, value)));
            float t = value - lower;
            if (t < 0.025f || lower >= 2) return ShapeNames[Math.Min(lower, 2)];
            if (t > 0.975f) return ShapeNames[lower + 1];
            return ShapeNames[lower] + " > " + ShapeNames[lower + 1] + " " +
                   (t * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>Refreshes the monitors from the generator; <paramref name="seconds"/> since the last call. Safe without an instance.</summary>
        public void Poll(float seconds)
        {
            if (_scope != null)
            {
                int n = _resonator.ReadScope(_scopeSamples, out _);
                _scope.SetSamples(_scopeSamples, n);
            }
            if (_meter != null)
            {
                if (_resonator.ReadPeaks(ref _peakCursor, out float left, out float right, out long clamped))
                    _meter.Feed(left, right, clamped, seconds);
                else
                    _meter.Feed(0f, 0f, 0, seconds);
            }
            if (_lamps != null)
            {
                int n = _resonator.ReadContacts(_contacts, out _);
                int lamp = 0;
                for (int c = 0; c < n && lamp < LampCount; c++)
                {
                    ContactState s = _contacts[c];
                    if (s.contactId < 0) continue;
                    _lamps.SetLamp(lamp++, s.touching ? VoiceLampState.Sounding : VoiceLampState.Released, Math.Min(1f, s.excitationPeak));
                }
                for (; lamp < LampCount; lamp++) _lamps.SetLamp(lamp, VoiceLampState.Free, 0f);
            }
        }
    }
}
