// SPDX-License-Identifier: GPL-3.0-only

using Google.FlatBuffers;
using KM.Formats.ZA.Trinity;

namespace KM.Formats.ZA;

/// <summary>
/// A single replacement file in a separate archive. The original pack stays
/// available for every other file, including effects shared by multiple moves.
/// </summary>
public sealed class ZaTrinityStandalonePack
{
    private readonly int capacity;

    public ZaTrinityStandalonePack(string virtualPath, int capacity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(virtualPath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(capacity, 1024 * 1024);
        FileHash = ZaTrinityPathHasher.HashPath(virtualPath);
        Path = $"arc/kme_{FileHash:x16}.trpak";
        this.capacity = capacity;
        // Measure the header with the same FlatBuffer alignment as the actual file.
        var aligned = (capacity - 1) & ~7;
        Size = aligned + Build(new byte[capacity - aligned]).Length;
    }

    public ulong FileHash { get; }
    public string Path { get; }
    public int Size { get; }

    public byte[] Encode(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > capacity)
        {
            throw new InvalidDataException("Unexpected replacement file size.");
        }

        var result = Build(bytes);
        if (result.Length > Size)
        {
            throw new InvalidDataException("Replacement archive exceeds the reviewed pack size.");
        }

        // Keep the descriptor deterministic when an optional timeline branch is removed.
        Array.Resize(ref result, Size);
        return result;
    }

    public byte[] Decode(byte[] bytes)
    {
        if (bytes.Length != Size)
        {
            throw new InvalidDataException("Unexpected standalone pack size.");
        }

        try
        {
            var pack = PackedArchive.GetRootAsPackedArchive(new ByteBuffer(bytes));
            if (pack.FileHashesLength == 1 && pack.FileHashes(0) == FileHash
                && pack.FilesLength == 1 && pack.Files(0) is { } file
                && file.EncryptionType == -1 && file.FileBufferLength > 0 && file.FileBufferLength <= capacity
                && file.FileSize == (ulong)file.FileBufferLength)
            {
                var data = file.GetFileBufferArray();
                if (bytes.AsSpan().SequenceEqual(Encode(data)))
                {
                    return data;
                }
            }
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException("Invalid standalone pack.", ex);
        }

        throw new InvalidDataException("Unrecognized standalone pack contents.");
    }

    private byte[] Build(byte[] bytes)
    {
        var builder = new FlatBufferBuilder(bytes.Length + 128);
        var buffer = PackedFile.CreateFileBufferVectorBlock(builder, bytes);
        var file = PackedFile.CreatePackedFile(builder, encryption_type: -1, file_size: (ulong)bytes.Length, file_bufferOffset: buffer);
        var files = PackedArchive.CreateFilesVector(builder, [file]);
        var hashes = PackedArchive.CreateFileHashesVector(builder, [FileHash]);
        var root = PackedArchive.CreatePackedArchive(builder, hashes, files);
        builder.Finish(root.Value);
        return builder.SizedByteArray();
    }
}
