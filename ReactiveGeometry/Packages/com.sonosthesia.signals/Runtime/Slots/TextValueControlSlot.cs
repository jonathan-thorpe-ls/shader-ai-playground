using System;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace Sonosthesia.Signals
{
    /// <summary>How a <see cref="TextValueControlSlot"/> argument is shown.</summary>
    public enum TextValueMode
    {
        /// <summary>The value rounded to a multiple of Step, through the format item ({0:0.0}).</summary>
        Number = 0,
        /// <summary>floor(value + Add): Add 1 turns an index from 0 into a count from 1.</summary>
        Integer = 1,
        /// <summary>A MIDI note as F#3 (60 is C4), rounded to the semitone.</summary>
        NoteName = 2,
        /// <summary>0 to 11 as C to B; below 0 as a dash.</summary>
        PitchClass = 3,
        /// <summary>Seconds as m:ss.</summary>
        Time = 4
    }

    [Serializable]
    public sealed class TextValueArgument
    {
        [Tooltip("Number: rounded to Step. Integer: floor(value + Add). Note Name: a MIDI note as F#3. Pitch Class: 0 to 11 as C to B. Time: seconds as m:ss.")]
        public TextValueMode mode = TextValueMode.Number;

        [Tooltip("Number mode: the value is rounded to a multiple of this before it is shown, and the text changes only when the rounded value does.")]
        public float step = 0.1f;

        [Tooltip("Integer mode: added before rounding down. 1 turns an index from 0 into a count from 1.")]
        public float add;
    }

    /// <summary>
    /// A TextMesh Pro text that shows up to four graph outputs through a
    /// .NET composite format (<c>bar {0} · beat {1} · {2:0} BPM</c>), and its
    /// colour. A write reduces the value to what would be displayed; the text
    /// is formatted only when that changes, so a value that moves below its
    /// step costs nothing.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [DefaultExecutionOrder(1100)]
    [AddComponentMenu("Sonosthesia/Text Value Control Slot")]
    public sealed class TextValueControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Color>
    {
        public const string ValueSlot = "text.value";
        public const string Value1Slot = "text.value1";
        public const string Value2Slot = "text.value2";
        public const string Value3Slot = "text.value3";
        public const string ColorSlot = "text.color";
        public const string AlphaSlot = "text.alpha";
        public const int ArgumentCount = 4;

        private const int ColorHandle = 4;
        private const int AlphaHandle = 5;
        private const long NoKey = long.MinValue;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(ValueSlot, ControlSlotInfo.Continuous<float>()),
            new(Value1Slot, ControlSlotInfo.Continuous<float>()),
            new(Value2Slot, ControlSlotInfo.Continuous<float>()),
            new(Value3Slot, ControlSlotInfo.Continuous<float>()),
            new(ColorSlot, ControlSlotInfo.Continuous<Color>()),
            new(AlphaSlot, ControlSlotInfo.Continuous<float>())
        };

        private static readonly string[] PitchClasses = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        private static string[] _noteNames;

        [SerializeField, Tooltip("Where the text goes. Default: the TextMesh Pro text on this GameObject.")]
        private TMP_Text text;

        [SerializeField, Tooltip("A .NET composite format: {0} to {3} are text.value to text.value3. 'bar {0} · beat {1} · {2:0} BPM'. Number arguments take a numeric format ({0:0.00}).")]
        private string format = "{0}";

        [SerializeField, Tooltip("How each of the four values is shown, in order.")]
        private TextValueArgument[] arguments =
        {
            new(), new(), new(), new()
        };

        private readonly long[] _keys = { NoKey, NoKey, NoKey, NoKey };
        private readonly object[] _formatArguments = new object[ArgumentCount];
        private bool _dirty = true;
        private bool _formatWarned;

        public string Format
        {
            get => format;
            set
            {
                format = value;
                _dirty = true;
                _formatWarned = false;
            }
        }

        public TMP_Text Text => text != null ? text : text = GetComponent<TMP_Text>();

        /// <summary>The text formatted last; null before the first.</summary>
        public string Shown { get; private set; }

        /// <summary>How many times the text was formatted.</summary>
        public int FormatCount { get; private set; }

        public TextValueArgument Argument(int index)
        {
            EnsureArguments();
            return arguments[index];
        }

        /// <summary>Sets the text, format and the first argument's mode, for builders.</summary>
        public void Configure(TMP_Text target, string textFormat, params TextValueMode[] modes)
        {
            text = target;
            Format = textFormat;
            EnsureArguments();
            for (int index = 0; index < modes.Length && index < ArgumentCount; index++)
                arguments[index].mode = modes[index];
            Invalidate();
        }

        /// <summary>Format again on the next update, after a change from code.</summary>
        public void Invalidate()
        {
            for (int index = 0; index < ArgumentCount; index++)
                _keys[index] = NoKey;
            _dirty = true;
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out handle, out info);

        public void Write(int handle, in float value)
        {
            if (!float.IsFinite(value))
                return;
            if (handle == AlphaHandle)
            {
                TMP_Text target = Text;
                float alpha = Mathf.Clamp01(value);
                if (target != null && target.alpha != alpha)
                    target.alpha = alpha;
                return;
            }
            if ((uint)handle >= ArgumentCount)
                return;
            EnsureArguments();
            long key = Key(arguments[handle], value);
            if (key != _keys[handle])
            {
                _keys[handle] = key;
                _dirty = true;
            }
        }

        public void Write(int handle, in Color value)
        {
            if (handle != ColorHandle || !float.IsFinite(value.r) || !float.IsFinite(value.g)
                || !float.IsFinite(value.b) || !float.IsFinite(value.a))
                return;
            TMP_Text target = Text;
            if (target != null && target.color != value)
                target.color = value;
        }

        /// <summary>What a value shows as, reduced to a number: equal keys show the same text.</summary>
        public static long Key(TextValueArgument argument, float value)
        {
            switch (argument.mode)
            {
                case TextValueMode.Integer:
                    return (long)Math.Floor((double)value + argument.add);
                case TextValueMode.NoteName:
                    return (long)Math.Round(value, MidpointRounding.AwayFromZero);
                case TextValueMode.PitchClass:
                    return value < 0 ? -1 : (long)Math.Round(value, MidpointRounding.AwayFromZero) % 12;
                case TextValueMode.Time:
                    return (long)Math.Floor(value);
                default:
                    return argument.step > 0
                        ? (long)Math.Round(value / (double)argument.step, MidpointRounding.AwayFromZero)
                        : BitConverter.DoubleToInt64Bits(value);
            }
        }

        /// <summary>The value a key stands for, as the format receives it.</summary>
        public static object Shows(TextValueArgument argument, long key)
        {
            if (key == NoKey)
                return argument.mode == TextValueMode.Number ? 0.0 : argument.mode == TextValueMode.Integer ? 0L : (object)string.Empty;
            switch (argument.mode)
            {
                case TextValueMode.Integer:
                    return key;
                case TextValueMode.NoteName:
                    return NoteName(key);
                case TextValueMode.PitchClass:
                    return key < 0 ? "–" : PitchClasses[(int)key];
                case TextValueMode.Time:
                {
                    long seconds = Math.Max(0, key);
                    return (seconds / 60).ToString(CultureInfo.InvariantCulture) + ":" +
                           (seconds % 60).ToString("00", CultureInfo.InvariantCulture);
                }
                default:
                    return argument.step > 0
                        ? Math.Round(key * (double)argument.step, 6)
                        : BitConverter.Int64BitsToDouble(key);
            }
        }

        /// <summary>A MIDI note number as a name: 60 is C4, 61 C#4.</summary>
        public static string NoteName(long note)
        {
            if (_noteNames == null)
            {
                _noteNames = new string[128];
                for (int index = 0; index < 128; index++)
                    _noteNames[index] = PitchClasses[index % 12] + (index / 12 - 1).ToString(CultureInfo.InvariantCulture);
            }
            if (note >= 0 && note < 128)
                return _noteNames[note];
            long octave = (long)Math.Floor(note / 12.0) - 1;
            int pitch = (int)(((note % 12) + 12) % 12);
            return PitchClasses[pitch] + octave.ToString(CultureInfo.InvariantCulture);
        }

        private void EnsureArguments()
        {
            if (arguments != null && arguments.Length == ArgumentCount)
                return;
            var resized = new TextValueArgument[ArgumentCount];
            for (int index = 0; index < ArgumentCount; index++)
                resized[index] = arguments != null && index < arguments.Length && arguments[index] != null
                    ? arguments[index]
                    : new TextValueArgument();
            arguments = resized;
        }

        private void OnEnable() => Invalidate();

        private void OnValidate()
        {
            EnsureArguments();
            _formatWarned = false;
            Invalidate();
        }

        private void LateUpdate() => Flush();

        /// <summary>Formats now if a shown value changed. Called after the target writes; for tests and custom drivers.</summary>
        public void Flush()
        {
            if (!_dirty)
                return;
            _dirty = false;
            EnsureArguments();
            for (int index = 0; index < ArgumentCount; index++)
                _formatArguments[index] = Shows(arguments[index], _keys[index]);
            string value;
            try
            {
                value = string.Format(CultureInfo.InvariantCulture, string.IsNullOrEmpty(format) ? "{0}" : format, _formatArguments);
            }
            catch (FormatException)
            {
                if (!_formatWarned)
                {
                    _formatWarned = true;
                    Debug.LogWarning($"{name}: Text Value format '{format}' is not a .NET composite format ({{0}} to {{3}}).", this);
                }
                return;
            }
            Shown = value;
            FormatCount++;
            TMP_Text target = Text;
            if (target != null && target.text != value)
                target.text = value;
        }
    }
}
