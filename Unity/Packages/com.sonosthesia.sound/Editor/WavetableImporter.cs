// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2). The WAV reader follows the RIFF/WAVE
// layout (Microsoft and IBM, "Multimedia Programming Interface and Data Specifications 1.0",
// 1991): PCM 16, 24 and 32 bits, and IEEE float 32 bits.

using System;
using System.IO;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>
    /// Imports a <c>.wavetable</c> recipe (phase 5 plan §5.2): a named generator with its values, or
    /// the frames of a WAV file beside it, built into a <see cref="WavetableAsset"/> by
    /// <see cref="WavetableBuilder"/>. The same recipe imports to the same bytes.
    /// </summary>
    [ScriptedImporter(1, "wavetable")]
    public sealed class WavetableImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string text = File.ReadAllText(ctx.assetPath);
            WavetableRecipe recipe;
            try
            {
                recipe = JsonUtility.FromJson<WavetableRecipe>(text);
            }
            catch (Exception e)
            {
                ctx.LogImportError($"{ctx.assetPath}: not a wavetable recipe ({e.Message}).");
                return;
            }
            if (recipe == null)
            {
                ctx.LogImportError($"{ctx.assetPath}: empty recipe.");
                return;
            }
            string name = string.IsNullOrEmpty(recipe.name) ? Path.GetFileNameWithoutExtension(ctx.assetPath) : recipe.name;
            WavetableData data;
            try
            {
                if (!string.IsNullOrEmpty(recipe.wav))
                {
                    string wavPath = Path.Combine(Path.GetDirectoryName(ctx.assetPath) ?? "", recipe.wav).Replace('\\', '/');
                    ctx.DependsOnSourceAsset(wavPath);
                    float[] samples = WavReader.ReadMono(File.ReadAllBytes(wavPath));
                    data = WavetableBuilder.Build(CutFrames(samples, recipe.frameLength, recipe.frames));
                }
                else data = WavetableGenerators.Build(recipe);
            }
            catch (Exception e)
            {
                ctx.LogImportError($"{ctx.assetPath}: {e.Message}");
                return;
            }
            WavetableAsset asset = WavetableAsset.Create(name, data);
            ctx.AddObjectToAsset("table", asset);
            ctx.SetMainObject(asset);
        }

        /// <summary>
        /// Cuts <paramref name="samples"/> into frames of <paramref name="frameLength"/> (a power of
        /// two), at most <paramref name="maxFrames"/> and <see cref="WavetableBuilder.MaxFrames"/>.
        /// </summary>
        public static float[][] CutFrames(float[] samples, int frameLength, int maxFrames)
        {
            if (frameLength < 2 || (frameLength & (frameLength - 1)) != 0)
                throw new ArgumentException($"frameLength {frameLength} is not a power of two.");
            int count = Math.Min(samples.Length / frameLength, Math.Min(maxFrames > 0 ? maxFrames : int.MaxValue, WavetableBuilder.MaxFrames));
            if (count < 1) throw new ArgumentException("the WAV file is shorter than one frame.");
            var frames = new float[count][];
            for (int f = 0; f < count; f++)
            {
                frames[f] = new float[frameLength];
                Array.Copy(samples, f * frameLength, frames[f], 0, frameLength);
            }
            return frames;
        }
    }

    /// <summary>Reads the first channel of a WAV file's samples, in -1..1.</summary>
    public static class WavReader
    {
        public static float[] ReadMono(byte[] bytes) => ReadMono(bytes, out _);

        public static float[] ReadMono(byte[] bytes, out int sampleRate)
        {
            sampleRate = 0;
            using var reader = new BinaryReader(new MemoryStream(bytes));
            if (new string(reader.ReadChars(4)) != "RIFF") throw new InvalidDataException("not a RIFF file");
            reader.ReadInt32();
            if (new string(reader.ReadChars(4)) != "WAVE") throw new InvalidDataException("not a WAVE file");
            int format = 0, channels = 0, bits = 0;
            while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
            {
                string id = new string(reader.ReadChars(4));
                int size = reader.ReadInt32();
                long next = reader.BaseStream.Position + size + (size & 1);
                if (id == "fmt ")
                {
                    format = reader.ReadInt16();
                    channels = reader.ReadInt16();
                    sampleRate = reader.ReadInt32();
                    reader.ReadInt32();
                    reader.ReadInt16();
                    bits = reader.ReadInt16();
                    if (format == 0xFFFE && size >= 40)
                    {
                        reader.ReadInt16();
                        reader.ReadInt16();
                        reader.ReadInt32();
                        format = reader.ReadInt16();
                    }
                }
                else if (id == "data")
                {
                    if (channels <= 0 || bits == 0) throw new InvalidDataException("data before fmt");
                    int bytesPerSample = bits / 8;
                    int frames = size / (bytesPerSample * channels);
                    var samples = new float[frames];
                    for (int i = 0; i < frames; i++)
                    {
                        for (int c = 0; c < channels; c++)
                        {
                            float v = ReadSample(reader, format, bits);
                            if (c == 0) samples[i] = v;
                        }
                    }
                    return samples;
                }
                reader.BaseStream.Position = next;
            }
            throw new InvalidDataException("no data chunk");
        }

        static float ReadSample(BinaryReader r, int format, int bits)
        {
            if (format == 3 && bits == 32) return r.ReadSingle();
            if (format != 1) throw new InvalidDataException($"unsupported WAV format {format}");
            switch (bits)
            {
                case 16: return r.ReadInt16() / 32768f;
                case 24:
                {
                    int b0 = r.ReadByte(), b1 = r.ReadByte(), b2 = (sbyte)r.ReadByte();
                    return ((b2 << 16) | (b1 << 8) | b0) / 8388608f;
                }
                case 32: return r.ReadInt32() / 2147483648f;
                default: throw new InvalidDataException($"unsupported bit depth {bits}");
            }
        }

        /// <summary>A mono 32-bit float WAV of <paramref name="samples"/> (tests and the bounces).</summary>
        public static byte[] WriteFloat(float[] samples, int sampleRate, int channels = 1)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            int dataBytes = samples.Length * 4;
            w.Write("RIFF".ToCharArray());
            w.Write(36 + dataBytes);
            w.Write("WAVE".ToCharArray());
            w.Write("fmt ".ToCharArray());
            w.Write(16);
            w.Write((short)3);
            w.Write((short)channels);
            w.Write(sampleRate);
            w.Write(sampleRate * channels * 4);
            w.Write((short)(channels * 4));
            w.Write((short)32);
            w.Write("data".ToCharArray());
            w.Write(dataBytes);
            foreach (float s in samples) w.Write(s);
            w.Flush();
            return stream.ToArray();
        }
    }
}
