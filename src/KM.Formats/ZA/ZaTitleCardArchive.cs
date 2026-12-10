// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;
using BCnEncoder.Decoder;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using KM.Formats.Models;

namespace KM.Formats.ZA;

/// <summary>Changes the three authored masks without rebuilding the opening title layout or animations.</summary>
public sealed class ZaTitleCardArchive
{
    public const int Width = 1080;
    public const int Height = 108;
    public const int PixelCount = Width * Height;
    public const int MaximumArchiveLength = 4 * 1024 * 1024;
    private const int BlockStride = Width / 4 * 8;
    private const int BlockRows = Height / 4;

    private static readonly string[] TextureNames =
    [
        "grptext_transition_title_text_00^s",
        "grptext_transition_title_text_line_00^s",
        "grptext_transition_title_blur_00^s"
    ];

    private readonly byte[] archive;
    private readonly int bntxStart;
    private readonly Texture[] textures;

    public ZaTitleCardArchive(byte[] archive)
    {
        this.archive = archive;
        var data = new ModelBuffer(archive);
        if (archive.Length > MaximumArchiveLength || !data.Slice(0, 4).SequenceEqual("SARC"u8)
            || data.U16(4) != 20 || data.U16(6) != 0xfeff || data.U32(8) != archive.Length
            || !data.Slice(20, 4).SequenceEqual("SFAT"u8) || data.U16(24) != 12)
            throw Unsupported();

        var content = checked((int)data.U32(12));
        var names = 32 + data.U16(26) * 16;
        if (!data.Slice(names, 4).SequenceEqual("SFNT"u8) || data.U16(names + 4) != 8
            || content < names + 8 || content > archive.Length)
            throw Unsupported();

        bntxStart = -1;
        var bntxLength = 0;
        for (var node = 32; node < names; node += 16)
        {
            var flags = data.U32(node + 4);
            if ((flags >> 24) != 1
                || ReadName(archive.AsSpan(0, content), checked(names + 8 + (int)(flags & 0xffffff) * 4)) != "timg/__Combined.bntx")
                continue;
            if (bntxStart >= 0)
                throw Unsupported();
            bntxStart = checked(content + (int)data.U32(node + 8));
            bntxLength = checked((int)data.U32(node + 12) - (int)data.U32(node + 8));
        }

        if (bntxStart < 0 || bntxLength <= 0)
            throw Unsupported();
        textures = ReadTextures(data.Slice(bntxStart, bntxLength).ToArray());
    }

    private static Texture[] ReadTextures(byte[] bntx)
    {
        var data = new ModelBuffer(bntx);
        if (!data.Slice(0, 4).SequenceEqual("BNTX"u8) || data.U16(12) != 0xfeff
            || data.U32(36) != TextureNames.Length)
            throw Unsupported();

        int Pointer(int at) => checked((int)BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(at, 8)));
        var directory = Pointer(40);
        var found = new Dictionary<string, Texture>(StringComparer.Ordinal);
        for (var index = 0; index < TextureNames.Length; index++)
        {
            var info = Pointer(checked(directory + index * 8));
            if (!data.Slice(info, 4).SequenceEqual("BRTI"u8) || data.U16(info + 18) != 0
                || data.U16(info + 22) != 1 || data.U32(info + 28) != 0x1d01
                || data.U32(info + 36) != Width || data.U32(info + 40) != Height
                || data.U32(info + 44) != 1 || data.U32(info + 48) != 1
                || data.U32(info + 88) != 0x02010101)
                throw Unsupported();

            var name = ReadName(bntx, checked(Pointer(info + 96) + 2));
            var pointers = Pointer(info + 112);
            var offset = Pointer(pointers);
            var length = checked((int)data.U32(info + 80));
            data.Slice(offset, length);
            var groupHeight = 1 << (int)(data.U32(info + 52) & 7);
            while (groupHeight > 1 && BlockRows <= groupHeight * 4)
                groupHeight /= 2;

            var texture = new Texture(offset, length, groupHeight);
            if (offset < Math.Max(checked(info + 120), checked(pointers + 8))
                || length < (BlockRows + 8 * groupHeight - 1) / (8 * groupHeight) * Texture.GroupsWide * 512 * groupHeight
                || found.Values.Any(other => offset < other.Offset + other.Length && other.Offset < offset + length)
                || !found.TryAdd(name, texture))
                throw Unsupported();
        }

