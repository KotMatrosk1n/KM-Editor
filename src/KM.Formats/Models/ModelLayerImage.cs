// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.IO.Compression;

namespace KM.Formats.Models;

internal static class ModelLayerImage
{
    // Keep drafts self contained. The native PNG decoder supplies a bounded, dimensioned RGBA stream.
    internal static byte[] Decode(string image, int width, int height)
    {
        if (image.Length > 23000000) throw new InvalidDataException("Texture image is too large.");
        try
        {
            var data = Convert.FromBase64String(image);
            if (data.Length < 10 || BinaryPrimitives.ReadInt32LittleEndian(data) != width
                || BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)) != height)
                throw new InvalidDataException("Texture dimensions do not match.");
            using var input = new MemoryStream(data, 8, data.Length - 8, false);
            using var stream = new ZLibStream(input, CompressionMode.Decompress);
            var pixels = new byte[checked(width * height * 4)];
            stream.ReadExactly(pixels);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Unexpected texture data.");
            return pixels;
        }
        catch (Exception ex) when (ex is FormatException or EndOfStreamException)
        {
            throw new InvalidDataException("Incomplete texture image.", ex);
        }
    }

    internal static void Flood(int width, int height, int seed, Func<int, bool> apply)
    {
        var seen = new bool[width * height];
        var queue = new Queue<int>();
        void Visit(int i)
        {
            if (seen[i]) return;
            seen[i] = true;
            if (apply(i)) queue.Enqueue(i);
        }
        Visit(seed);
        while (queue.TryDequeue(out var i))
        {
            if (i % width > 0) Visit(i - 1);
            if (i % width < width - 1) Visit(i + 1);
            if (i >= width) Visit(i - width);
            if (i + width < seen.Length) Visit(i + width);
        }
    }
}
