using System;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Sonosthesia.ModelImporter.Format
{
    /// <summary>
    /// A GLB file split into its JSON document and binary chunk, with accessor
    /// decoding for exactly what the model profile allows: one embedded buffer and
    /// plain accessors (not sparse, not compressed).
    /// </summary>
    public sealed class GlbContainer
    {
        private const uint Magic = 0x46546C67;      // "glTF"
        private const uint JsonChunk = 0x4E4F534A;  // "JSON"
        private const uint BinaryChunk = 0x004E4942; // "BIN\0"

        private const int ComponentByte = 5120;
        private const int ComponentUnsignedByte = 5121;
        private const int ComponentShort = 5122;
        private const int ComponentUnsignedShort = 5123;
        private const int ComponentUnsignedInt = 5125;
        private const int ComponentFloat = 5126;

        private readonly byte[] _data;
        private readonly int _binaryStart;
        private readonly int _binaryLength;

        private GlbContainer(byte[] data, JObject json, int binaryStart, int binaryLength)
        {
            _data = data;
            Json = json;
            _binaryStart = binaryStart;
            _binaryLength = binaryLength;
        }

        public JObject Json { get; }

        public static GlbContainer Parse(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.Length < 20 || BitConverter.ToUInt32(data, 0) != Magic)
                throw new ModelFormatException("Not a GLB file: the glTF magic number is missing.");
            uint version = BitConverter.ToUInt32(data, 4);
            if (version != 2)
                throw new ModelFormatException($"GLB version {version} is not supported; version 2 is.");
            uint length = BitConverter.ToUInt32(data, 8);
            if (length != data.Length)
                throw new ModelFormatException(
                    $"The GLB header declares {length} bytes but the file has {data.Length}.");

            JObject json = null;
            int binaryStart = 0;
            int binaryLength = 0;
            long offset = 12;
            while (offset + 8 <= data.Length)
            {
                uint chunkLength = BitConverter.ToUInt32(data, (int)offset);
                uint chunkType = BitConverter.ToUInt32(data, (int)offset + 4);
                long body = offset + 8;
                if (body + chunkLength > data.Length)
                    throw new ModelFormatException("A GLB chunk runs past the end of the file.");
                if (chunkType == JsonChunk && json == null)
                {
                    try
                    {
                        json = JObject.Parse(Encoding.UTF8.GetString(data, (int)body, (int)chunkLength));
                    }
                    catch (JsonException exception)
                    {
                        throw new ModelFormatException("The GLB JSON chunk does not parse.", exception);
                    }
                }
                else if (chunkType == BinaryChunk && binaryLength == 0)
                {
                    binaryStart = (int)body;
                    binaryLength = (int)chunkLength;
                }
                offset = body + chunkLength;
            }
            if (json == null)
                throw new ModelFormatException("The GLB file has no JSON chunk.");
            return new GlbContainer(data, json, binaryStart, binaryLength);
        }

        /// <summary>Number of components per element: 1 for SCALAR up to 16 for MAT4.</summary>
        public int AccessorWidth(int accessor) => Width(Accessor(accessor));

        public int AccessorCount(int accessor) => (int)Accessor(accessor)["count"];

        public bool AccessorIsFloat(int accessor) =>
            (int)Accessor(accessor)["componentType"] == ComponentFloat;

        /// <summary>
        /// Accessor contents as floats, element after element. Normalised integer
        /// accessors are converted as the glTF specification defines.
        /// </summary>
        public float[] ReadFloats(int accessor)
        {
            Layout layout = Locate(accessor);
            float[] result = new float[layout.Count * layout.Width];
            for (int element = 0; element < layout.Count; element++)
            {
                int address = layout.Start + element * layout.Stride;
                for (int component = 0; component < layout.Width; component++)
                {
                    int at = address + component * layout.ComponentSize;
                    float value;
                    switch (layout.ComponentType)
                    {
                        case ComponentFloat:
                            value = BitConverter.ToSingle(_data, at);
                            break;
                        case ComponentUnsignedByte:
                            value = layout.Normalized ? _data[at] / 255f : _data[at];
                            break;
                        case ComponentByte:
                            value = layout.Normalized
                                ? Math.Max((sbyte)_data[at] / 127f, -1f)
                                : (sbyte)_data[at];
                            break;
                        case ComponentUnsignedShort:
                            value = layout.Normalized
                                ? BitConverter.ToUInt16(_data, at) / 65535f
                                : BitConverter.ToUInt16(_data, at);
                            break;
                        case ComponentShort:
                            value = layout.Normalized
                                ? Math.Max(BitConverter.ToInt16(_data, at) / 32767f, -1f)
                                : BitConverter.ToInt16(_data, at);
                            break;
                        case ComponentUnsignedInt:
                            value = BitConverter.ToUInt32(_data, at);
                            break;
                        default:
                            throw new ModelFormatException(
                                $"Accessor {accessor} has unknown component type {layout.ComponentType}.");
                    }
                    result[element * layout.Width + component] = value;
                }
            }
            return result;
        }

        /// <summary>Accessor contents as integers; the accessor must hold unsigned integers.</summary>
        public int[] ReadIntegers(int accessor)
        {
            Layout layout = Locate(accessor);
            int[] result = new int[layout.Count * layout.Width];
            for (int element = 0; element < layout.Count; element++)
            {
                int address = layout.Start + element * layout.Stride;
                for (int component = 0; component < layout.Width; component++)
                {
                    int at = address + component * layout.ComponentSize;
                    uint value = layout.ComponentType switch
                    {
                        ComponentUnsignedByte => _data[at],
                        ComponentUnsignedShort => BitConverter.ToUInt16(_data, at),
                        ComponentUnsignedInt => BitConverter.ToUInt32(_data, at),
                        _ => throw new ModelFormatException(
                            $"Accessor {accessor} must hold unsigned integers.")
                    };
                    if (value > int.MaxValue)
                        throw new ModelFormatException($"Accessor {accessor} holds a value above the supported range.");
                    result[element * layout.Width + component] = (int)value;
                }
            }
            return result;
        }

        private JObject Accessor(int index)
        {
            if (Json["accessors"] is not JArray accessors || index < 0 || index >= accessors.Count)
                throw new ModelFormatException($"Accessor {index} does not exist.");
            return (JObject)accessors[index];
        }

        private static int Width(JObject accessor) => (string)accessor["type"] switch
        {
            "SCALAR" => 1,
            "VEC2" => 2,
            "VEC3" => 3,
            "VEC4" => 4,
            "MAT2" => 4,
            "MAT3" => 9,
            "MAT4" => 16,
            string other => throw new ModelFormatException($"Unknown accessor type '{other}'."),
            null => throw new ModelFormatException("An accessor has no type.")
        };

        private Layout Locate(int index)
        {
            JObject accessor = Accessor(index);
            if (accessor["sparse"] != null)
                throw new ModelFormatException($"Accessor {index} is sparse; the model profile does not allow that.");
            if (accessor["bufferView"] == null)
                throw new ModelFormatException($"Accessor {index} has no buffer view.");
            int viewIndex = (int)accessor["bufferView"];
            if (Json["bufferViews"] is not JArray views || viewIndex < 0 || viewIndex >= views.Count)
                throw new ModelFormatException($"Buffer view {viewIndex} does not exist.");
            JObject view = (JObject)views[viewIndex];
            if ((int?)view["buffer"] != 0)
                throw new ModelFormatException("Only the embedded binary buffer is supported.");

            Layout layout;
            layout.ComponentType = (int)accessor["componentType"];
            layout.ComponentSize = layout.ComponentType switch
            {
                ComponentByte or ComponentUnsignedByte => 1,
                ComponentShort or ComponentUnsignedShort => 2,
                ComponentUnsignedInt or ComponentFloat => 4,
                _ => throw new ModelFormatException(
                    $"Accessor {index} has unknown component type {layout.ComponentType}.")
            };
            layout.Width = Width(accessor);
            layout.Count = (int)accessor["count"];
            layout.Normalized = (bool?)accessor["normalized"] ?? false;
            int elementSize = layout.ComponentSize * layout.Width;
            layout.Stride = (int?)view["byteStride"] ?? elementSize;
            if (layout.Stride < elementSize)
                throw new ModelFormatException($"Buffer view {viewIndex} has a stride below its element size.");
            long viewOffset = (long?)view["byteOffset"] ?? 0;
            long viewLength = (long)view["byteLength"];
            long accessorOffset = (long?)accessor["byteOffset"] ?? 0;
            long last = accessorOffset + (layout.Count == 0 ? 0 : (long)(layout.Count - 1) * layout.Stride + elementSize);
            if (layout.Count < 0 || viewOffset < 0 || accessorOffset < 0 || last > viewLength ||
                viewOffset + viewLength > _binaryLength)
                throw new ModelFormatException($"Accessor {index} reads outside the binary chunk.");
            layout.Start = _binaryStart + (int)(viewOffset + accessorOffset);
            return layout;
        }

        private struct Layout
        {
            public int Start;
            public int Stride;
            public int Count;
            public int Width;
            public int ComponentType;
            public int ComponentSize;
            public bool Normalized;
        }
    }
}
