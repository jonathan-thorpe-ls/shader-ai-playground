// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4 plan §5.2, M3 and M4).

using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// A note's own amount of each macro (Virtual Instrument phase 4 plan §5.2), added to the one all
    /// notes share: the note's routes read <c>clamp(shared + own)</c>. The amounts follow the rules of a
    /// note's offsets: in force from its first sample when sent with the note-on, ramped when streamed,
    /// kept by a note that waits for a stolen slot, and there through the release. They are kept apart
    /// from the note's destinations, whose numbers an instrument may have used up, and are addressed by
    /// numbers of their own from <see cref="FirstDestination"/>. What is worked out once for every note
    /// (the free modulators, the shared slots, the shapes that follow a macro) does not see them.
    /// </summary>
    public unsafe struct VoiceMacros
    {
        /// <summary>Macros a note can have an amount of.</summary>
        public const int Capacity = 8;
        /// <summary>The destination number of the first macro in a voice event: past every instrument's own destinations.</summary>
        public const int FirstDestination = 128;
        /// <summary>An amount goes this far either way: from one end of a macro's range to the other.</summary>
        public const float Limit = 2f;

        fixed float _value[Capacity];
        fixed float _target[Capacity];
        fixed float _step[Capacity];
        fixed int _left[Capacity];
        fixed float _pending[Capacity];
        bool _hasPending;

        /// <summary>Set while any amount is not 0 or moves; clear, a note costs what it did without them.</summary>
        public bool On { get; private set; }

        /// <summary>Whether a destination number is a macro's, and which (0-based).</summary>
        public static bool TryMacro(int destination, out int macro)
        {
            macro = destination - FirstDestination;
            return (uint)macro < Capacity;
        }

        /// <summary>A macro as the scale of a route: below 0 it closes the route, and does not turn it over.</summary>
        public static float AsScale(float macro) => math.max(0f, macro);

        /// <summary>The note's amount of a macro now.</summary>
        public float Amount(int macro) => On ? _value[macro] : 0f;

        /// <summary>A macro as this note has it.</summary>
        public float Of(int macro, float shared) => On ? math.clamp(shared + _value[macro], -1f, 1f) : shared;

        public void Clear()
        {
            On = false;
            for (int m = 0; m < Capacity; m++)
            {
                _value[m] = _target[m] = _step[m] = 0f;
                _left[m] = 0;
            }
        }

        public void ClearPending()
        {
            if (!_hasPending) return;
            for (int m = 0; m < Capacity; m++) _pending[m] = 0f;
            _hasPending = false;
        }

        public void Set(int macro, float amount, int updates)
        {
            int n = math.max(1, updates);
            _target[macro] = amount;
            _step[macro] = (amount - _value[macro]) / n;
            _left[macro] = n;
            On = true;
        }

        public void SetPending(int macro, float amount)
        {
            _pending[macro] = amount;
            _hasPending = true;
        }

        /// <summary>What was sent to the waiting note is in force from its first sample.</summary>
        public void TakePending()
        {
            if (!_hasPending) return;
            for (int m = 0; m < Capacity; m++)
            {
                _value[m] = _target[m] = _pending[m];
                _left[m] = 0;
                On |= _pending[m] != 0f;
            }
            ClearPending();
        }

        /// <summary>One control update.</summary>
        public void Advance()
        {
            if (!On) return;
            bool any = false;
            for (int m = 0; m < Capacity; m++)
            {
                if (_left[m] > 0)
                {
                    _value[m] += _step[m];
                    if (--_left[m] == 0) _value[m] = _target[m];
                    any = true;
                }
                else any |= _value[m] != 0f;
            }
            On = any;
        }
    }
}
