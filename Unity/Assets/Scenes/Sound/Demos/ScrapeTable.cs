// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.7, M15).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;
using Random = System.Random;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// The <c>ScrapeTable</c> scene (phase 4 plan §5.7): objects in a scene play the scraped
    /// resonator. A pointer on the bar (a ray from the camera onto its collider) is a contact
    /// (<see cref="ScrapeTableMapping.Pointer"/>), four at once. <see cref="Drop"/> lets marbles
    /// fall on the bar: a landing is a strike, timed from the physics step it happened in, and a
    /// marble resting on the bar, rolling or sliding, is a contact. Back from the resonator through
    /// <see cref="ResonatorState"/>: a line along the bar draws the standing wave of the modes, the
    /// bars behind follow the band energies, a marble flashes at its <c>Struck</c> event, and a
    /// mark at each pointer's hit point grows with its contact's excitation.
    /// <para>
    /// <b>Strike times.</b> A collision callback runs inside a physics step, where <c>Time.time</c>
    /// reads that step's time (<c>Time.fixedTime</c>), so a landing is stamped with
    /// <c>Time.fixedTimeAsDouble</c> and sent in the next <c>Update</c> at
    /// <c>FrameAfter(fixedTime - time of the previous frame)</c>: the steps of a frame lie between
    /// the previous frame's time and this one's, so the offsets are positive, within one frame, and
    /// keep the steps' spacing in samples. A negative offset from the end of the frame would be
    /// clamped by <c>FrameAfter</c> at half the lead.
    /// </para>
    /// </summary>
    public sealed class ScrapeTable : MonoBehaviour
    {
        public const int MaxPointers = 4;
        /// <summary>Points of the standing wave along the bar.</summary>
        public const int WavePoints = 97;
        /// <summary>The wave is scaled by the larger of its peak and this.</summary>
        public const float WaveFloor = 0.05f;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public ResonatorGenerator resonator;
        public ResonatorState state;
        [Tooltip("The bar the pointers and marbles play: its collider's long axis is local x.")]
        public BoxCollider bar;
        [Tooltip("The camera the pointers' rays start from; empty: Camera.main.")]
        public Camera sceneCamera;
        [Tooltip("The band; its document's element named stage takes the pointers, and its buttons drop and clear call Drop and Clear.")]
        public ResonatorPanel band;
        [Tooltip("An inactive marble, copied by Drop.")]
        public ScrapeMarble marbleTemplate;
        public Transform marbleParent;
        public LineRenderer waveLine;
        [Tooltip("The eight bars that follow the band energies, lowest band first.")]
        public Transform[] bars = new Transform[BandEnergyMeter.Bands];
        [Tooltip("One mark per pointer, shown at its hit point.")]
        public Transform[] pointerMarks = new Transform[MaxPointers];
        public ScrapeTableMapping mapping = ScrapeTableMapping.Default;

        [Header("Marbles")]
        [Tooltip("Marbles per Drop.")]
        public int dropCount = 3;
        [Tooltip("Marbles kept at most; a drop beyond this removes the oldest.")]
        public int maxMarbles = 12;
        [Tooltip("Height above the bar a marble is dropped from, in metres (lowest, highest).")]
        public Vector2 dropHeight = new Vector2(0.2f, 0.5f);
        [Tooltip("Speed along the bar, in metres per second, a dropped marble starts with, either way (lowest, highest): it rolls after landing.")]
        public Vector2 rollSpeed = new Vector2(0.03f, 0.15f);
        [Tooltip("Seconds a marble must stay on the bar before it is a contact (a bounce is not).")]
        public float settleSeconds = 0.12f;
        [Tooltip("Speed along the bar, in metres per second, below which a marble on it is still: a still marble begins no contact.")]
        public float stillSpeed = 0.01f;
        [Tooltip("Seconds a marble must be still before its contact ends, giving its slot back.")]
        public float stillSeconds = 0.3f;
        public int seed = 7;

        [Header("Followers")]
        [Tooltip("Seconds over which a pointer's speed is smoothed.")]
        public float speedSmoothing = 0.05f;
        [Tooltip("Height of the wave at its largest, in metres.")]
        public float waveHeight = 0.08f;
        [Tooltip("Height of the wave's line above the bar's top, in metres.")]
        public float waveLift = 0.01f;
        [Tooltip("Diameter of a pointer's mark at excitation 0 and 1, in metres.")]
        public Vector2 markSizes = new Vector2(0.02f, 0.07f);
        public Color marbleColour = new Color(0.75f, 0.8f, 0.9f);
        public Color flashColour = new Color(1f, 0.75f, 0.3f);
        public float flashSeconds = 0.35f;
        [Tooltip("Height of a band bar at 0 dB, in metres.")]
        public float barHeight = 0.5f;
        [Tooltip("Band level, in dB, of an empty bar.")]
        public float barFloorDb = -60f;

        /// <summary>A strike sent, with the clocks it was timed from.</summary>
        public struct StrikeRecord
        {
            /// <summary>The marble's number, or 0 for a strike sent through <see cref="StrikeFromStep"/>.</summary>
            public int marble;
            public float position, strength, impulse;
            /// <summary><c>Time.fixedTimeAsDouble</c> in the collision callback: the physics step's time.</summary>
            public double fixedTime;
            /// <summary><c>Time.timeAsDouble</c> read in the same callback.</summary>
            public double timeInCallback;
            /// <summary>The offset from the previous frame's time it was sent with, in seconds.</summary>
            public double offset;
            /// <summary>The engine frame it was sent for; -1 if the resonator had no stream frame.</summary>
            public long frame;
            /// <summary><c>Time.frameCount</c> of the Update that sent it.</summary>
            public int renderedFrame;
        }

        struct Pending
        {
            public ScrapeMarble marble;
            public float position, strength, impulse;
            public double fixedTime, timeInCallback;
        }

        struct PointerTrack
        {
            public int pointerId;
            public bool active;
            public Ray ray;
            public bool onBar;
            public Vector3 lastPoint;
            public float speed;
            public int contactId;
            public ScrapeContact contact;
        }

        readonly List<ScrapeMarble> _marbles = new List<ScrapeMarble>();
        readonly List<Pending> _pending = new List<Pending>(32);
        readonly List<StrikeRecord> _strikes = new List<StrikeRecord>(256);
        readonly PointerTrack[] _pointers = new PointerTrack[MaxPointers];
        readonly Vector3[] _wavePositions = new Vector3[WavePoints];
        readonly float[] _wave = new float[WavePoints];
        readonly float[] _barLevels = new float[BandEnergyMeter.Bands];
        readonly List<ScrapeMarble> _toRemove = new List<ScrapeMarble>();
        MaterialPropertyBlock _block;
        Random _random;
        double _previousTime = -1;
        int _dropped;
        VisualElement _boundRoot, _stage;
        Button _dropButton, _clearButton;

        /// <summary>A contact ended by the table, for tests: the frame its end was sent for.</summary>
        public struct ContactEnd
        {
            public int contactId;
            public long frame;
            public int renderedFrame;
            public bool pointer;
        }

        readonly List<ContactEnd> _ends = new List<ContactEnd>(256);

        struct Ending
        {
            public int contactId;
            public bool pointer;
        }

        readonly List<Ending> _endings = new List<Ending>(16);
        /// <summary>Every contact the table ended, in order.</summary>
        public IReadOnlyList<ContactEnd> ContactEnds => _ends;
        public IReadOnlyList<ScrapeMarble> Marbles => _marbles;
        /// <summary>Every strike sent, in order.</summary>
        public IReadOnlyList<StrikeRecord> StrikeLog => _strikes;
        public int StrikesSent { get; private set; }
        public int Flashes { get; private set; }
        public int ContactsStarted { get; private set; }
        /// <summary>Contacts begun by marbles resting on the bar.</summary>
        public int SlidingContactsStarted { get; private set; }
        /// <summary>The element of the band that takes the pointers, once bound.</summary>
        public VisualElement Stage => _stage;
        public VisualElement BandRoot => _boundRoot;

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            _random = new Random(seed);
            if (resonator == null) resonator = GetComponent<ResonatorGenerator>();
            if (state == null) state = GetComponent<ResonatorState>();
            if (sceneCamera == null) sceneCamera = Camera.main;
            if (waveLine != null)
            {
                waveLine.useWorldSpace = true;
                waveLine.positionCount = WavePoints;
            }
            for (int b = 0; b < bars.Length; b++)
            {
                if (bars[b] == null || !bars[b].TryGetComponent(out Renderer r)) continue;
                Color c = Color.HSVToRGB(Mathf.Lerp(0.02f, 0.62f, b / (float)Mathf.Max(1, bars.Length - 1)), 0.65f, 0.55f);
                _block.Clear();
                _block.SetColor(BaseColorId, c);
                _block.SetColor(EmissionColorId, c * 0.3f);
                r.SetPropertyBlock(_block);
            }
            foreach (Transform mark in pointerMarks)
                if (mark != null) mark.gameObject.SetActive(false);
        }

        void OnEnable()
        {
            if (state != null) state.Struck += OnStruck;
        }

        void OnDisable()
        {
            if (state != null) state.Struck -= OnStruck;
            for (int i = 0; i < _pointers.Length; i++) EndPointerContact(ref _pointers[i]);
            foreach (ScrapeMarble m in _marbles) EndMarbleContact(m);
            // No Update follows: the ends go now.
            if (resonator != null) SendEndings(resonator.StreamFrame);
            else _endings.Clear();
            UnbindBand();
        }

        // ---- Pointers ----

        /// <summary>A pointer pressed at a ray from the camera. False when four pointers are down already.</summary>
        public bool PointerDown(int pointerId, Ray ray)
        {
            int free = -1;
            for (int i = 0; i < _pointers.Length; i++)
            {
                if (_pointers[i].active && _pointers[i].pointerId == pointerId) return true;
                if (!_pointers[i].active && free < 0) free = i;
            }
            if (free < 0) return false;
            _pointers[free] = new PointerTrack { pointerId = pointerId, active = true, ray = ray };
            return true;
        }

        public void PointerMove(int pointerId, Ray ray)
        {
            for (int i = 0; i < _pointers.Length; i++)
                if (_pointers[i].active && _pointers[i].pointerId == pointerId) _pointers[i].ray = ray;
        }

        public void PointerUp(int pointerId)
        {
            for (int i = 0; i < _pointers.Length; i++)
            {
                if (!_pointers[i].active || _pointers[i].pointerId != pointerId) continue;
                EndPointerContact(ref _pointers[i]);
                _pointers[i].active = false;
                if (pointerMarks[i] != null) pointerMarks[i].gameObject.SetActive(false);
            }
        }

        /// <summary>The contact a pointer holds; 0 when it has none (not down, or off the bar).</summary>
        public int PointerContactId(int pointerId)
        {
            for (int i = 0; i < _pointers.Length; i++)
                if (_pointers[i].active && _pointers[i].pointerId == pointerId) return _pointers[i].contactId;
            return 0;
        }

        /// <summary>What a pointer's contact was last sent, from <see cref="mapping"/>.</summary>
        public bool TryGetPointerContact(int pointerId, out ScrapeContact contact)
        {
            for (int i = 0; i < _pointers.Length; i++)
                if (_pointers[i].active && _pointers[i].pointerId == pointerId && _pointers[i].contactId > 0)
                {
                    contact = _pointers[i].contact;
                    return true;
                }
            contact = default;
            return false;
        }

        /// <summary>Place along (0..1) and across (-1..1) the bar of a world point, in the collider's frame.</summary>
        public Vector2 BarCoordinates(Vector3 world)
        {
            Vector3 local = bar.transform.InverseTransformPoint(world) - bar.center;
            Vector3 size = bar.size;
            return new Vector2(local.x / size.x + 0.5f, size.z > 0f ? 2f * local.z / size.z : 0f);
        }

        /// <summary>The world point at a place along (0..1) and across (-1..1) the bar's top.</summary>
        public Vector3 BarPoint(float along, float across = 0f, float above = 0f)
        {
            Vector3 size = bar.size;
            Vector3 local = bar.center + new Vector3((along - 0.5f) * size.x, 0.5f * size.y, 0.5f * across * size.z);
            return bar.transform.TransformPoint(local) + Vector3.up * above;
        }

        void UpdatePointers(long frame, float dt)
        {
            float smoothing = speedSmoothing > 0f && dt > 0f ? 1f - Mathf.Exp(-dt / speedSmoothing) : 1f;
            for (int i = 0; i < _pointers.Length; i++)
            {
                ref PointerTrack p = ref _pointers[i];
                Transform mark = pointerMarks[i];
                if (!p.active)
                {
                    continue;
                }
                bool hit = bar.Raycast(p.ray, out RaycastHit h, 100f);
                if (!hit)
                {
                    EndPointerContact(ref p);
                    p.onBar = false;
                    p.speed = 0f;
                    if (mark != null) mark.gameObject.SetActive(false);
                    continue;
                }
                if (p.onBar && dt > 0f) p.speed += (Vector3.Distance(h.point, p.lastPoint) / dt - p.speed) * smoothing;
                p.onBar = true;
                p.lastPoint = h.point;
                Vector2 c = BarCoordinates(h.point);
                p.contact = mapping.Pointer(c.x, c.y, p.speed);
                if (p.contactId <= 0)
                {
                    // A pointer comes first: with every slot taken, the stillest marble gives its up.
                    if (frame >= 0 && ContactsInUse() >= ScrapedResonator.MaxContacts) EndStillestMarbleContact();
                    if (frame < 0 || ContactsInUse() >= ScrapedResonator.MaxContacts) continue;
                    p.contactId = resonator.ContactOnAt(p.contact.position, p.contact.pressure, frame);
                    if (p.contactId <= 0) continue;
                    ContactsStarted++;
                }
                resonator.StreamContact(p.contactId, ContactParam.Speed, p.contact.speed);
                resonator.StreamContact(p.contactId, ContactParam.Pressure, p.contact.pressure);
                resonator.StreamContact(p.contactId, ContactParam.Position, p.contact.position);
                if (mark != null)
                {
                    float excitation = state != null && state.TryGetContact(p.contactId, out ContactState cs) ? cs.excitationPeak : 0f;
                    mark.gameObject.SetActive(true);
                    mark.position = h.point;
                    mark.localScale = Vector3.one * Mathf.Lerp(markSizes.x, markSizes.y, Mathf.Clamp01(excitation));
                }
            }
        }

        void EndPointerContact(ref PointerTrack p)
        {
            if (p.contactId <= 0) return;
            _endings.Add(new Ending { contactId = p.contactId, pointer = true });
            p.contactId = 0;
        }

        /// <summary>
        /// Sends the contact ends asked for since the last call. A contact is ended from many places
        /// (a pointer lifted by UI Toolkit or a script, a marble removed by a button, a drop, a
        /// coroutine) and some run after the generator has sent this frame's events to the audio
        /// thread: an end sent there would wait for the next frame and, after a stall, arrive late.
        /// So ends are queued and sent from <see cref="Update"/>, at its stream frame.
        /// </summary>
        void SendEndings(long frame)
        {
            for (int i = 0; i < _endings.Count; i++)
            {
                Ending e = _endings[i];
                if (frame >= 0)
                {
                    _ends.Add(new ContactEnd { contactId = e.contactId, frame = frame, renderedFrame = Time.frameCount, pointer = e.pointer });
                    resonator.ContactOffAt(e.contactId, frame);
                }
                else resonator.ContactOff(e.contactId);
            }
            _endings.Clear();
        }

        int ContactsInUse()
        {
            int n = 0;
            for (int i = 0; i < _pointers.Length; i++) if (_pointers[i].active && _pointers[i].contactId > 0) n++;
            foreach (ScrapeMarble m in _marbles) if (m != null && m.ContactId > 0) n++;
            return n;
        }

        // ---- Marbles ----

        /// <summary>Drops <see cref="dropCount"/> marbles at random places over the bar.</summary>
        public void Drop()
        {
            for (int k = 0; k < dropCount; k++)
            {
                float along = (float)(0.1 + 0.8 * _random.NextDouble());
                float across = (float)(_random.NextDouble() - 0.5) * 0.5f;
                float height = Mathf.Lerp(dropHeight.x, dropHeight.y, (float)_random.NextDouble());
                float roll = Mathf.Lerp(rollSpeed.x, rollSpeed.y, (float)_random.NextDouble()) * (_random.NextDouble() < 0.5 ? -1f : 1f);
                DropAt(along, height, across, roll);
            }
        }

        /// <summary>Drops one marble from a height above a place on the bar, moving along the bar at <paramref name="roll"/> metres per second.</summary>
        public ScrapeMarble DropAt(float along, float height, float across = 0f, float roll = 0f)
        {
            if (marbleTemplate == null) return null;
            while (_marbles.Count >= Mathf.Max(1, maxMarbles)) Remove(_marbles[0]);
            float radius = marbleTemplate.transform.localScale.x * 0.5f;
            ScrapeMarble m = Instantiate(marbleTemplate, BarPoint(along, across, height + radius), Quaternion.identity, marbleParent);
            m.name = "Marble " + (++_dropped);
            m.Number = _dropped;
            m.table = this;
            m.gameObject.SetActive(true);
            if (roll != 0f) m.Body.linearVelocity = bar.transform.right * roll;
            _marbles.Add(m);
            return m;
        }

        /// <summary>Removes every marble.</summary>
        public void Clear()
        {
            while (_marbles.Count > 0) Remove(_marbles[_marbles.Count - 1]);
        }

        void Remove(ScrapeMarble m)
        {
            _marbles.Remove(m);
            if (m == null) return;
            EndMarbleContact(m);
            for (int i = _pending.Count - 1; i >= 0; i--)
                if (_pending[i].marble == m) _pending.RemoveAt(i);
            Destroy(m.gameObject);
        }

        internal void MarbleHit(ScrapeMarble m, Collision c)
        {
            if (c.collider != bar) return;
            m.touchingSince = Time.fixedTimeAsDouble;
            m.awaitingImpact = true;
            TryStrike(m, c);
        }

        /// <summary>
        /// A landing is the first step of a touch whose impulse is a strike: with short physics steps
        /// the contact is made within the contact offset, before the bodies meet, and its first
        /// step's impulse is 0; the impact comes in a following step (<c>OnCollisionStay</c>).
        /// </summary>
        void TryStrike(ScrapeMarble m, Collision c)
        {
            if (!m.awaitingImpact || c.contactCount == 0) return;
            float impulse = c.impulse.magnitude;
            float strength = mapping.StrikeStrength(impulse);
            if (strength <= 0f) return;
            m.awaitingImpact = false;
            float along = Mathf.Clamp01(BarCoordinates(c.GetContact(0).point).x);
            _pending.Add(new Pending
            {
                marble = m, position = along, strength = strength, impulse = impulse,
                fixedTime = Time.fixedTimeAsDouble, timeInCallback = Time.timeAsDouble,
            });
        }

        internal void MarbleStay(ScrapeMarble m, Collision c)
        {
            if (c.collider != bar || c.contactCount == 0) return;
            if (m.touchingSince < 0) m.touchingSince = Time.fixedTimeAsDouble;
            if (Time.fixedTimeAsDouble - m.touchingSince < settleSeconds)
            {
                TryStrike(m, c);
                return;
            }
            m.awaitingImpact = false;
            ContactPoint contact = c.GetContact(0);
            Vector3 normal = contact.normal;
            Vector3 v = m.Body.linearVelocity;
            Vector3 tangential = v - Vector3.Dot(v, normal) * normal;
            float normalForce = Time.fixedDeltaTime > 0f ? Mathf.Abs(Vector3.Dot(c.impulse, normal)) / Time.fixedDeltaTime : 0f;
            float weight = m.Body.mass * Physics.gravity.magnitude;
            m.Slide = mapping.Slide(BarCoordinates(contact.point).x, tangential.magnitude, normalForce, weight);
            m.Sliding = true;
        }

        internal void MarbleLeft(ScrapeMarble m, Collision c)
        {
            if (c.collider != bar) return;
            m.touchingSince = -1;
            m.awaitingImpact = false;
            m.Sliding = false;
        }

        /// <summary>
        /// Sends a strike timed from a physics step, as a landing is: in the next Update, at
        /// <c>FrameAfter(fixedTime - previous frame's time)</c>. For tests of the timing without a collision.
        /// </summary>
        public void StrikeFromStep(float position, float strength, double fixedTime) =>
            _pending.Add(new Pending { position = position, strength = strength, fixedTime = fixedTime, timeInCallback = Time.timeAsDouble });

        void SendStrikes(double previousTime)
        {
            for (int i = 0; i < _pending.Count; i++)
            {
                Pending p = _pending[i];
                double offset = p.fixedTime - previousTime;
                long frame = resonator.FrameAfter(offset);
                if (frame >= 0) resonator.StrikeAt(p.position, p.strength, frame);
                StrikesSent++;
                if (p.marble != null) p.marble.Strikes++;
                _strikes.Add(new StrikeRecord
                {
                    marble = p.marble != null ? p.marble.Number : 0,
                    position = p.position, strength = p.strength, impulse = p.impulse,
                    fixedTime = p.fixedTime, timeInCallback = p.timeInCallback,
                    offset = offset, frame = frame, renderedFrame = Time.frameCount,
                });
            }
            _pending.Clear();
        }

        void UpdateMarbles(long frame, float dt)
        {
            _toRemove.Clear();
            float flashFall = flashSeconds > 0f ? dt / flashSeconds : 1f;
            foreach (ScrapeMarble m in _marbles)
            {
                if (m == null) { _toRemove.Add(m); continue; }
                if (m.transform.position.y < bar.transform.position.y - 2f) { _toRemove.Add(m); continue; }
                bool moving = m.Sliding && m.Slide.speed * mapping.slideFullSpeed >= stillSpeed;
                m.stillFor = moving ? 0f : m.stillFor + dt;
                if (moving && m.ContactId <= 0 && frame >= 0 && ContactsInUse() < ScrapedResonator.MaxContacts)
                {
                    m.ContactId = resonator.ContactOnAt(m.Slide.position, m.Slide.pressure, frame);
                    if (m.ContactId > 0)
                    {
                        ContactsStarted++;
                        SlidingContactsStarted++;
                    }
                }
                if (m.ContactId > 0)
                {
                    if (!m.Sliding || m.stillFor >= stillSeconds) EndMarbleContact(m);
                    else
                    {
                        resonator.StreamContact(m.ContactId, ContactParam.Speed, m.Slide.speed);
                        resonator.StreamContact(m.ContactId, ContactParam.Pressure, m.Slide.pressure);
                        resonator.StreamContact(m.ContactId, ContactParam.Position, m.Slide.position);
                    }
                }
                m.flash = Mathf.Max(0f, m.flash - flashFall);
                Renderer r = m.Renderer;
                if (r == null) continue;
                Color colour = Color.Lerp(marbleColour, flashColour, m.flash);
                _block.Clear();
                _block.SetColor(BaseColorId, colour);
                _block.SetColor(EmissionColorId, flashColour * (2f * m.flash));
                r.SetPropertyBlock(_block);
            }
            foreach (ScrapeMarble m in _toRemove) Remove(m);
        }

        void EndMarbleContact(ScrapeMarble m)
        {
            if (m == null || m.ContactId <= 0) return;
            _endings.Add(new Ending { contactId = m.ContactId, pointer = false });
            m.ContactId = 0;
        }

        void EndStillestMarbleContact()
        {
            ScrapeMarble stillest = null;
            foreach (ScrapeMarble m in _marbles)
            {
                if (m == null || m.ContactId <= 0) continue;
                if (stillest == null || m.stillFor > stillest.stillFor
                    || (m.stillFor == stillest.stillFor && m.Slide.speed < stillest.Slide.speed)) stillest = m;
            }
            EndMarbleContact(stillest);
        }

        void OnStruck(VoiceEvent e)
        {
            // The strike's record has the frame it was sent for; the marble that made it flashes.
            for (int i = _strikes.Count - 1; i >= 0; i--)
            {
                if (_strikes[i].frame != e.frame) continue;
                int number = _strikes[i].marble;
                foreach (ScrapeMarble m in _marbles)
                {
                    if (m == null || m.Number != number) continue;
                    m.flash = 1f;
                    m.Flashes++;
                    Flashes++;
                }
                return;
            }
        }

        // ---- The band ----

        void BindBand()
        {
            VisualElement root = band != null ? band.Root : null;
            if (root == _boundRoot) return;
            UnbindBand();
            _boundRoot = root;
            if (root == null) return;
            _stage = root.Q("stage");
            if (_stage != null)
            {
                _stage.RegisterCallback<PointerDownEvent>(OnStageDown);
                _stage.RegisterCallback<PointerMoveEvent>(OnStageMove);
                _stage.RegisterCallback<PointerUpEvent>(OnStageUp);
                _stage.RegisterCallback<PointerCancelEvent>(OnStageCancel);
            }
            _dropButton = root.Q<Button>("drop");
            _clearButton = root.Q<Button>("clear");
            if (_dropButton != null) _dropButton.clicked += Drop;
            if (_clearButton != null) _clearButton.clicked += Clear;
        }

        void UnbindBand()
        {
            if (_stage != null)
            {
                _stage.UnregisterCallback<PointerDownEvent>(OnStageDown);
                _stage.UnregisterCallback<PointerMoveEvent>(OnStageMove);
                _stage.UnregisterCallback<PointerUpEvent>(OnStageUp);
                _stage.UnregisterCallback<PointerCancelEvent>(OnStageCancel);
            }
            if (_dropButton != null) _dropButton.clicked -= Drop;
            if (_clearButton != null) _clearButton.clicked -= Clear;
            _stage = null;
            _dropButton = _clearButton = null;
            _boundRoot = null;
        }

        /// <summary>The camera's ray through a position of the band's panel (top-left origin, panel units).</summary>
        public Ray PanelRay(Vector2 panelPosition)
        {
            Rect r = _boundRoot != null ? _boundRoot.worldBound : new Rect(0f, 0f, Screen.width, Screen.height);
            float x = r.width > 0f ? (panelPosition.x - r.xMin) / r.width : 0f;
            float y = r.height > 0f ? (panelPosition.y - r.yMin) / r.height : 0f;
            return sceneCamera.ScreenPointToRay(new Vector3(x * Screen.width, (1f - y) * Screen.height, 0f));
        }

        /// <summary>The position in the band's panel of a world point (top-left origin, panel units), for tests.</summary>
        public Vector2 PanelPosition(Vector3 world)
        {
            Vector3 s = sceneCamera.WorldToScreenPoint(world);
            Rect r = _boundRoot != null ? _boundRoot.worldBound : new Rect(0f, 0f, Screen.width, Screen.height);
            return new Vector2(r.xMin + s.x / Screen.width * r.width, r.yMin + (1f - s.y / Screen.height) * r.height);
        }

        void OnStageDown(PointerDownEvent e)
        {
            if (!PointerDown(e.pointerId, PanelRay(e.position))) return;
            _stage.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnStageMove(PointerMoveEvent e) => PointerMove(e.pointerId, PanelRay(e.position));

        void OnStageUp(PointerUpEvent e)
        {
            PointerUp(e.pointerId);
            if (_stage.HasPointerCapture(e.pointerId)) _stage.ReleasePointer(e.pointerId);
        }

        void OnStageCancel(PointerCancelEvent e) => PointerUp(e.pointerId);

        // ---- Every frame ----

        void Update()
        {
            BindBand();
            if (resonator == null || bar == null) return;
            double now = Time.timeAsDouble;
            double previous = _previousTime >= 0 ? _previousTime : now - Time.deltaTime;
            _previousTime = now;
            long frame = resonator.StreamFrame;
            SendEndings(frame);
            SendStrikes(previous);
            float dt = Time.unscaledDeltaTime;
            UpdatePointers(frame, dt);
            UpdateMarbles(frame, dt);
            SendEndings(frame);
            UpdateWave();
            UpdateBars(dt);
        }

        void UpdateWave()
        {
            if (waveLine == null || state == null) return;
            int modes = state.ModeCount;
            IReadOnlyList<float> levels = state.ModeLevels;
            float largest = 0f;
            for (int i = 0; i < WavePoints; i++)
            {
                float x = i / (float)(WavePoints - 1);
                float sum = 0f;
                for (int k = 0; k < modes; k++) sum += levels[k] * Mathf.Sin(Mathf.PI * (k + 1) * x);
                _wave[i] = sum;
                largest = Mathf.Max(largest, Mathf.Abs(sum));
            }
            float scale = waveHeight / Mathf.Max(largest, WaveFloor);
            for (int i = 0; i < WavePoints; i++)
                _wavePositions[i] = BarPoint(i / (float)(WavePoints - 1), 0f, waveLift + waveHeight + _wave[i] * scale);
            waveLine.SetPositions(_wavePositions);
        }

        /// <summary>The largest |sum of mode levels| along the bar in the last frame, before scaling.</summary>
        public float WavePeak
        {
            get
            {
                float largest = 0f;
                for (int i = 0; i < WavePoints; i++) largest = Mathf.Max(largest, Mathf.Abs(_wave[i]));
                return largest;
            }
        }

        void UpdateBars(float dt)
        {
            if (bars == null || state == null) return;
            float fall = Mathf.Exp(-dt / 0.12f);
            for (int b = 0; b < bars.Length && b < BandEnergyMeter.Bands; b++)
            {
                if (bars[b] == null) continue;
                float level = Mathf.Clamp01((state.BandDb(b) - barFloorDb) / -barFloorDb);
                _barLevels[b] = Mathf.Max(level, _barLevels[b] * fall);
                float h = Mathf.Max(0.005f, barHeight * _barLevels[b]);
                Vector3 s = bars[b].localScale;
                bars[b].localScale = new Vector3(s.x, h, s.z);
                Vector3 p = bars[b].localPosition;
                bars[b].localPosition = new Vector3(p.x, h * 0.5f, p.z);
            }
        }
    }
}
