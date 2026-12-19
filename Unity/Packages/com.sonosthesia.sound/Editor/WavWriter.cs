// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.10, M11): the WAV format's RIFF header, written by hand.

using System;
using System.IO;
using System.Text;

namespace Sonosthesia.Sound.Editor
{
    /// <summary>Writes stereo 32-bit float WAV files (format 3, IEEE float): the bounces of the factory patches (phase 5, M11).</summary>
    public static class WavWriter
    {
        public static void WriteStereoFloat(string path, float[] left, float[] right, int sampleRate)
        {
            if (left == null || right == null || left.Length != right.Length) throw new ArgumentException("two channels of one length");
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            int frames = left.Length;
            const int channels = 2, bytesPerSample = 4;
            int dataBytes = frames * channels * bytesPerSample;
            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
            using var w = new BinaryWriter(stream, Encoding.ASCII);
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + dataBytes);
            w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt "));
            w.Write(16);
            w.Write((short)3);
            w.Write((short)channels);
            w.Write(sampleRate);
            w.Write(sampleRate * channels * bytesPerSample);
            w.Write((short)(channels * bytesPerSample));
            w.Write((short)(8 * bytesPerSample));
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(dataBytes);
            for (int i = 0; i < frames; i++)
            {
                w.Write(left[i]);
                w.Write(right[i]);
            }
        }
    }
}
