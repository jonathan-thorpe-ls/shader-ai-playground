using System;
using System.Globalization;
using System.Text;
using Sonosthesia.Xas;
using UnityEngine;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>
    /// Text from the metadata of the playing file: its key, title, form or
    /// tempo. Constant for a file; set again when another file plays.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Signals/XAS Metadata Text")]
    public sealed class Xas2MetadataText : Xas2TextBehaviour
    {
        [SerializeField, Tooltip("A path in the file's metadata, parts separated by dots: harmony.key, structure.form, metre.tempo. The file's Inspector lists its metadata.")]
        private string key = "harmony.key";

        [SerializeField, Tooltip("A .NET composite format with the value as {0}: 'Key: {0}', '{0:0} BPM'. A list is joined with commas.")]
        private string format = "{0}";

        private string _text;

        public string Key { get => key; set { key = value; Invalidate(); } }
        public string Format { get => format; set { format = value; Invalidate(); } }

        protected override string Kind => "XAS Metadata Text";

        /// <summary>Sets every field at once, for builders.</summary>
        public void Configure(ControlSignalTarget signalTarget, string metadataKey, string textFormat = "{0}")
        {
            Target = signalTarget;
            key = metadataKey;
            format = textFormat;
            Invalidate();
        }

        protected override bool Prepare(Xas2File file, Xas2ClipRange range, out string problem)
        {
            _text = null;
            return TryText(file.Catalogue.Metadata, key, format, out _text, out problem);
        }

        /// <summary>The text of a metadata path through a format, or false and why. Allocates.</summary>
        public static bool TryText(Xas2JsonValue metadata, string path, string format, out string text, out string problem)
        {
            text = null;
            problem = null;
            if (string.IsNullOrWhiteSpace(path))
            {
                problem = "no Key: name a path in the file's metadata, such as harmony.key.";
                return false;
            }
            path = path.Trim();
            Xas2JsonValue found = metadata.Path(path);
            object value;
            if (found.IsString)
                value = found.AsString();
            else if (found.IsNumber)
                value = found.AsDouble();
            else if (found.IsBoolean)
                value = found.AsBool();
            else if (found.IsArray)
            {
                var builder = new StringBuilder();
                for (int index = 0; index < found.Count; index++)
                {
                    if (index > 0)
                        builder.Append(", ");
                    Xas2JsonValue item = found[index];
                    builder.Append(item.IsString ? item.AsString()
                        : item.IsNumber ? item.AsDouble().ToString(CultureInfo.InvariantCulture)
                        : item.ToString());
                }
                value = builder.ToString();
            }
            else if (found.IsObject)
            {
                problem = $"the file's metadata at '{path}' is an object; name one of its fields ({Fields(found)}).";
                return false;
            }
            else
            {
                problem = $"the file's metadata has nothing at '{path}'.";
                return false;
            }
            try
            {
                text = string.Format(CultureInfo.InvariantCulture, string.IsNullOrEmpty(format) ? "{0}" : format, value);
                return true;
            }
            catch (FormatException)
            {
                problem = $"Format '{format}' is not a .NET composite format with the value as {{0}}.";
                return false;
            }
        }

        private static string Fields(Xas2JsonValue value)
        {
            var builder = new StringBuilder();
            for (int index = 0; index < value.Count; index++)
            {
                if (index > 0)
                    builder.Append(", ");
                builder.Append(value.NameAt(index));
            }
            return builder.Length == 0 ? "none" : builder.ToString();
        }

        protected override int KeyAt(in Xas2Playhead playhead) => 0;

        protected override string TextFor(int key) => _text;
    }
}
