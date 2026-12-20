// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using KM.Core.Diagnostics;
using KM.Core.Projects;
using KM.Formats.Executable;

namespace KM.SwSh.ExeFs;

internal static class SwShItemEvolutionLevelPatcher
{
    internal const string Owner = "Item Evolution Levels";
    // Both 1.3.2 builds have the same evaluator, dispatch table and getter addresses.
    private const int Start = 0x7838F8;
    private const int End = 0x783990;
    private const int Table = 0x2044300 - 0x1901000;
    private const string OriginalHash = "AA490C878047F3CA1430C40C568A0E801481E9875D180DB460D1703E25860FFF";
    private const string InstalledHash = "C6377C31E20DE04E6F9D8019B615EB08E2D05A1A65C2E1944BD65DFDF7F7AF7D";

    internal static readonly SwShExeFsReservedRegion Reservation = new(Owner, "item-evolution-levels",
        SwShExeFsReservedRegionLedger.ExeFsMainPath, "main.text", Start, End - Start,
        "Minimum levels for item evolutions", "do-not-overwrite");

    internal static bool HasInstalledPatch(byte[] bytes)
    {
        try
        {
            var main = NsoFile.Inspect(bytes);
            return SwShExecutableMergeSupport.GameForBuild(Convert.ToHexString(main.BuildId)) is { } game
                && IsInstalled(main, game);
        }
        catch (InvalidDataException) { return false; }
    }

    private static string BodyHash(byte[] text) => Convert.ToHexString(SHA256.HashData(text.AsSpan(Start, End - Start)));

    internal static void ValidateChanges(NsoFile original, NsoFile merged, ProjectGame game)
    {
        // Unrelated merges need no assumptions about the callers of a stock evaluator.
        var before = original.Text.DecompressedData;
        var after = merged.Text.DecompressedData;
        if (before.Length >= End && after.Length >= End && BodyHash(before) == OriginalHash && BodyHash(after) == OriginalHash)
            return;
        _ = IsInstalled(original, game);
        _ = IsInstalled(merged, game);
    }

    private const string BaseUnsupported = "KM-SWSH-ITEM-EVOLUTION-BASE-UNSUPPORTED";
    private const string PatchConflict = "KM-SWSH-ITEM-EVOLUTION-PATCH-CONFLICT";
    private const string VerificationFailed = "KM-SWSH-ITEM-EVOLUTION-OUTPUT-VERIFICATION-FAILED";

    internal static bool IsInstalled(NsoFile main, ProjectGame game)
    {
        var text = main.Text.DecompressedData;
        var ro = main.Ro.DecompressedData;
        if (game is not (ProjectGame.Sword or ProjectGame.Shield)
            || SwShExecutableMergeSupport.GameForBuild(Convert.ToHexString(main.BuildId)) != game
            || main.Text.Header.MemoryOffset != 0 || main.Ro.Header.MemoryOffset != 0x1901000
            || main.Data.Header.MemoryOffset != 0x24DB000 || text.Length < 0x7CB38C || ro.Length < Table + 35 * 4)
            throw DiagnosticFailure.Invalid(BaseUnsupported, "Item evolution levels require the selected game's 1.3.2 executable.");

        // Guard all four dispatch targets, the row layout, the getters and the shared callers.
        using var context = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        context.AppendData(text.AsSpan(0x764DF0, 0x10)); // GetEvolutionLevel
        context.AppendData(text.AsSpan(0x77A5F0, 0x78)); // GetLevel
        context.AppendData(text.AsSpan(0x77CCF0, 8));
        context.AppendData(text.AsSpan(0x77DB00, 0x70));
        context.AppendData(text.AsSpan(0x783750, Start - 0x783750));
        context.AppendData(text.AsSpan(0x7867D0, 0xA4)); // Level byte at row offset 7
        context.AppendData(text.AsSpan(0x797160, 8));
        context.AppendData(text.AsSpan(0x7ADA5C, 8));
        context.AppendData(text.AsSpan(0x7CB384, 8));
        context.AppendData(ro.AsSpan(Table, 35 * 4));
        if (Convert.ToHexString(context.GetHashAndReset()) != "3F98EF78B94281C536D84BF1FFC9C324D724191BD9D111075A05989E62BE9C93")
            throw DiagnosticFailure.Invalid(PatchConflict, "The item evolution routines contain incompatible changes.");

        return BodyHash(text) switch
        {
            OriginalHash => false,
            InstalledHash => true,
            _ => throw DiagnosticFailure.Invalid(PatchConflict, "The item evolution level check is incomplete or conflicts with another patch."),
        };
    }

    private static NsoFile Read(byte[] bytes, bool editable = false)
    {
        var main = editable ? NsoFile.Parse(bytes) : NsoFile.Inspect(bytes);
        foreach (var (segment, flag) in new[] { (main.Text, NsoFlags.CheckHashText), (main.Ro, NsoFlags.CheckHashRo), (main.Data, NsoFlags.CheckHashData) })
            if (main.Flags.HasFlag(flag) && !NsoFile.ComputeHash(segment.DecompressedData).SequenceEqual(segment.Hash))
                throw DiagnosticFailure.Invalid("KM-SWSH-ITEM-EVOLUTION-CHECKSUM-INVALID", "The item evolution executable has an invalid segment checksum.");
        return main;
    }

