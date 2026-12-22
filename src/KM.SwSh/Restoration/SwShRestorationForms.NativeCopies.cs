// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using KM.Core.Diagnostics;

namespace KM.SwSh.Restoration;

public static partial class SwShRestorationForms
{
    internal static InvalidDataException FormConflict(string resource, string reason, int species, int form,
        int source, int destination, string message) => DiagnosticFailure.Invalid("KM-SWSH-RESTORATION-FORM-CONFLICT",
            message, FormattableString.Invariant($"{resource}:{reason}:{species}:{form}:{source}:{destination}"));

    internal readonly record struct NativeCopy(string Resource, int Species, int Form, int Source, int Destination)
    {
        public string Key => FormattableString.Invariant($"{Resource}:{Species}:{Form}:{Source}:{Destination}");
        public InvalidDataException Conflict(string reason, string message) =>
            FormConflict(Resource, reason, Species, Form, Source, Destination,
                $"Species {Species}, form {Form}, {Resource}, rows {Source} and {Destination}. {message}");
    }

    // Only lives for one preview. Keep the dormant row intact while another restoration still
    // needs the block. When the last one is removed, the edited copy becomes the live row again.
    internal sealed class NativeCopies(IReadOnlyDictionary<string, string?> fingerprints,
        IReadOnlyDictionary<string, string>? previous)
    {
        private sealed record Edit(string Path, int Offset, byte[] Original, byte[] Active, bool CanRestore);
        private readonly Dictionary<NativeCopy, Edit> edits = [];
        private readonly Dictionary<string, string> sources = new(StringComparer.Ordinal);
        private readonly Dictionary<string, byte[]> verified = new(StringComparer.Ordinal);
        public IReadOnlyDictionary<string, string>? Sources => sources.Count == 0 ? null : sources;

        private static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

        private bool Matches(string path, byte[] data)
        {
            if (verified.TryGetValue(path, out var cached)) return ReferenceEquals(cached, data);
            if (!fingerprints.TryGetValue(path, out var expected) || Hash(data) != expected) return false;
            verified.Add(path, data);
            return true;
        }

        public byte[]? Compose(NativeCopy copy, bool normalize, string path, byte[]? file, byte[]? actual,
            byte[]? baseline, string sourcePath, int offset, byte[] original, byte[]? native)
        {
            var customized = !Equal(original, native);
            if (normalize)
            {
                if ((fingerprints.TryGetValue(path, out var targetHash) && targetHash is null)
                    || (fingerprints.TryGetValue(sourcePath, out var sourceHash) && sourceHash is null))
                    throw copy.Conflict("missing", "An editor-owned form file is missing from the output.");
                if (Equal(actual, original)) return baseline;
                if (actual is null || file is null)
                    throw copy.Conflict("missing", "The active native form copy is missing.");
                if (!Matches(path, file) || (customized && sourcePath != path && !Matches(sourcePath, original)))
                    throw copy.Conflict("unverified", "The form data differs from the last verified editor output.");
                var canRestore = !customized || previous?.GetValueOrDefault(copy.Key) == Hash(original);
                edits.Add(copy, new(sourcePath, offset, original, actual, canRestore));
                return baseline;
            }

            if (!Equal(actual, baseline))
                throw copy.Conflict("occupied", "The reserved destination already contains other data.");
            edits.Remove(copy, out var edit);
            if (edit is not null && !Equal(edit.Original, original))
                throw copy.Conflict("diverged", "The original row also changed during restoration.");
            if (customized && edit is not { CanRestore: false }) sources.Add(copy.Key, Hash(original));
            return edit?.Active ?? original;
        }

        public void RestoreUnmapped(Func<string, byte[]?> current, IDictionary<string, byte[]?> outputs)
        {
            foreach (var (copy, edit) in edits)
            {
                var data = current(edit.Path);
                if (!edit.CanRestore || data is null || edit.Offset + edit.Original.Length > data.Length
                    || (edit.Offset == 0 && data.Length != edit.Original.Length)
                    || !data.AsSpan(edit.Offset, edit.Original.Length).SequenceEqual(edit.Original))
                    throw copy.Conflict("diverged", "Cannot safely overwrite edits in the original form data.");
                if (edit.Offset == 0)
                    outputs[edit.Path] = edit.Active;
                else
                {
                    var updated = data.ToArray();
                    edit.Active.CopyTo(updated, edit.Offset);
                    outputs[edit.Path] = updated;
                }
            }
        }
    }
}
