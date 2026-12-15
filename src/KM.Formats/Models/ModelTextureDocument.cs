// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using BCnEncoder.Decoder;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;

namespace KM.Formats.Models;

public sealed record ModelTextureColorChange(string From, string To, int Tolerance, int Opacity = 100,
    bool Enabled = true, string? Name = null, int? Seed = null, string? Image = null);
public sealed record ModelTextureEncoding(byte[] Bytes, int ChangedPixels, double ColorError, int AlphaError);

/// <summary>Preserves texture containers while replacing bounded color image payloads.</summary>
public sealed class ModelTextureDocument
{
    private readonly byte[] original;
    private readonly Level[] levels;
    private readonly int tile;
    private readonly int blockHeight;
    private readonly int blockSize;
    private readonly int blockBytes;
    private readonly CompressionFormat compression;
    public int Width { get; }
    public int Height { get; }
    public uint Format { get; }
    public int MipCount => levels.Length;
    public bool Srgb => (Format & 0xff) == 6;
    private sealed record Level(int Width, int Height, int Offset, int End);

    public ModelTextureDocument(byte[] bytes)
    {
        if (bytes.Length > 32 * 1024 * 1024) throw new InvalidDataException("Texture exceeds the editing budget.");
        original = bytes.ToArray();
        var data = new ModelBuffer(original);
        int Pointer(int at) => checked((int)BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(at, 8)));
        if (!data.Slice(0, 4).SequenceEqual("BNTX"u8) || data.U16(12) != 0xfeff || data.U32(36) != 1)
            throw new InvalidDataException("Texture container is unsupported for editing.");
        var info = Pointer(Pointer(40));
        if (!data.Slice(info, 4).SequenceEqual("BRTI"u8)) throw new InvalidDataException("Texture information is missing.");
        Format = data.U32(info + 28);
        compression = Format switch
        {
            0x0b01 or 0x0b06 or 0x0c01 or 0x0c06 => CompressionFormat.Rgba,
            0x1a01 or 0x1a06 => CompressionFormat.Bc1WithAlpha,
            0x1b01 or 0x1b06 => CompressionFormat.Bc2,
            0x1c01 or 0x1c06 => CompressionFormat.Bc3,
            0x2001 or 0x2006 => CompressionFormat.Bc7,
            _ => throw new InvalidDataException("Select a supported color texture for recoloring.")
        };
        blockSize = compression == CompressionFormat.Rgba ? 1 : 4;
        blockBytes = compression == CompressionFormat.Rgba ? 4 : compression == CompressionFormat.Bc1WithAlpha ? 8 : 16;
        Width = checked((int)data.U32(info + 36)); Height = checked((int)data.U32(info + 40));
        if (Width is < 1 or > 4096 || Height is < 1 or > 4096 || (long)Width * Height > 4 * 1024 * 1024
            || data.U32(info + 44) != 1 || data.U32(info + 48) != 1 || data.U32(info + 88) != 0x05040302)
            throw new InvalidDataException("Texture dimensions or channel mapping are unsupported for editing.");
        tile = data.U16(info + 18);
        blockHeight = 1 << checked((int)(data.U32(info + 52) & 7));
        if (tile is not (0 or 1)) throw new InvalidDataException("Texture tiling is unsupported.");
        var count = data.U16(info + 22);
        if (count is < 1 or > 32)
            throw new InvalidDataException("Texture mip count is invalid.");
        var pointers = Pointer(info + 112);
        data.Slice(pointers, count * 8);
        var first = Pointer(pointers);
        var end = checked(first + (int)data.U32(info + 80));
        data.Slice(first, end - first);
        if (first < Math.Max(info + 120, pointers + count * 8))
            throw new InvalidDataException("Texture image overlaps metadata.");
        levels = new Level[count];
        for (var mip = 0; mip < count; mip++)
        {
            var offset = Pointer(pointers + mip * 8);
            var next = mip + 1 < count ? Pointer(pointers + (mip + 1) * 8) : end;
            if (offset < first || next <= offset || next > end) throw new InvalidDataException("Texture mip ranges are invalid.");
            levels[mip] = new(Math.Max(1, Width >> mip), Math.Max(1, Height >> mip), offset, next);
            _ = Linear(levels[mip], original);
        }
    }

    public byte[] Pixels(int mip = 0)
    {
        if ((uint)mip >= levels.Length) throw new ArgumentOutOfRangeException(nameof(mip));
        return PixelBytes(Decode(levels[mip], original));
    }

    internal byte[] EncodedMipBlocks(int mip)
    {
        if ((uint)mip >= levels.Length) throw new ArgumentOutOfRangeException(nameof(mip));
        return Linear(levels[mip], original);
    }

    /// <summary>Identifies exact image content and sampling metadata independently of names and container padding.</summary>
    public string ContentIdentity()
    {
        var data = new ModelBuffer(original);
        int Pointer(int at) => checked((int)BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(at, 8)));
        var info = Pointer(Pointer(40));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // Retain flags, dimension, tiling, mip count, multisampling, format,
        // access, extents, array size, layout controls and channel mapping.
        // Image offsets, allocation padding and strings do not affect sampling.
        hash.AppendData(data.Slice(info + 16, 64));
        hash.AppendData(data.Slice(info + 88, 8));
        for (var mip = 0; mip < levels.Length; mip++) hash.AppendData(EncodedMipBlocks(mip));
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Replaces complete encoded mip blocks without changing their checked container layout.</summary>
    public byte[] WithMipBlocks(IReadOnlyList<byte[]> blocks)
    {
        if (blocks.Count != levels.Length) throw new InvalidDataException("Every encoded mip must be supplied.");
        var output = original.ToArray();
        for (var mip = 0; mip < levels.Length; mip++)
        {
            var level = levels[mip]; var columns = (level.Width + blockSize - 1) / blockSize; var rows = (level.Height + blockSize - 1) / blockSize;
            var stride = checked(columns * blockBytes);
            if (blocks[mip].Length != checked(stride * rows)) throw new InvalidDataException("Encoded mip dimensions are invalid.");
            for (var y = 0; y < rows; y++) for (var x = 0; x < stride; x++)
                output[Address(level, x, y, stride, rows)] = blocks[mip][y * stride + x];
        }
        return output;
    }

    /// <summary>Replaces explicitly authored mip images without changing the container layout.</summary>
    public byte[] EncodeMipImages(IReadOnlyList<byte[]> rgbaLevels, CancellationToken cancellationToken = default,
        ModelTextureMipCache? encodingCache = null)
    {
        if (rgbaLevels.Count != levels.Length) throw new InvalidDataException("Every stored texture mip must be supplied.");
        var output = original.ToArray();
        var encoder = new BcEncoder(compression);
        encoder.OutputOptions.Quality = CompressionQuality.BestQuality;
        encoder.OutputOptions.GenerateMipMaps = false;
        encoder.Options.IsParallel = false;
        for (var mip = 0; mip < levels.Length; mip++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var level = levels[mip]; var rgba = rgbaLevels[mip];
            if (rgba.Length != level.Width * level.Height * 4) throw new InvalidDataException("Texture mip dimensions do not match the container.");
            void EncodeImage()
            {
                var pixels = new ColorRgba32[rgba.Length / 4];
                for (var i = 0; i < pixels.Length; i++) pixels[i] = new(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]);
                Encode(level, pixels, output, encoder, cancellationToken, preserveSourceAlpha: false);
            }
            if (encodingCache is null) { EncodeImage(); continue; }
            // Texture names, offsets and padding can differ between palettes. Reuse
            // only image payloads and preserve this container's own metadata.
            var source = Linear(level, original);
            var identity = new byte[12 + source.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(identity, Format);
            BinaryPrimitives.WriteInt32LittleEndian(identity.AsSpan(4), level.Width);
            BinaryPrimitives.WriteInt32LittleEndian(identity.AsSpan(8), level.Height);
            source.CopyTo(identity, 12);
            var encoded = encodingCache.GetOrEncode(identity, [rgba], () =>
            {
                EncodeImage();
                return Linear(level, output);
            }, cancellationToken);
            var stride = (level.Width + blockSize - 1) / blockSize * blockBytes;
            var rows = (level.Height + blockSize - 1) / blockSize;
            for (var y = 0; y < rows; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var x = 0; x < stride; x++) output[Address(level, x, y, stride, rows)] = encoded[y * stride + x];
            }
        }
        _ = new ModelTextureDocument(output);
        return output;
    }

    public byte[] Preview(IReadOnlyList<ModelTextureColorChange> changes) => PixelBytes(RecoloredPixels(changes, out _, out _, default));

    public static byte[] PixelBytes(ColorRgba32[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        var result = new byte[checked(pixels.Length * 4)];
        for (var i = 0; i < pixels.Length; i++)
        {
            result[i * 4] = pixels[i].r; result[i * 4 + 1] = pixels[i].g;
            result[i * 4 + 2] = pixels[i].b; result[i * 4 + 3] = pixels[i].a;
        }
        return result;
    }

    private ColorRgba32[] RecoloredPixels(IReadOnlyList<ModelTextureColorChange> changes, out int changed, out bool alphaChanged, CancellationToken cancellationToken)
    {
        if (changes.Count > 32) throw new InvalidDataException("Too many texture color changes.");
        var source = Decode(levels[0], original);
        var pixels = source.ToArray();
        var hasImage = false;
        foreach (var layer in changes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var from = Color(layer.From);
            var to = Color(layer.To);
            if (layer.Tolerance is < 0 or > 100 || layer.Opacity is < 0 or > 100 || layer.Name is { Length: > 80 }
                || layer.Seed is int index && (uint)index >= pixels.Length)
                throw new InvalidDataException("Texture layer is invalid.");
            if (layer.Image is not null)
            {
                if (hasImage || layer.Seed is not null) throw new InvalidDataException("Invalid image layer.");
                hasImage = true;
                var rgba = ModelLayerImage.Decode(layer.Image, Width, Height);
                if (!layer.Enabled || layer.Opacity == 0) continue;
                for (var i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    byte Blend(byte value, int offset) => (byte)((value * (100 - layer.Opacity) + rgba[i * 4 + offset] * layer.Opacity + 50) / 100);
                    pixels[i] = new(Blend(p.r, 0), Blend(p.g, 1), Blend(p.b, 2), Blend(p.a, 3));
                }
                continue;
            }
            if (!layer.Enabled || layer.Opacity == 0 || from == to) continue;
            var radius = layer.Tolerance / 100f * MathF.Sqrt(3) + 0.00001f;
            bool Apply(int i)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                var p = pixels[i];
                var value = new Vector3(p.r, p.g, p.b) / 255f;
                if (p.a == 0 || Vector3.Distance(value, from) > radius) return false;
                var target = Vector3.Clamp(value + to - from, Vector3.Zero, Vector3.One);
                value = layer.Opacity == 100 ? target : Vector3.Lerp(value, target, layer.Opacity / 100f);
                pixels[i] = new(Byte(value.X), Byte(value.Y), Byte(value.Z), p.a);
                return true;
            }
            if (layer.Seed is int seed) ModelLayerImage.Flood(Width, Height, seed, Apply);
            else for (var i = 0; i < pixels.Length; i++) Apply(i);
        }
        changed = 0;
        alphaChanged = false;
        for (var i = 0; i < pixels.Length; i++)
        {
            if (!pixels[i].Equals(source[i])) changed++;
            if (pixels[i].a != source[i].a) alphaChanged = true;
        }
        return pixels;
    }

    public ModelTextureEncoding Recolor(IReadOnlyList<ModelTextureColorChange> changes, CancellationToken cancellationToken = default)
    {
        var pixels = RecoloredPixels(changes, out var changed, out var alphaChanged, cancellationToken);
        if (changed == 0) return new(original.ToArray(), 0, 0, 0);
        var output = original.ToArray();
        var encoder = new BcEncoder(compression);
        encoder.OutputOptions.Quality = CompressionQuality.BestQuality;
        encoder.OutputOptions.GenerateMipMaps = false;
        encoder.Options.IsParallel = false;
        double squared = 0; long samples = 0; var alphaError = 0;
        for (var mip = 0; mip < levels.Length; mip++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var level = levels[mip];
            if (mip > 0)
            {
                var next = Downsample(pixels, levels[mip - 1], level);
                // A color only import must retain the authored coverage of each mip.
                if (!alphaChanged)
                {
                    var authored = Decode(level, original);
                    for (var i = 0; i < next.Length; i++) next[i].a = authored[i].a;
                }
                pixels = next;
            }
            Encode(level, pixels, output, encoder, cancellationToken, preserveSourceAlpha: !alphaChanged);
            var decoded = Decode(level, output);
            for (var i = 0; i < pixels.Length; i++)
            {
                var a = Math.Abs(pixels[i].a - decoded[i].a); alphaError = Math.Max(alphaError, a);
                // Keep cutout coverage exact; permit at most one byte of translucent rounding.
                if (a > 1 || (pixels[i].a == 0 && decoded[i].a != 0) || (pixels[i].a == 255 && decoded[i].a != 255))
                    throw new InvalidDataException($"Texture encoding could not preserve transparency at mip {mip}, pixel {i}: {pixels[i].a} became {decoded[i].a}.");
                if (pixels[i].a == 0) continue;
                squared += Math.Pow(pixels[i].r - decoded[i].r, 2) + Math.Pow(pixels[i].g - decoded[i].g, 2) + Math.Pow(pixels[i].b - decoded[i].b, 2);
                samples += 3;
            }
        }
        var error = samples == 0 ? 0 : Math.Sqrt(squared / samples);
        if (error > 24) throw new InvalidDataException("Texture encoding exceeded the color error limit.");
        _ = new ModelTextureDocument(output);
        return new(output, changed, error, alphaError);
    }

    private ColorRgba32[] Decode(Level level, byte[] bytes)
    {
        var linear = Linear(level, bytes);
        if (compression != CompressionFormat.Rgba)
            return new BcDecoder().DecodeRaw(linear, level.Width, level.Height, compression);
        var bgra = Format is 0x0c01 or 0x0c06;
        return Enumerable.Range(0, level.Width * level.Height).Select(i => new ColorRgba32(linear[i * 4 + (bgra ? 2 : 0)],
            linear[i * 4 + 1], linear[i * 4 + (bgra ? 0 : 2)], linear[i * 4 + 3])).ToArray();
    }

    private byte[] Linear(Level level, byte[] bytes)
    {
        var stride = (level.Width + blockSize - 1) / blockSize * blockBytes;
        var rows = (level.Height + blockSize - 1) / blockSize;
        var result = new byte[checked(stride * rows)];
        for (var y = 0; y < rows; y++) for (var x = 0; x < stride; x++) result[y * stride + x] = bytes[Address(level, x, y, stride, rows)];
        return result;
    }

    private int Address(Level level, int x, int y, int stride, int rows)
    {
        var group = blockHeight;
        while (group > 1 && rows <= group * 4) group /= 2;
        var offset = tile == 1 ? y * ((stride + 31) / 32 * 32) + x
            : y / (8 * group) * ((stride + 63) / 64) * 512 * group + x / 64 * 512 * group
                + y % (8 * group) / 8 * 512 + x % 64 / 32 * 256 + y % 8 / 2 * 64 + x % 32 / 16 * 32 + y % 2 * 16 + x % 16;
        if (offset < 0 || offset >= level.End - level.Offset) throw new InvalidDataException("Texture mip payload is truncated.");
        return level.Offset + offset;
    }

    private void Encode(Level level, ColorRgba32[] pixels, byte[] output, BcEncoder encoder, CancellationToken token, bool preserveSourceAlpha = true)
    {
        var before = Decode(level, original);
        var linear = Linear(level, original);
        var columns = (level.Width + blockSize - 1) / blockSize;
        var rows = (level.Height + blockSize - 1) / blockSize;
        for (var by = 0; by < rows; by++)
        {
            token.ThrowIfCancellationRequested();
            for (var bx = 0; bx < columns; bx++)
            {
                var block = new ColorRgba32[blockSize * blockSize]; var different = false;
                for (var y = 0; y < blockSize; y++) for (var x = 0; x < blockSize; x++)
                {
                    var index = Math.Min(level.Height - 1, by * blockSize + y) * level.Width + Math.Min(level.Width - 1, bx * blockSize + x);
                    block[y * blockSize + x] = pixels[index];
                    different |= !pixels[index].Equals(before[index]);
                }
                if (!different) continue;
                var encoded = compression == CompressionFormat.Rgba ? new[] { block[0].r, block[0].g, block[0].b, block[0].a }
                    : compression == CompressionFormat.Bc7 ? [] : encoder.EncodeBlock(block.AsSpan());
                if (Format is 0x0c01 or 0x0c06) (encoded[0], encoded[2]) = (encoded[2], encoded[0]);
                if (compression == CompressionFormat.Bc7)
                {
                    bool VisibleTexel(int i) => bx * blockSize + i % blockSize < level.Width && by * blockSize + i / blockSize < level.Height;
                    double ColorError(byte[] candidate)
                    {
                        var decoded = new BcDecoder().DecodeRaw(candidate, 4, 4, compression);
                        double error = 0; var count = 0;
                        for (var i = 0; i < block.Length; i++)
                        {
                            // Explicit mip authoring also carries data in transparent RGB
                            // channels (for example the native flame control texture).
                            if (!VisibleTexel(i) || (preserveSourceAlpha && block[i].a == 0)) continue;
                            error += Math.Pow(decoded[i].r - block[i].r, 2) + Math.Pow(decoded[i].g - block[i].g, 2) + Math.Pow(decoded[i].b - block[i].b, 2); count += 3;
                        }
                        return count == 0 ? 0 : Math.Sqrt(error / count);
                    }
                    bool AlphaMatches(byte[] candidate) => !new BcDecoder().DecodeRaw(candidate, 4, 4, compression)
                        .Where((p, i) => VisibleTexel(i) && (Math.Abs(p.a - block[i].a) > 1 || (block[i].a is 0 or 255 && p.a != block[i].a))).Any();
                    var refitted = ModelTextureAlphaBlock.RefitSource(block, linear.AsSpan((by * columns + bx) * blockBytes, blockBytes));
                    if (refitted is not null && ColorError(refitted) <= 3 && AlphaMatches(refitted)) encoded = refitted;
                    else
                    {
                        var bestError = double.PositiveInfinity;
                        void Consider(byte[] candidate)
                        {
                            if (!AlphaMatches(candidate)) return;
                            var error = ColorError(candidate);
                            if (error < bestError) { bestError = error; encoded = candidate; }
                        }
                        if (refitted is not null) Consider(refitted);
                        encoder.OutputOptions.Quality = CompressionQuality.Balanced;
                        Consider(encoder.EncodeBlock(block.AsSpan()));
                        Consider(ModelTextureAlphaBlock.Encode(block));
                        if (bestError > 12)
                        {
                            encoder.OutputOptions.Quality = CompressionQuality.BestQuality;
                            Consider(encoder.EncodeBlock(block.AsSpan()));
                        }
                        if (double.IsPositiveInfinity(bestError))
                        {
                            var visible = (ushort)Enumerable.Range(0, 16).Where(VisibleTexel).Aggregate(0, (mask, i) => mask | (1 << i));
                            var fitted = ModelTextureAlphaBlock.FitMode6(block, visible);
                            if (fitted is not null && ColorError(fitted) <= 3) Consider(fitted);
                            if (double.IsPositiveInfinity(bestError))
                            {
                                fitted = ModelTextureAlphaBlock.FitMode4(block, visible);
                                if (fitted is not null && ColorError(fitted) <= 3) Consider(fitted);
                            }
                            if (double.IsPositiveInfinity(bestError))
                            {
                                fitted = ModelTextureAlphaBlock.FitMode4WideColor(block, visible);
                                if (fitted is not null && ColorError(fitted) <= 3) Consider(fitted);
                            }
                        }
                        if (double.IsPositiveInfinity(bestError))
                        {
                            throw new InvalidDataException(
                                $"Texture encoding could not preserve transparency at {level.Width} x {level.Height}, block {bx}, {by}.");
                        }
                    }
                }
                if (encoded.Length != blockBytes) throw new InvalidDataException("Texture block length changed.");
                if (preserveSourceAlpha && compression is CompressionFormat.Bc2 or CompressionFormat.Bc3)
                    linear.AsSpan((by * columns + bx) * blockBytes, 8).CopyTo(encoded);
                for (var b = 0; b < blockBytes; b++) output[Address(level, bx * blockBytes + b, by, columns * blockBytes, rows)] = encoded[b];
            }
        }
    }

    private ColorRgba32[] Downsample(ColorRgba32[] input, Level source, Level target)
    {
        var result = new ColorRgba32[target.Width * target.Height];
        for (var y = 0; y < target.Height; y++) for (var x = 0; x < target.Width; x++)
        {
            var startX = x * source.Width / (float)target.Width; var endX = (x + 1) * source.Width / (float)target.Width;
            var startY = y * source.Height / (float)target.Height; var endY = (y + 1) * source.Height / (float)target.Height;
            var sum = Vector3.Zero; float weight = 0;
            for (var sy = (int)startY; sy < Math.Ceiling(endY); sy++) for (var sx = (int)startX; sx < Math.Ceiling(endX); sx++)
            {
                var pixel = input[sy * source.Width + sx];
                var w = (Math.Min(sx + 1, endX) - Math.Max(sx, startX)) * (Math.Min(sy + 1, endY) - Math.Max(sy, startY)) * pixel.a / 255f;
                sum += new Vector3(LinearColor(pixel.r), LinearColor(pixel.g), LinearColor(pixel.b)) * w; weight += w;
            }
            var coverage = weight / ((endX - startX) * (endY - startY));
            var color = weight == 0 ? Vector3.Zero : sum / weight;
            result[y * target.Width + x] = new(EncodedColor(color.X), EncodedColor(color.Y), EncodedColor(color.Z), Byte(coverage));
        }
        return result;
    }
    private float LinearColor(byte value) { var c = value / 255f; return !Srgb ? c : c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f); }
    private byte EncodedColor(float c) => Byte(!Srgb ? c : c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - 0.055f);
    private static byte Byte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255), 0, 255);
    private static Vector3 Color(string color)
    {
        if (color is not { Length: 7 } || color[0] != '#' || !color.AsSpan(1).ToArray().All(char.IsAsciiHexDigit))
            throw new InvalidDataException("Use a six-digit HEX color.");
        return new Vector3(Convert.ToByte(color[1..3], 16), Convert.ToByte(color[3..5], 16), Convert.ToByte(color[5..7], 16)) / 255f;
    }
}