        if (TextureNames.Any(name => !found.ContainsKey(name)))
            throw Unsupported();
        return TextureNames.Select(name => found[name]).ToArray();
    }

    public byte[] ReadLettering() =>
        new BcDecoder().DecodeRaw(ReadBlocks(textures[0]), Width, Height, CompressionFormat.Bc4)
            .Select(pixel => pixel.r).ToArray();

    public bool HasSameLettering(ZaTitleCardArchive other)
    {
        for (var index = 0; index < textures.Length; index++)
            if (!ReadBlocks(textures[index]).AsSpan().SequenceEqual(other.ReadBlocks(other.textures[index])))
                return false;
        return true;
    }

    public byte[] CopyLetteringFrom(ZaTitleCardArchive source) =>
        WriteMasks(source.textures.Select(source.ReadBlocks).ToArray());

    public bool CanRestoreTo(ZaTitleCardArchive original) =>
        CopyLetteringFrom(original).AsSpan().SequenceEqual(original.archive);

    public byte[] ReplaceLettering(byte[] lettering)
    {
        if (lettering.Length != PixelCount)
            throw new ArgumentException("Unexpected title dimensions.", nameof(lettering));

        var outline = new byte[PixelCount];
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Width; x++)
        {
            byte maximum = 0;
            for (var row = Math.Max(0, y - 2); row <= Math.Min(Height - 1, y + 2); row++)
            for (var col = Math.Max(0, x - 2); col <= Math.Min(Width - 1, x + 2); col++)
                maximum = Math.Max(maximum, lettering[row * Width + col]);
            outline[y * Width + x] = maximum;
        }

        var blur = outline;
        for (var pass = 0; pass < 3; pass++)
            blur = Blur(Blur(blur, horizontal: true), horizontal: false);

        var encoder = new BcEncoder(CompressionFormat.Bc4);
        encoder.OutputOptions.GenerateMipMaps = false;
        encoder.Options.IsParallel = false;
        return WriteMasks([Encode(lettering), Encode(outline), Encode(blur)]);

        byte[] Encode(byte[] alpha)
        {
            var rgba = new byte[PixelCount * 4];
            for (var index = 0; index < alpha.Length; index++)
                rgba[index * 4] = alpha[index];
            return encoder.EncodeToRawBytes(rgba, Width, Height, PixelFormat.Rgba32, 0, out _, out _);
        }
    }

    private static byte[] Blur(byte[] mask, bool horizontal)
    {
        const int radius = 4;
        var blurred = new byte[PixelCount];
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Width; x++)
        {
            var sum = 0;
            var center = horizontal ? x : y;
            var length = horizontal ? Width : Height;
            for (var sample = Math.Max(0, center - radius); sample <= Math.Min(length - 1, center + radius); sample++)
                sum += mask[horizontal ? y * Width + sample : sample * Width + x];
            blurred[y * Width + x] = (byte)((sum + radius) / (2 * radius + 1));
        }
        return blurred;
    }

    private byte[] ReadBlocks(Texture texture)
    {
        var linear = new byte[BlockStride * BlockRows];
        for (var y = 0; y < BlockRows; y++)
        for (var x = 0; x < BlockStride; x += 8)
            archive.AsSpan(bntxStart + texture.Address(x, y), 8).CopyTo(linear.AsSpan(y * BlockStride + x, 8));
        return linear;
    }

    private byte[] WriteMasks(IReadOnlyList<byte[]> masks)
    {
        var result = archive.ToArray();
        for (var index = 0; index < textures.Length; index++)
        {
            var texture = textures[index];
            for (var y = 0; y < BlockRows; y++)
            for (var x = 0; x < BlockStride; x += 8)
                masks[index].AsSpan(y * BlockStride + x, 8)
                    .CopyTo(result.AsSpan(bntxStart + texture.Address(x, y), 8));
        }
        return result;
    }

    private static string ReadName(ReadOnlySpan<byte> bytes, int offset)
    {
        if ((uint)offset >= bytes.Length)
            throw Unsupported();
        var remaining = bytes[offset..];
        var end = remaining.IndexOf((byte)0);
        if (end is < 1 or > 256)
            throw Unsupported();
        return Encoding.ASCII.GetString(remaining[..end]);
    }

    private static InvalidDataException Unsupported() => new("Unsupported opening title archive layout.");

    private sealed record Texture(int Offset, int Length, int GroupHeight)
    {
        internal const int GroupsWide = (BlockStride + 63) / 64;

        internal int Address(int x, int y) =>
            Offset + y / (8 * GroupHeight) * GroupsWide * 512 * GroupHeight
            + x / 64 * 512 * GroupHeight + y % (8 * GroupHeight) / 8 * 512
            + x % 64 / 32 * 256 + y % 8 / 2 * 64 + x % 32 / 16 * 32 + y % 2 * 16 + x % 16;
    }
}
