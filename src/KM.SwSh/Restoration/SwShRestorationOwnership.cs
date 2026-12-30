// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Core.Semantics;
using KM.SwSh.Editing;

namespace KM.SwSh.Restoration;

// Only verify an owned file if this preview actually needs its ownership.
internal sealed class SwShRestorationOwnership
{
    private readonly ProjectPaths original;
    private readonly SwShRestorationView? view;
    private readonly Dictionary<string, OutputFileState> eligible = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> verified = new(StringComparer.Ordinal);

    internal SwShRestorationOwnership(ProjectPaths paths)
    {
        original = SwShChangePlanSourceGuard.OriginalPaths(paths);
        view = SwShChangePlanSourceGuard.RestorationView(paths);
        if (string.IsNullOrWhiteSpace(original.OutputRootPath) || !new OutputWorkspaceStorage(original).HasMaterial) return;
        var coordinator = OutputTransactionCoordinator.ForProject(original);
        var project = ProjectIdentity.FromPaths(original);
        foreach (var record in coordinator.GetOwnershipInventorySnapshotAsync().GetAwaiter().GetResult().Inventory.Files)
        {
            if (!coordinator.OwnershipScopeMatches(record, project, GameFamily.SwordShield)
                || record.RuntimeMutableDescriptor is not null
                || record.Claims.Any(c => c.OwnerId.Value != "sword-shield-verified-editor" && !OutputCreatorProvenance.IsClaim(c))
                || !record.Claims.Any(c => c.OwnerId.Value == "sword-shield-verified-editor")) continue;
            eligible.Add(record.Path.Value, record.CurrentState);
        }
    }

    internal bool Contains(string path) => TryGetValue(path, out var fingerprint) && fingerprint is not null;

    internal bool TryGetValue(string path, out string? fingerprint)
    {
        if (eligible.Remove(path, out var expected))
        {
            var file = Path.Combine(original.OutputRootPath!, path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(file))
            {
                // A fallback to identical base data must not mask a missing owned copy.
                if (expected.Exists) verified.Add(path, null);
            }
            else
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length == expected.LengthBytes && stream.Length <= SwShRestorationSourceBudget.MaximumBytes(path)
                    && Convert.ToHexStringLower(SHA256.HashData(stream)) == expected.Sha256)
                    verified.Add(path, view?.ExpectedFingerprint(path, expected.Sha256!) ?? expected.Sha256!);
            }
        }
        return verified.TryGetValue(path, out fingerprint);
    }

    internal IReadOnlySet<string> For(IEnumerable<SwShRestorationContribution> items) =>
        items.Select(c => c.Path).Where(Contains).ToHashSet(StringComparer.Ordinal);
}
