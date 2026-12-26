// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.9, M13).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.UI
{
    /// <summary>
    /// Two parameters of a graph under one finger: a drag on <c>#graphPad</c> streams the one that
    /// <c>#padAcross</c> names from left to right and the one that <c>#padUp</c> names upwards, each
    /// over its whole range and by its taper. Two lines cross where the values are, whoever set them.
    /// It begins with the first two parameters of the graph. Main thread only.
    /// </summary>
    public sealed class SoundGraphPad : IDisposable
    {
        public const string AreaName = "padArea", PadName = "graphPad", AcrossName = "padAcross", UpName = "padUp";
        public const string None = "None";

        readonly GraphHost _host;
        readonly TouchPad _pad;
        readonly DropdownField _acrossField, _upField;
        readonly float[] _lineX = new float[1], _lineY = new float[1];
        int _across = -1, _up = -1, _finger = -1;
        bool _moved = true;

        public TouchPad Pad => _pad;
        /// <summary>The cell of the parameter from left to right; -1 for none.</summary>
        public int Across => _across;
        /// <summary>The cell of the parameter upwards; -1 for none.</summary>
        public int Up => _up;

        public SoundGraphPad(VisualElement root, GraphHost host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _pad = root.Q<TouchPad>(PadName);
            _acrossField = root.Q<DropdownField>(AcrossName);
            _upField = root.Q<DropdownField>(UpName);
            _acrossField.RegisterValueChangedCallback(OnAcross);
            _upField.RegisterValueChangedCallback(OnUp);
            _pad.Model.started += OnStarted;
            _pad.Model.moved += OnMoved;
            _pad.Model.ended += OnEnded;
            _host.ProgramChanged += Build;
            _host.ParameterChanged += OnParameterChanged;
            Build();
        }

        public void Dispose()
        {
            _pad.ReleaseAll();
            _acrossField.UnregisterValueChangedCallback(OnAcross);
            _upField.UnregisterValueChangedCallback(OnUp);
            _pad.Model.started -= OnStarted;
            _pad.Model.moved -= OnMoved;
            _pad.Model.ended -= OnEnded;
            _host.ProgramChanged -= Build;
            _host.ParameterChanged -= OnParameterChanged;
        }

        /// <summary>The choices are the graph's. An edit of the graph keeps what was chosen, by name.</summary>
        void Build()
        {
            _pad.ReleaseAll();
            var names = new List<string>();
            foreach (SoundParameter p in _host.Program.parameters) names.Add(p.name);
            string At(int i) => i < names.Count ? names[i] : None;
            string across = names.Contains(_acrossField.value) ? _acrossField.value : At(0);
            string up = names.Contains(_upField.value) && _upField.value != across ? _upField.value : At(across == At(1) ? 0 : 1);
            names.Add(None);
            _acrossField.choices = names;
            _upField.choices = new List<string>(names);
            Choose(across, up);
        }

        /// <summary>Puts two parameters on the pad, by their names; a name the graph does not have is none.</summary>
        public void Choose(string across, string up)
        {
            _across = across == None ? -1 : _host.Find(across);
            _up = up == None ? -1 : _host.Find(up);
            _acrossField.SetValueWithoutNotify(_across < 0 ? None : across);
            _upField.SetValueWithoutNotify(_up < 0 ? None : up);
            _moved = true;
            Flush();
        }

        void OnAcross(ChangeEvent<string> e) => Choose(e.newValue, _upField.value);
        void OnUp(ChangeEvent<string> e) => Choose(_acrossField.value, e.newValue);

        // The first finger has the pad: a second one would pull the same two values elsewhere.
        void OnStarted(PadTouch t)
        {
            if (_finger >= 0) return;
            _finger = t.pointerId;
            Send(t.position);
        }

        void OnMoved(PadTouch t)
        {
            if (t.pointerId == _finger) Send(t.position);
        }

        void OnEnded(PadTouch t)
        {
            if (t.pointerId == _finger) _finger = -1;
        }

        void Send(Vector2 at)
        {
            if (_across >= 0) _host.Stream(_across, _host.Table[_across].FromNormalised(at.x));
            if (_up >= 0) _host.Stream(_up, _host.Table[_up].FromNormalised(at.y));
        }

        void OnParameterChanged(int cell, float value) => _moved |= cell == _across || cell == _up;

        /// <summary>Once a frame: the moves of the finger, and the lines.</summary>
        public void Flush()
        {
            _pad.Flush();
            if (!_moved) return;
            _moved = false;
            if (_across >= 0) _lineX[0] = _host.Table[_across].ToNormalised(_host.Target(_across));
            if (_up >= 0) _lineY[0] = _host.Table[_up].ToNormalised(_host.Target(_up));
            _pad.SetGrid(null, _up >= 0 ? _lineY : null, _across >= 0 ? _lineX : null);
        }
    }
}
