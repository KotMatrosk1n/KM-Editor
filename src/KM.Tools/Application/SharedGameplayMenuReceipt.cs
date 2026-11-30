// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using KM.Api.RuntimeSettings;
using KM.Formats.Executable;
using KM.Formats.SwSh;
using KM.SV.RuntimeSettings;
using KM.SwSh.RuntimeSettings;

namespace KM.Tools.Application;

internal sealed record SharedGameplayMenuFile(string Path, bool Existed, byte[]? Before, byte[] After);

internal sealed record SharedGameplayMenuReceipt(
    int Schema, InGameSettingsPackageDescriptorDto Package, byte[] Journal, SharedGameplayMenuFile[] Files,
    bool ConsoleSettings = true, SwShNativeMenuFeatures? Features = null)
{
    private const string ScarletVioletMainScript = "romfs/script/lua/bin/release/main/main.blua";
    internal const string TrinityManagerRomFsPrefix = "trinity-mod-manager-romfs/";
    private const int MaximumReceiptBytes = 192 * 1024 * 1024;

    public byte[] Write()
    {
        using var output = new MemoryStream();
        using (var compression = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
            JsonSerializer.Serialize(compression, this);
        if (output.Length > MaximumReceiptBytes) throw new InvalidDataException("The shared output receipt is too large.");
        return output.ToArray();
    }

    public static SharedGameplayMenuReceipt Read(byte[] bytes, string titleId)
    {
        using var input = new MemoryStream(bytes, writable: false);
        using var compression = new GZipStream(input, CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        var buffer = new byte[128 * 1024];
        int count;
        while ((count = compression.Read(buffer)) != 0)
        {
            if (decoded.Length + count > MaximumReceiptBytes)
                throw new InvalidDataException("The shared output receipt exceeds its decoded size limit.");
            decoded.Write(buffer, 0, count);
        }
        var receipt = JsonSerializer.Deserialize<SharedGameplayMenuReceipt>(decoded.ToArray());
        var scarletViolet = IsScarletViolet(titleId);
        if (receipt is null || receipt.Schema != 1 || receipt.Package?.TitleId != titleId
            || receipt.Features is { } features && (uint)features is < 1 or > 7
            || receipt.Journal is null || receipt.Files is null
            || (scarletViolet ? receipt.ConsoleSettings || receipt.Files.Length is not (23 or 24 or 43 or 44) : receipt.Files.Length != 23)
            || receipt.Files.Any(file => file is null || !IsComponentPath(file.Path, scarletViolet) || file.After is null
                || file.After.Length > 128 * 1024 * 1024 || file.Before?.Length > 128 * 1024 * 1024)
            || receipt.Files.Select(file => file.Path).Distinct(StringComparer.Ordinal).Count() != receipt.Files.Length
            || scarletViolet && !HasScarletVioletComponents(receipt.Files))
            throw new InvalidDataException("The shared output receipt is invalid for this game.");
        return receipt;
    }

    internal static bool IsComponentPath(string? path, bool scarletViolet = false)
    {
        if (path is null) return false;
        if (path is "exefs/main" or "exefs/main.npdm" or "exefs/subsdk9") return true;
        if (scarletViolet && path == "exefs/subsdk8") return true;
        if (scarletViolet) path = ToVirtualComponentPath(path);
        if (scarletViolet && path == ScarletVioletMainScript) return true;
        var parts = path.Split('/');
        if (scarletViolet)
            return parts.Length == 6 && parts[0] == "romfs" && parts[1] == "message" && parts[2] == "dat"
                && Languages.Contains(parts[3], StringComparer.Ordinal) && parts[4] == "common"
                && parts[5] is "option.dat" or "option.tbl" or "status.dat" or "status.tbl";
        return parts.Length == 6 && parts[0] == "romfs" && parts[1] == "bin" && parts[2] == "message"
            && Languages.Contains(parts[3], StringComparer.Ordinal) && parts[4] == "common"
            && parts[5] is "option.dat" or "option.tbl";
    }

    internal static readonly string[] Languages =
        ["English", "French", "German", "Italian", "JPN", "JPN_KANJI", "Korean", "Simp_Chinese", "Spanish", "Trad_Chinese"];

    private static bool IsScarletViolet(string titleId) => titleId is "0100A3D008C5C000" or "01008F6008C5E000";

    private static bool HasScarletVioletComponents(SharedGameplayMenuFile[] files)
    {
        var manager = files.Any(file => file.Path.StartsWith(TrinityManagerRomFsPrefix, StringComparison.Ordinal));
        if (manager && files.Any(file => file.Path.StartsWith("romfs/", StringComparison.Ordinal))) return false;
        var paths = files.Select(file => ToVirtualComponentPath(file.Path)).ToHashSet(StringComparer.Ordinal);
        var bypass = paths.Contains("exefs/subsdk8");
        return paths.Contains("exefs/main")
            && (bypass
                ? !manager && !paths.Contains("exefs/main.npdm") && !paths.Contains("exefs/subsdk9")
                : paths.Contains("exefs/main.npdm") && paths.Contains("exefs/subsdk9"))
            && paths.Contains(ScarletVioletMainScript)
            && Languages.All(language => paths.Contains($"romfs/message/dat/{language}/common/option.dat")
                && paths.Contains($"romfs/message/dat/{language}/common/option.tbl"));
    }

    internal static string ToVirtualComponentPath(string path) =>
        path.StartsWith(TrinityManagerRomFsPrefix, StringComparison.Ordinal)
            ? "romfs/" + path[TrinityManagerRomFsPrefix.Length..] : path;

    public Dictionary<string, byte[]?> RemoveFrom(IReadOnlyDictionary<string, byte[]?> current)
    {
        var restored = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
        foreach (var file in Files.Where(file => file.Path.StartsWith("exefs/", StringComparison.Ordinal)))
        {
            var bytes = current[file.Path];
            restored[file.Path] = bytes is null ? null : file.Before is null
                ? bytes.AsSpan().SequenceEqual(file.After) ? null : throw Conflict()
                : file.Path == "exefs/main" ? ReverseMain(file.Before, file.After, bytes, IsScarletViolet(Package.TitleId))
                : ReverseBytes(file.Before, file.After, bytes);
        }
        if (IsScarletViolet(Package.TitleId))
        {
            RestoreScarletVioletRomFs(current, restored);
            return restored;
        }

        foreach (var language in Languages)
        {
            var prefix = $"romfs/bin/message/{language}/common/option";
            var dataFile = Files.Single(file => file.Path == prefix + ".dat");
            var keysFile = Files.Single(file => file.Path == prefix + ".tbl");
            var data = current[dataFile.Path];
            var keys = current[keysFile.Path];
            if (data is null && keys is null)
            {
                restored[dataFile.Path] = null;
                restored[keysFile.Path] = null;
                continue;
            }
            // Reconstruct a deleted partner with its reviewed installed form so
            // the surviving table can still be restored by stable message key.
            data ??= dataFile.After;
            keys ??= keysFile.After;
            var beforeKeys = SwShAhtbFile.Parse(keysFile.Before ?? throw Conflict()).Entries;
            var afterKeys = SwShAhtbFile.Parse(keysFile.After).Entries;
            var afterLines = SwShGameTextFile.Parse(dataFile.After).Lines;
            var added = afterKeys.Take(afterLines.Count)
                .Select((key, index) => (key, index)).Where(pair => !beforeKeys.Contains(pair.key)).ToArray();
            foreach (var (key, index) in added.Reverse())
            {
                var observedKeys = SwShAhtbFile.Parse(keys).Entries;
                var observedLines = SwShGameTextFile.Parse(data).Lines;
                if (observedKeys.Count < observedLines.Count) throw Conflict();
                var positions = observedKeys.Select((entry, position) => (entry, position))
                    .Where(pair => pair.entry.Name == key.Name).ToArray();
                if (positions.Length == 0) continue;
                if (positions.Length != 1 || positions[0].entry != key
                    || positions[0].position >= observedLines.Count
                    || observedLines[positions[0].position] != afterLines[index]) throw Conflict();
                var result = CoordinatedGameTextAuthoring.Delete(
                    [new(language, data, keys)], [language], key.Name, GameTextNullLineEncoding.LegacyCountOne).Single();
                data = result.Data;
                keys = result.Keys;
            }
            restored[dataFile.Path] = data;
            restored[keysFile.Path] = keys;
        }
        return restored;
    }

    private void RestoreScarletVioletRomFs(IReadOnlyDictionary<string, byte[]?> current,
        Dictionary<string, byte[]?> restored)
    {
        var script = Files.Single(file => ToVirtualComponentPath(file.Path) == ScarletVioletMainScript);
        var bytes = current[script.Path];
        restored[script.Path] = bytes is null ? null : bytes.AsSpan().SequenceEqual(script.After)
            ? script.Before : SvGameplayOptionsLuaTransformer.RemoveSupportedSource(bytes);

        foreach (var language in Languages)
        {
            var prefix = $"romfs/message/dat/{language}/common/option";
            var dataFile = Files.Single(file => ToVirtualComponentPath(file.Path) == prefix + ".dat");
            var keysFile = Files.Single(file => ToVirtualComponentPath(file.Path) == prefix + ".tbl");
            var data = current[dataFile.Path];
            var keys = current[keysFile.Path];
            if (data is null && keys is null)
            {
                restored[dataFile.Path] = null;
                restored[keysFile.Path] = null;
                continue;
            }

            data ??= dataFile.After;
            keys ??= keysFile.After;
            if (data.AsSpan().SequenceEqual(dataFile.After) && keys.AsSpan().SequenceEqual(keysFile.After))
            {
                restored[dataFile.Path] = dataFile.Before;
                restored[keysFile.Path] = keysFile.Before;
                continue;
            }

            // Undo the installed rows by key so Text editor changes in the current pair survive.
            var installedRows = SwShAhtbFile.Parse(keysFile.After).Entries
                .Where(entry => entry.Name.StartsWith("km_ui_gameplay_", StringComparison.Ordinal))
                .ToDictionary(entry => entry.Name, StringComparer.Ordinal);
            var presentRows = SwShAhtbFile.Parse(keys).Entries
                .Where(entry => installedRows.ContainsKey(entry.Name)).ToArray();
            foreach (var row in presentRows.Reverse())
            {
                if (installedRows[row.Name] != row) throw Conflict();
                var result = CoordinatedGameTextAuthoring.Delete(
                    [new(language, data, keys)], [language], row.Name, GameTextNullLineEncoding.PayloadCountTwo).Single();
                data = result.Data;
                keys = result.Keys;
            }
            restored[dataFile.Path] = data;
            restored[keysFile.Path] = keys;
        }

        // These captions belong to the IV and EV Screen. Gameplay may have repaired
        // their loose partners on enable. Preserve subsequent writes and resets.
        foreach (var file in Files.Where(file => file.Path.EndsWith("/status.dat", StringComparison.Ordinal)
            || file.Path.EndsWith("/status.tbl", StringComparison.Ordinal)))
            restored[file.Path] = current[file.Path];
    }

    private static byte[] ReverseMain(byte[] before, byte[] after, byte[] current, bool scarletViolet)
    {
        if (NsoRegisteredRegionCompositionVerifier.SemanticallyMatches(after, current)
            || NsoRegisteredRegionCompositionVerifier.SemanticallyMatches(current, after)) return before.ToArray();
        if (current.AsSpan().SequenceEqual(before)) return current;
        var original = NsoFile.Parse(before);
        var installed = NsoFile.Parse(after);
        var observed = NsoFile.Parse(current);
        if (!observed.BuildId.AsSpan().SequenceEqual(original.BuildId)
            || observed.Version != original.Version || observed.Flags != original.Flags
            || observed.Segments.Where((segment, index) => segment.Header.MemoryOffset
                != original.Segments[index].Header.MemoryOffset).Any()) throw Conflict();
        foreach (var segment in observed.Segments)
            if (!NsoFile.ComputeHash(segment.DecompressedData).AsSpan().SequenceEqual(segment.Hash)) throw Conflict();
        var originalText = original.Text.DecompressedData;
        var installedText = installed.Text.DecompressedData;
        var observedText = observed.Text.DecompressedData;
        if (scarletViolet && installedText.Length > originalText.Length)
        {
            // S/V adds a code tail and a BSS reservation. Other editors write
            // their own regions of this same NSO without removing either.
            if (observedText.Length != installedText.Length
                || !observedText.AsSpan(originalText.Length).SequenceEqual(installedText.AsSpan(originalText.Length)))
                throw Conflict();
            const int bssSizeOffset = 0x3C;
            var installedBss = BinaryPrimitives.ReadUInt32LittleEndian(installed.RawHeader.AsSpan(bssSizeOffset));
            var observedBss = BinaryPrimitives.ReadUInt32LittleEndian(observed.RawHeader.AsSpan(bssSizeOffset));
            if (observedBss != installedBss) throw Conflict();
            var header = observed.RawHeader.ToArray();
            original.RawHeader.AsSpan(bssSizeOffset, sizeof(uint)).CopyTo(header.AsSpan(bssSizeOffset));
            observed = observed with { RawHeader = header };
            observedText = observedText[..originalText.Length];
            installedText = installedText[..originalText.Length];
        }
        return observed.Write(
            ReverseBytes(originalText, installedText, observedText),
            ReverseBytes(original.Ro.DecompressedData, installed.Ro.DecompressedData, observed.Ro.DecompressedData),
            ReverseBytes(original.Data.DecompressedData, installed.Data.DecompressedData, observed.Data.DecompressedData));
    }

    private static byte[] ReverseBytes(byte[] before, byte[] after, byte[] current)
    {
        if (current.AsSpan().SequenceEqual(after)) return before.ToArray();
        if (current.AsSpan().SequenceEqual(before)) return current;
        if (before.Length != after.Length) throw Conflict();
        var result = current.ToArray();
        for (var i = 0; i < before.Length; i++)
        {
            if (before[i] == after[i]) continue;
            if (i >= current.Length || current[i] != before[i] && current[i] != after[i]) throw Conflict();
            result[i] = before[i];
        }
        return result;
    }

    private static InvalidDataException Conflict() => new(
        "The installed native features cannot restore a region changed by another edit. The existing files were preserved.");
}
