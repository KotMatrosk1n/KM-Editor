// SPDX-License-Identifier: GPL-3.0-only
using KM.Core.Diagnostics;
using KM.Core.Output;
using KM.Formats.PLA;

namespace KM.SwSh.Restoration;

/// <summary>Stable diagnostic fields for support reports. Never copy exception text or a path into the field.</summary>
public static class SwShRestorationFailure
{
    public static DiagnosticFailure Describe(Exception error, string fallback)
    {
        var known = DiagnosticFailure.From(error);
        if (known is not null) return known;
        return new(fallback, "restoration:" + Reason(error));
    }

    internal static string Reason(Exception error) => error switch
    {
        UnauthorizedAccessException => "accessDenied",
        DirectoryNotFoundException => "directoryMissing",
        FileNotFoundException missing => MissingFile(missing),
        DllNotFoundException => "runtimeMissing",
        EntryPointNotFoundException or BadImageFormatException => "runtimeIncompatible",
        EndOfStreamException => "truncatedData",
        PathTooLongException => "pathTooLong",
        IOException io when (io.HResult & 0xffff) is 32 or 33 => "fileLocked",
        IOException io when (io.HResult & 0xffff) is 39 or 112 => "diskFull",
        IOException => "ioError",
        InvalidDataException data => InvalidData(data.Message),
        System.Text.Json.JsonException => "invalidJson",
        OverflowException => "numericOverflow",
        OutOfMemoryException => "outOfMemory",
        OutputLimitExceededException => "outputLimit",
        OutputRootLockTimeoutException => "outputBusy",
        OutputOwnershipConflictException => "outputOwnershipConflict",
        OutputPathSecurityException => "unsafeOutputPath",
        OutputCoordinatorException => "outputError",
        ArgumentException => "invalidArgument",
        NotSupportedException => "unsupported",
        _ => "unexpected",
    };

    private static string MissingFile(FileNotFoundException error) => Path.GetFileName(error.FileName) switch
    {
        "data.trpfd" => "missingTrinityDescriptor",
        "data.trpfs" => "missingTrinityFileSystem",
        "poke_resource_table.trpmcatalog" => "missingPokemonCatalog",
        "personal_data_total.perbin" => "missingPersonalTable",
        PlaCompressionRuntime.RequiredFileName => "missingCompressionLibrary",
        _ when error.Message.StartsWith("Scarlet/Violet Trinity file '", StringComparison.Ordinal)
            || error.Message.StartsWith("Pokemon Legends Z-A Trinity file '", StringComparison.Ordinal) => "missingArchiveEntry",
        _ => "fileMissing",
    };

    private static string InvalidData(string message) => message switch
    {
        "A restoration preparation is already running. Wait for it or cancel it." => "preparationBusy",
        "Restoration preparation is no longer available for this project." => "preparationExpired",
        "This restoration definition is not supported." or "This restoration is not supported for the selected target." => "unsupportedTarget",
        "The donor game is not supported." => "unsupportedSource",
        "The donor path is invalid." => "invalidSourcePath",
        "The donor changed during preparation. Select it again and retry." or "Restoration input changed while reading."
            or "The PLA donor archive changed during preparation." => "sourceChanged",
        "Restoration inputs exceed the preparation memory budget." or "The PLA donor members exceed the decoded source budget." => "memoryLimit",
        "Restoration input exceeds its file budget." or "The donor file exceeds its size limit."
            or "The PLA donor member exceeds its size limit." => "fileSizeLimit",
        "Prepared restoration belongs to another game edition." => "wrongEdition",
        "Restoration state belongs to another project scope." => "wrongProject",
        "The private restoration artifact is missing." => "missingArtifact",
        "The private restoration artifact has changed." or "Restoration artifact length has changed."
            or "Restoration artifact content does not match its identity." => "artifactChanged",
        "Restoration artifact identity is invalid." => "invalidArtifact",
        "Prepared restoration definition does not match the selection."
            or "Staged restoration metadata does not match its prepared definition." => "wrongDefinition",
        "Select a Sword or Shield 1.3.2 project with Base RomFS, Base ExeFS and an output folder."
            or "Select a Sword or Shield project with a base dump and output folder." => "invalidProject",
        "Restoration selections are missing, duplicated, or excessive." or "Restoration selections are excessive." => "invalidSelections",
        "Restoration selection changed after staging. Stage it again." => "selectionChanged",
        "This Pokemon is no longer an external installation. Reload the restoration list and stage again." => "installationChanged",
        "Prepare this restoration again to use its separate model files." => "preparationOutdated",
        _ when message.EndsWith("Prepare this restoration again or use Update Asset.", StringComparison.Ordinal) => "preparationOutdated",
        "Only an installed, owned restoration can be removed." => "removalNotOwned",
        "Update assets only for an existing owned restoration without changing its enabled state." => "invalidAssetUpdate",
        "Source Pokemon gameplay identity is missing or ambiguous." => "invalidGameplayIdentity",
        "The PLA compression runtime is incompatible or incomplete. Check the support folder." => "runtimeIncompatible",
        "Base-form camp rig is not qualified." or "Base-form camp rig requires another conversion adapter."
            or "Camp calibration source rig is unsupported." => "unsupportedCampRig",
        "Donor voice bank is missing or ambiguous." => "missingVoiceBank",
        "Donor cry media is unavailable or oversized." or "Embedded donor cry is missing or oversized."
            or "PLA cry media is unavailable or oversized." => "unavailableCry",
        "The reserved new species learnset row is occupied in Base RomFS." => "occupiedLearnset",
        "The PLA restoration destination is occupied." => "occupiedDestination",
        "The native parent's evolution table is full." => "evolutionTableFull",
        "The source species name does not match the registered identity." => "speciesNameMismatch",
        _ when message.StartsWith("A native donor resource is missing:", StringComparison.Ordinal) => "missingNativeResource",
        _ when message.StartsWith("Required animation is unavailable:", StringComparison.Ordinal)
            || message.StartsWith("Required Z-A motion is unavailable:", StringComparison.Ordinal)
            || message.StartsWith("Base-form camp source motion is missing:", StringComparison.Ordinal) => "missingAnimation",
        _ when message.Contains("decompress", StringComparison.OrdinalIgnoreCase) => "decompressionFailed",
        _ when message.Contains("Trinity", StringComparison.Ordinal) => "invalidArchive",
        _ when message.StartsWith("Restoration state ", StringComparison.Ordinal) => "invalidState",
        _ when message.StartsWith("Restoration customization ", StringComparison.Ordinal) => "invalidCustomization",
        _ when message.StartsWith("PLA restoration catalog ", StringComparison.Ordinal) => "invalidPokemonCatalog",
        _ when message.Contains("adapter", StringComparison.Ordinal) => "unsupportedConversion",
        _ => "invalidData",
    };
}
