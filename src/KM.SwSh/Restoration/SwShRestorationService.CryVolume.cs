// SPDX-License-Identifier: GPL-3.0-only
using KM.Core.Diagnostics;
using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.SwSh.Pokemon;

namespace KM.SwSh.Restoration;

public sealed partial class SwShRestorationService
{
    private static SwShRestorationRepairState AddCryVolume(ProjectPaths paths,
        IDictionary<string, byte[]?> outputs, ISet<ProjectFileReference> sources,
        IEnumerable<SwShPokemonIdentity>? installing = null, bool inspectOnly = false)
    {
        // New installs (including cached preparations) only touch their own voices.
        // Check Integrity uses the effective roster, including restored base dumps.
        var identities = (installing ?? ReadRestoredPokemon(paths, outputs, sources).Installed.Select(row => row.Identity))
            .Select(id => (id.Species, id.Form)).ToArray();
        if (identities.Length == 0) return SwShRestorationRepairState.NotApplicable;
        const string path = SwShRestorationComposer.VoicesPath;
        var bank = outputs.TryGetValue(path, out var proposed) ? proposed : ReadEffective(paths, path, sources);
        if (bank is null) return SwShRestorationRepairState.NotApplicable;
        var result = SwShVoiceWriter.BalanceCries(bank, identities, inspectOnly);
        if (!result.Found) return SwShRestorationRepairState.NotApplicable;
        if (!result.NeedsRepair) return SwShRestorationRepairState.Installed;
        if (result.UpdatedBank is { } updated)
        {
            ValidateVoiceBankSize(updated);
            outputs[path] = updated;
            if (!SwShRestorationSoundMemoryPatcher.NeedsLargeBankBudget(bank.Length)
                && SwShRestorationSoundMemoryPatcher.NeedsLargeBankBudget(updated.Length))
                AddSoundMemory(paths, outputs, sources, updated.Length);
        }
        return SwShRestorationRepairState.Available;
    }

    private static void ValidateVoiceBankSize(byte[] voices)
    {
        if (voices.Length > SwShRestorationSourceBudget.MaximumVoiceBankBytes)
            throw DiagnosticFailure.Invalid("KM-SWSH-RESTORATION-SOUND-BANK-TOO-LARGE",
                $"The shared sound bank Common.bnk would be {voices.Length:N0} bytes. The editor can save up to {SwShRestorationSourceBudget.MaximumVoiceBankBytes:N0} bytes in that file.");
    }
}