    private static NsoFile ReadChecked(byte[] bytes, bool editable, string code)
    {
        try
        {
            return Read(bytes, editable);
        }
        catch (Exception error) when (DiagnosticFailure.From(error) is null
            && error is InvalidDataException or IOException or ArgumentException or OverflowException or NotSupportedException)
        {
            throw DiagnosticFailure.Invalid(code, error.Message, cause: error);
        }
    }

    private static (NsoFile Original, NsoFile Current, bool Installed) Inspect(
        byte[] baseline, byte[] source, ProjectGame game, bool editable)
    {
        var original = ReadChecked(baseline, editable && ReferenceEquals(baseline, source), BaseUnsupported);
        if (IsInstalled(original, game))
            throw DiagnosticFailure.Invalid(BaseUnsupported, "Select the original Base ExeFS to repair item evolution levels.");
        if (ReferenceEquals(baseline, source)) return (original, original, false);
        var current = ReadChecked(source, editable, PatchConflict);
        try
        {
            SwShExeFsMainComparison.EnsureCompatibleBaseLayout(original, current, Owner);
        }
        catch (InvalidDataException error)
        {
            throw DiagnosticFailure.Invalid(PatchConflict, error.Message, cause: error);
        }
        return (original, current, IsInstalled(current, game));
    }

    internal static bool Check(byte[] baseline, byte[] source, ProjectGame game) => Inspect(baseline, source, game, editable: false).Installed;

    internal static byte[] Apply(byte[] baseline, byte[] source, ProjectGame game) => Set(baseline, source, game, true);

    internal static byte[] RestoreFromBase(byte[] baseline, byte[] source, ProjectGame game) => Set(baseline, source, game, false);

    private static byte[] Set(byte[] baseline, byte[] source, ProjectGame game, bool install)
    {
        var (original, current, installed) = Inspect(baseline, source, game, editable: true);
        if (installed == install) return source;
        var text = current.Text.DecompressedData.ToArray();
        if (install) Install(text);
        else original.Text.DecompressedData.AsSpan(Start, End - Start).CopyTo(text.AsSpan(Start));

        var output = current.Write(textDecompressedData: text);
        try
        {
            var after = Read(output);
            if (!SwShExeFsMainComparison.StableHeaderBytesMatch(current.RawHeader, after.RawHeader)
                || !after.Text.DecompressedData.SequenceEqual(text)
                || !after.Ro.DecompressedData.SequenceEqual(current.Ro.DecompressedData)
                || !after.Data.DecompressedData.SequenceEqual(current.Data.DecompressedData)
                || IsInstalled(after, game) != install)
                throw new InvalidDataException("The item evolution level patch failed output verification.");
        }
        catch (Exception error) when (error is InvalidDataException or IOException or ArgumentException or OverflowException or NotSupportedException)
        {
            throw DiagnosticFailure.Invalid(VerificationFailed, error.Message, cause: error);
        }
        return output;
    }

    private static void Install(byte[] text)
    {
        void Write(int offset, params ReadOnlySpan<uint> words)
        {
            foreach (var word in words)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(text.AsSpan(offset, 4), word);
                offset += 4;
            }
        }

        // Keep the original dispatch, item comparisons and default false return.
        // Method 8 and both gender checks arrive here with EQ set on success.
        Write(Start, 0x54000341, 0x52800020, 0x1400001B); // b.ne fail, mov w0, #1, b level

        // Methods 17 and 18 must preserve the Pokémon and condition pointers
        // across the gender getter. A mismatched item returns the initial zero.
        Write(0x78390C,
            0x540002C1, 0xA9BF13E1, 0xAA0103E0, // b.ne return, stp x1, x4, [sp, #-16]!, mov x0, x1
            0x97FFE4F6, 0xA8C113E1, 0x7100001F, 0x17FFFFF5); // bl GetGender, pop x1/x4, cmp w0, #0, b check
        Write(0x783930,
            0x540001A1, 0xA9BF13E1, 0xAA0103E0,
            0x97FFE4ED, 0xA8C113E1, 0x7100041F, 0x17FFFFEC); // Same check for gender 1

        // Method 42 also requires the original Wormhole flag at [x2, #4].
        Write(0x783954, 0x54000081);
        Write(0x78395C, 0x35FFFD08, 0x2A1F03E0); // cbnz w8, success, mov w0, wzr

        // Reuse the three duplicate failure returns. Level zero skips the getter.
        Write(0x78396C,
            0x39403088, 0x34FFFFA8, // ldrb w8, [x4, #12], cbz w8, return
            0xB81F0FE8, 0xAA0103E0, // str w8, [sp, #-16]!, mov x0, x1
            0x97FFDB1D, 0xB84107E8, // bl GetLevel, ldr w8, [sp], #16
            0x6B08001F, 0x1A9F37E0, 0x17FFFFF6); // cmp w0, w8, cset w0, hs, b return
    }
}
