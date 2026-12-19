// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13, M16).

using System.Collections.Generic;
using Sonosthesia.Sound.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// What an environment's scene does with a pointer on its stage: <see cref="TouchDown"/> is
    /// offered every pointer first, with the camera's ray through it; a pointer it takes is its
    /// own until it lifts. A pointer it leaves goes to the <see cref="ListenerRig"/>, and if that
    /// pointer lifts soon and close to where it was pressed (a tap, not a drag), <see cref="Tap"/>
    /// is told where (M17: a tap on the water, where a drag on it turns the view).
    /// </summary>
    public interface IEnvironmentTouch
    {
        bool TouchDown(int pointerId, Ray ray);
        void TouchMove(int pointerId, Ray ray);
        void TouchUp(int pointerId);
        void Tap(Ray ray);
    }

    /// <summary>
    /// The band of an environment (phase 5 plan §5.13): put it beside the <see cref="PanelRenderer"/>
    /// that shows <c>EnvironmentBand.uxml</c> or, on a phone, <c>EnvironmentBandCompact.uxml</c>
    /// (chosen by a <c>SynthLayoutChooser</c>), with a <c>SceneMenu</c>. It binds, at each load of
    /// the document: the scene's title; the mood walker (<c>moodPrevious</c>, <c>moodName</c>,
    /// <c>moodNext</c>) to <see cref="EnvironmentDirector.Step"/>; the energy slider (<c>energy</c>)
    /// to <see cref="EnvironmentDirector.energy"/>; a lamp per emitter (<c>emitters</c>), lit by its
    /// peak; the meter (<c>meter</c>), fed by the loudest emitter. The element named <c>stage</c>
    /// covers the screen under the band and takes the pointers: each is offered to
    /// <see cref="touch"/> first; the first pointer it leaves turns the rig's view, a second one
    /// moves the rig.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class EnvironmentBand : MonoBehaviour
    {
        public string title = "Environment";
        public EnvironmentDirector director;
        public ListenerRig rig;
        [Tooltip("The camera the pointers' rays start from; empty: Camera.main.")]
        public Camera sceneCamera;
        [Tooltip("A component of the scene that implements IEnvironmentTouch; offered every pointer first.")]
        public MonoBehaviour touch;
        [Tooltip("Degrees the view turns per panel unit dragged.")]
        public float degreesPerUnit = 0.15f;
        [Tooltip("Metres the rig moves per panel unit dragged with a second pointer.")]
        public float metresPerUnit = 0.02f;
        [Tooltip("A lamp is lit from this peak (linear) up.")]
        public float lampFloor = 0.001f;
        [Tooltip("A pointer the scene left is a tap if it lifts within this many seconds...")]
        public float tapSeconds = 0.35f;
        [Tooltip("...having moved at most this many panel units in all.")]
        public float tapUnits = 10f;

        enum Owner { None, Scene, Look, Move }

        struct Pointer
        {
            public int id;
            public Owner owner;
            public Vector2 last;
            public float travelled, pressedAt;
        }

        /// <summary>Taps sent to the scene's touch handler.</summary>
        public int Taps { get; private set; }

        PanelRenderer _renderer;
        VisualElement _root, _stage;
        Label _title, _mood;
        Button _previous, _next;
        Slider _energy;
        VoiceLamps _lamps;
        Meter _meter;
        readonly List<Pointer> _pointers = new List<Pointer>(8);

        public VisualElement Root => _root;
        public VisualElement Stage => _stage;
        public Slider EnergySlider => _energy;
        public Label MoodLabel => _mood;
        public VoiceLamps Lamps => _lamps;
        IEnvironmentTouch Touch => touch as IEnvironmentTouch;

        void Awake()
        {
            _renderer = GetComponent<PanelRenderer>();
            _renderer.RegisterUIReloadCallback(OnReload);
            if (sceneCamera == null) sceneCamera = Camera.main;
        }

        void OnDestroy()
        {
            if (_renderer != null) _renderer.UnregisterUIReloadCallback(OnReload);
            Unbind();
        }

        void OnReload(PanelRenderer renderer, VisualElement root, int version)
        {
            Unbind();
            _root = root;
            _title = root.Q<Label>("sceneName");
            if (_title != null) _title.text = title;
            _mood = root.Q<Label>("moodName");
            _previous = root.Q<Button>("moodPrevious");
            _next = root.Q<Button>("moodNext");
            if (_previous != null) _previous.clicked += Previous;
            if (_next != null) _next.clicked += Next;
            _energy = root.Q<Slider>("energy");
            if (_energy != null)
            {
                _energy.lowValue = 0f;
                _energy.highValue = 1f;
                if (director != null) _energy.SetValueWithoutNotify(director.energy);
                _energy.RegisterValueChangedCallback(OnEnergy);
            }
            _lamps = root.Q<VoiceLamps>("emitters");
            if (_lamps != null && director != null) _lamps.count = Mathf.Max(1, director.emitters.Count);
            _meter = root.Q<Meter>("meter");
            _stage = root.Q("stage");
            if (_stage != null)
            {
                _stage.RegisterCallback<PointerDownEvent>(OnDown);
                _stage.RegisterCallback<PointerMoveEvent>(OnMove);
                _stage.RegisterCallback<PointerUpEvent>(OnUp);
                _stage.RegisterCallback<PointerCancelEvent>(OnCancel);
            }
        }

        void Unbind()
        {
            if (_previous != null) _previous.clicked -= Previous;
            if (_next != null) _next.clicked -= Next;
            _energy?.UnregisterValueChangedCallback(OnEnergy);
            if (_stage != null)
            {
                _stage.UnregisterCallback<PointerDownEvent>(OnDown);
                _stage.UnregisterCallback<PointerMoveEvent>(OnMove);
                _stage.UnregisterCallback<PointerUpEvent>(OnUp);
                _stage.UnregisterCallback<PointerCancelEvent>(OnCancel);
            }
            for (int i = _pointers.Count - 1; i >= 0; i--) Release(i);
            _root = _stage = null;
            _title = _mood = null;
            _previous = _next = null;
            _energy = null;
            _lamps = null;
            _meter = null;
        }

        void Previous() => director?.Step(-1);
        void Next() => director?.Step(1);

        void OnEnergy(ChangeEvent<float> e)
        {
            if (director != null) director.energy = Mathf.Clamp01(e.newValue);
        }

        // ---- Pointers ----

        /// <summary>The camera's ray through a position of the band's panel (top-left origin, panel units).</summary>
        public Ray PanelRay(Vector2 panelPosition)
        {
            Rect r = _root != null ? _root.worldBound : new Rect(0f, 0f, Screen.width, Screen.height);
            float x = r.width > 0f ? (panelPosition.x - r.xMin) / r.width : 0f;
            float y = r.height > 0f ? (panelPosition.y - r.yMin) / r.height : 0f;
            Camera c = sceneCamera != null ? sceneCamera : Camera.main;
            return c != null ? c.ScreenPointToRay(new Vector3(x * Screen.width, (1f - y) * Screen.height, 0f)) : new Ray(Vector3.zero, Vector3.forward);
        }

        /// <summary>The position in the band's panel of a world point (top-left origin, panel units).</summary>
        public Vector2 PanelPosition(Vector3 world)
        {
            Camera c = sceneCamera != null ? sceneCamera : Camera.main;
            Vector3 s = c.WorldToScreenPoint(world);
            Rect r = _root != null ? _root.worldBound : new Rect(0f, 0f, Screen.width, Screen.height);
            return new Vector2(r.xMin + s.x / Screen.width * r.width, r.yMin + (1f - s.y / Screen.height) * r.height);
        }

        int Find(int id)
        {
            for (int i = 0; i < _pointers.Count; i++) if (_pointers[i].id == id) return i;
            return -1;
        }

        bool Has(Owner owner)
        {
            for (int i = 0; i < _pointers.Count; i++) if (_pointers[i].owner == owner) return true;
            return false;
        }

        /// <summary>A pointer pressed at a panel position: offered to the scene, else the rig's look, else its move.</summary>
        public void PointerDown(int id, Vector2 panelPosition)
        {
            if (Find(id) >= 0) return;
            Owner owner;
            if (Touch != null && Touch.TouchDown(id, PanelRay(panelPosition))) owner = Owner.Scene;
            else if (!Has(Owner.Look)) owner = Owner.Look;
            else if (!Has(Owner.Move)) owner = Owner.Move;
            else owner = Owner.None;
            _pointers.Add(new Pointer { id = id, owner = owner, last = panelPosition, pressedAt = Time.unscaledTime });
        }

        public void PointerMove(int id, Vector2 panelPosition)
        {
            int i = Find(id);
            if (i < 0) return;
            Pointer p = _pointers[i];
            Vector2 delta = panelPosition - p.last;
            p.last = panelPosition;
            p.travelled += delta.magnitude;
            _pointers[i] = p;
            switch (p.owner)
            {
                case Owner.Scene: Touch?.TouchMove(id, PanelRay(panelPosition)); break;
                // Dragging right turns the view right; dragging up (panel y down) looks up.
                case Owner.Look: if (rig != null) rig.Look(new Vector2(delta.x, -delta.y) * degreesPerUnit); break;
                // A second pointer pushed up moves forward, to the right moves right.
                case Owner.Move: if (rig != null) rig.Move(new Vector2(delta.x, -delta.y) * metresPerUnit); break;
            }
        }

        public void PointerUp(int id)
        {
            int i = Find(id);
            if (i < 0) return;
            Pointer p = _pointers[i];
            Release(i);
            if (p.owner != Owner.Scene && p.travelled <= tapUnits && Time.unscaledTime - p.pressedAt <= tapSeconds && Touch != null)
            {
                Taps++;
                Touch.Tap(PanelRay(p.last));
            }
        }

        void Release(int i)
        {
            Pointer p = _pointers[i];
            _pointers.RemoveAt(i);
            if (p.owner == Owner.Scene) Touch?.TouchUp(p.id);
        }

        void OnDown(PointerDownEvent e)
        {
            PointerDown(e.pointerId, e.position);
            _stage.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnMove(PointerMoveEvent e) => PointerMove(e.pointerId, e.position);

        void OnUp(PointerUpEvent e)
        {
            PointerUp(e.pointerId);
            if (_stage.HasPointerCapture(e.pointerId)) _stage.ReleasePointer(e.pointerId);
        }

        void OnCancel(PointerCancelEvent e) => PointerUp(e.pointerId);

        // ---- Every frame ----

        void Update()
        {
            if (director == null) return;
            if (_mood != null)
            {
                string moodName = director.Mood != null ? director.Mood.name : "";
                if (_mood.text != moodName) _mood.text = moodName;
            }
            if (_energy != null && Mathf.Abs(_energy.value - director.energy) > 1e-4f) _energy.SetValueWithoutNotify(director.energy);
            List<SoundEmitter> emitters = director.emitters;
            if (_lamps != null)
            {
                int n = Mathf.Max(1, emitters.Count);
                if (_lamps.count != n) _lamps.count = n;
                for (int i = 0; i < emitters.Count && i < _lamps.count; i++)
                {
                    float peak = emitters[i] != null ? emitters[i].Peak : 0f;
                    _lamps.SetLamp(i, peak >= lampFloor ? VoiceLampState.Sounding : VoiceLampState.Free, Mathf.Clamp01(peak * 4f));
                }
            }
            if (_meter != null)
            {
                // The loudest emitter's peaks; the clamped samples of all of them, a count that only rises.
                SoundEmitter loudest = null;
                long clamped = 0;
                foreach (SoundEmitter e in emitters)
                {
                    if (e == null) continue;
                    clamped += e.ClampedSamples;
                    if (loudest == null || Mathf.Max(e.FramePeakLeft, e.FramePeakRight) > Mathf.Max(loudest.FramePeakLeft, loudest.FramePeakRight))
                        loudest = e;
                }
                if (loudest != null) _meter.Feed(loudest.FramePeakLeft, loudest.FramePeakRight, clamped, Time.unscaledDeltaTime);
            }
        }
    }
}
