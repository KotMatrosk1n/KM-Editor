// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using KM.Core.Files;

namespace KM.Core.Output;

// This directory is outside both the mod and the workspace. Only the individual
// user's protected files can vouch for a document that now belongs to a group.
// Each receipt binds the bytes to one output root, exact game and document.
internal sealed class WindowsMetadataVerification(string root)
{
    private string ReceiptPath(string document)
    {
        var name = Path.GetFileName(document);
        var parent = Path.GetFileName(Path.GetDirectoryName(document))!;
        var slot = name switch
        {
            "history.json" or "ownership.json" => name,
            "manifest.json" => "checkpoint-" + new OutputCheckpointId(parent).Value,
            "journal.json" => "transaction-" + new OutputTransactionId(
                parent.StartsWith("preparing-", StringComparison.Ordinal) ? parent[10..] : parent).Value,
            _ when parent == "transaction-journals" => "transaction-" + new OutputTransactionId(Path.GetFileNameWithoutExtension(name)).Value,
            _ => throw new OutputPathSecurityException(),
        };
        var path = Path.Combine(root, slot + ".sha256");
        if (!FileSystemPathBoundary.HasSafeExistingAncestorChain(path)) throw new OutputPathSecurityException();
        return path;
    }

    internal bool HasRecords => Directory.Exists(root);

    [SupportedOSPlatform("windows")]
    private void ValidateRoot(SecurityIdentifier user)
    {
        OutputPathSafety.ValidatePrivateWindowsAcl(new DirectoryInfo(root).GetAccessControl(
            AccessControlSections.Access | AccessControlSections.Owner), user);
    }

    [SupportedOSPlatform("windows")]
    internal bool Verify(string document, FileStream input)
    {
        // Payloads are never instructions. Their consumers independently check the
        // length and content hash against a verified manifest or artifact identity.
        var parent = Path.GetFileName(Path.GetDirectoryName(document));
        if (parent is "content" or "preservation" && document.EndsWith(".bin", StringComparison.Ordinal))
            return !input.CanWrite;
        if (input.Length > OutputLimits.MaximumMetadataDocumentBytes) return false;
        var path = ReceiptPath(document);
        if (!File.Exists(path)) return false;
        using var identity = WindowsIdentity.GetCurrent();
        ValidateRoot(identity.User!);
        using var receipt = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        OutputPathSafety.ValidatePrivateWindowsAcl(receipt.GetAccessControl(), identity.User!);
        if (receipt.Length != 64 || !WindowsPendingMarker.HasSingleDataStream(receipt.SafeFileHandle)) return false;
        Span<byte> expected = stackalloc byte[64];
        receipt.ReadExactly(expected);
        if (!expected[..32].SequenceEqual(Identity(path))) return false;
        var actual = SHA256.HashData(input);
        input.Position = 0;
        return expected[32..].SequenceEqual(actual);
    }

    private static byte[] Identity(string path) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant()));

    [SupportedOSPlatform("windows")]
    internal PendingReceipt Prepare(string document, ReadOnlySpan<byte> serialized)
    {
        var path = ReceiptPath(document);
        OutputPathSafety.CreatePrivateStorageDirectory(root);
        using var identity = WindowsIdentity.GetCurrent();
        ValidateRoot(identity.User!);
        var temporary = Path.Combine(root, Guid.NewGuid().ToString("N") + ".tmp");
        var output = OutputPathSafety.OpenStorageFile(temporary, new FileStreamOptions
            { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None }, portable: false);
        var receipt = new PendingReceipt(temporary, path);
        try
        {
            using (output)
            {
                output.Write(Identity(path));
                output.Write(SHA256.HashData(serialized));
            }
            return receipt;
        }
        catch
        {
            receipt.Dispose();
            throw;
        }
    }

    internal sealed class PendingReceipt(string temporary, string path) : IDisposable
    {
        private bool published;

        internal void Publish()
        {
            File.Move(temporary, path, overwrite: true);
            published = true;
        }

        public void Dispose()
        {
            if (published) return;
            try { File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    internal void Forget(string document)
    {
        var path = ReceiptPath(document);
        if (!OperatingSystem.IsWindows() || !File.Exists(path)) return;
        using var identity = WindowsIdentity.GetCurrent();
        ValidateRoot(identity.User!);
        File.Delete(path);
    }
}
