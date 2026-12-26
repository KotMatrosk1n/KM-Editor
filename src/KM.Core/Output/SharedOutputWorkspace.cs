// SPDX-License-Identifier: GPL-3.0-only

using System.Text;
using KM.Core.Files;

namespace KM.Core.Output;

/// <summary>Locates the single transaction store for a compatible Sword or Shield output.</summary>
internal sealed class SharedOutputWorkspace(string sharedRoot, string outputKey, string game, string? previousRoot)
{
    public string AppDataRoot => sharedRoot;
    public string LockRoot { get; } = Path.Combine(sharedRoot, "Workspaces", "Output", outputKey);
    private string Parent => Path.GetFullPath("..", sharedRoot);
    private string Binding => Path.Combine(LockRoot, game, "store-location");

    public string Resolve() => ReadBinding() ?? ResolveUnregistered();

    private string ResolveUnregistered() =>
        previousRoot is not null && !SamePath(sharedRoot, previousRoot) && HasStore(previousRoot)
            ? previousRoot : sharedRoot;

    // Runs while holding the shared workspace lock and the physical output lock.
    public void Confirm(string selectedRoot)
    {
        var registered = ReadBinding();
        if (!SamePath(selectedRoot, registered ?? ResolveUnregistered()))
            throw new OutputWorkspaceMigrationException(OutputWorkspaceMigrationFailure.SharedWorkspaceChanged);
        if (SamePath(selectedRoot, sharedRoot)) return;
        if (HasStore(sharedRoot))
            throw new OutputWorkspaceMigrationException(OutputWorkspaceMigrationFailure.SeparateEditorWorkspaces);
        if (registered is not null) return;

        var relative = Path.GetRelativePath(Parent, selectedRoot);
        ResolveBinding(relative);
        OutputPathSafety.CreatePrivateStorageDirectory(Path.GetDirectoryName(Binding)!);
        var temporary = Binding + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = OutputPathSafety.OpenStorageFile(temporary, new FileStreamOptions
                   { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None }, portable: false))
            {
                stream.Write(Encoding.UTF8.GetBytes(relative));
                stream.Flush(flushToDisk: true);
            }
            OutputFileSystemDurability.Move(temporary, Binding, overwrite: false);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private string? ReadBinding()
    {
        if (!FileSystemPathBoundary.HasSafeExistingAncestorChain(Binding)) throw new OutputPathSecurityException();
        if (Directory.Exists(Binding)) throw new OutputPathSecurityException();
        if (!File.Exists(Binding)) return null;
        using var stream = OutputPathSafety.OpenStorageFile(Binding, new FileStreamOptions
            { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read }, portable: false);
        new OutputPathSafety(LockRoot, Path.GetDirectoryName(Binding)!).ValidateSupportMetadataFile(stream);
        if (stream.Length is 0 or > 4096) throw new OutputPathSecurityException();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return ResolveBinding(reader.ReadToEnd());
    }

    private string ResolveBinding(string relative)
    {
        if (Path.IsPathRooted(relative)) throw new OutputPathSecurityException();
        var target = Path.GetFullPath(relative, Parent);
        var relativeTarget = Path.GetRelativePath(Parent, target);
        if (relativeTarget is "." or ".." || relativeTarget.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relativeTarget) || !FileSystemPathBoundary.HasSafeExistingAncestorChain(target))
            throw new OutputPathSecurityException();
        return target;
    }

    private bool HasStore(string appRoot)
    {
        var root = Path.Combine(appRoot, "Workspaces", "Output", outputKey);
        var gameRoot = Path.Combine(root, game);
        var store = Path.Combine(gameRoot, "store");
        if (!FileSystemPathBoundary.HasSafeExistingAncestorChain(store)) throw new OutputPathSecurityException();
        if (File.Exists(Path.Combine(root, "migration.blocked")) || File.Exists(Path.Combine(gameRoot, "migration.ready"))
            || File.Exists(Path.Combine(gameRoot, "legacy.retiring"))
            || Directory.Exists(Path.Combine(gameRoot, "store.pending")) || File.Exists(store)) return true;
        return Directory.Exists(store) && Directory.EnumerateFileSystemEntries(store).Any(entry =>
            Path.GetFileName(entry) is not ("output.lock" or "output-store.marker")
            && (!FileSystemPathBoundary.HasSafeExistingAncestorChain(entry)
                || !Directory.Exists(entry) || Directory.EnumerateFileSystemEntries(entry).Any()));
    }

    private static bool SamePath(string left, string right) => string.Equals(
        Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
