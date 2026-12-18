// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13 and §5.14, M17): ScrapeTable's timing of
// physics strikes (phase 4, M15; Design §9.4), for any number of resonators.

using System.Collections.Generic;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// Strikes found in physics steps, sent in the next <c>Update</c> at the step's place in the
    /// frame (Design §9.4): a collision callback runs inside a step and <see cref="Add"/> stamps it
    /// with <c>Time.fixedTimeAsDouble</c>; <see cref="Send"/>, called once a frame from
    /// <c>Update</c>, sends each at <c>FrameAfter(fixedTime − previous frame's time)</c>, so the
    /// spacing of the steps is kept in samples. Keeps the last <see cref="RecordCount"/> strikes
    /// sent, for the visuals (flash at the <c>Struck</c> event of the frame sent) and for tests.
    /// Nothing allocates once the lists have grown.
    /// </summary>
    public sealed class StepStrikes
    {
        public const int RecordCount = 256;

        /// <summary>A strike sent, with the clocks it was timed from.</summary>
        public struct Record
        {
            public ResonatorGenerator target;
            /// <summary>Whatever the scene numbers its strikers or bodies by.</summary>
            public int source;
            public float position, strength, impulse;
            /// <summary><c>Time.fixedTimeAsDouble</c> when it was found: the physics step's time.</summary>
            public double fixedTime;
            /// <summary>The offset from the previous frame's time it was sent at, in seconds.</summary>
            public double offset;
            /// <summary>The engine frame it was sent for; -1 if the resonator had no stream frame (not sent).</summary>
            public long frame;
            /// <summary><c>Time.frameCount</c> of the Update that sent it.</summary>
            public int renderedFrame;
        }

        readonly List<Record> _pending = new List<Record>(32);
        readonly Record[] _records = new Record[RecordCount];
        int _next;
        double _previousTime = -1;

        /// <summary>Strikes sent, and those dropped because the resonator had no stream frame yet.</summary>
        public long Sent { get; private set; }
        public long Dropped { get; private set; }
        public int RecordsHeld => (int)System.Math.Min(Sent + Dropped, RecordCount);

        /// <summary>The <paramref name="back"/>-th latest record (0 the latest).</summary>
        public Record Latest(int back) => _records[((_next - 1 - back) % RecordCount + RecordCount) % RecordCount];

        /// <summary>A strike found in the physics step running now (call from a collision callback or <c>FixedUpdate</c>).</summary>
        public void Add(ResonatorGenerator target, int source, float position, float strength, float impulse) =>
            AddAt(target, source, position, strength, impulse, Time.fixedTimeAsDouble);

        /// <summary>A strike stamped with a step's time given by the caller (tests).</summary>
        public void AddAt(ResonatorGenerator target, int source, float position, float strength, float impulse, double fixedTime)
        {
            if (target == null || strength <= 0f) return;
            _pending.Add(new Record { target = target, source = source, position = position, strength = strength, impulse = impulse, fixedTime = fixedTime });
        }

        /// <summary>Sends the strikes found since the last call. Call once a frame, from <c>Update</c>.</summary>
        public void Send()
        {
            double now = Time.timeAsDouble;
            double previous = _previousTime >= 0 ? _previousTime : now - Time.deltaTime;
            _previousTime = now;
            for (int i = 0; i < _pending.Count; i++)
            {
                Record r = _pending[i];
                r.offset = r.fixedTime - previous;
                r.frame = r.target != null ? r.target.FrameAfter(r.offset) : -1;
                r.renderedFrame = Time.frameCount;
                if (r.frame >= 0)
                {
                    r.target.StrikeAt(r.position, r.strength, r.frame);
                    Sent++;
                }
                else Dropped++;
                _records[_next] = r;
                _next = (_next + 1) % RecordCount;
            }
            _pending.Clear();
        }

        /// <summary>The source of the latest strike sent to <paramref name="target"/> for engine frame <paramref name="frame"/>, or -1.</summary>
        public int SourceOf(ResonatorGenerator target, long frame)
        {
            int held = RecordsHeld;
            for (int back = 0; back < held; back++)
            {
                Record r = Latest(back);
                if (r.target == target && r.frame == frame) return r.source;
            }
            return -1;
        }
    }
}
