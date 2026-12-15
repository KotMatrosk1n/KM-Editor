// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;

namespace KM.Formats.Models;

public sealed record ModelSignalChange(int Row, int Index, float Value);

/// <summary>Change existing material and visibility samples without retiming or rebuilding unrelated tables.</summary>
public static class ModelAnimationSignals
{
    private sealed record Row(string Name, string Parameter, int Axis, PreviewKey[] Keys);

    private static Row[] Read(byte[] bytes, bool embedded, int frames, int rate)
    {
        if (frames is < 1 or > 18000 || rate is < 1 or > 240) throw new InvalidDataException("Invalid clip timing.");
        var data = new ModelBuffer(bytes);
        var source = new PreviewClip("", frames, rate, false, []);
        var clip = embedded ? SwShPreviewAnimation.Read(data, source, [])
            : PreviewMaterialAnimation.Read(data, source, [], highlightAnimation: true);
        var rows = clip.Visibility.Select(v => new Row(v.Name, "Visibility", -1, v.Keys))
            .Concat(clip.Materials.SelectMany(m => m.Channels.Select((keys, axis) => new Row(m.Material, m.Parameter, axis, keys))))
            .Where(r => r.Keys.Length > 0).ToArray();
        // Do not offer aliased values or defaults that have no physical storage.
        var used = new HashSet<(int, byte)>();
        var aliases = new HashSet<(int, byte)>();
        foreach (var row in rows)
        foreach (var key in row.Keys)
            if (!used.Add((key.ValueOffset, key.ValueMask))) aliases.Add((key.ValueOffset, key.ValueMask));
        return rows.Select(r => r with { Keys = r.Keys.Where(k => k.ValueOffset > 0 &&
            !aliases.Contains((k.ValueOffset, k.ValueMask))).ToArray() }).Where(r => r.Keys.Length > 0).ToArray();
    }

    public static object Describe(ModelTextureResource resource, bool embedded, PreviewClip clip, IEnumerable<string> bindings)
    {
        var rows = Read(resource.Bytes, embedded, clip.Frames, clip.Rate);
        return new { resource.Id, SourceHash = ModelTextureIntent.Hash(resource.Bytes), Bindings = bindings,
            Rows = rows.Select((r, row) => new { Row = row, r.Name, r.Parameter, r.Axis, r.Keys })
                .Where(r => r.Axis < 0 ? clip.Visibility.Any(v => v.Name == r.Name)
                    : clip.Materials.Any(m => m.Material == r.Name && m.Parameter == r.Parameter)) };
    }

    internal static byte[] Apply(byte[] source, bool embedded, int frames, int rate, ModelSignalChange[] changes)
    {
        if (changes.Length > 18000) throw new InvalidDataException("Too many material or visibility edits.");
        var rows = Read(source, embedded, frames, rate);
        var result = source.ToArray();
        var changed = new Dictionary<(int, int), float>();
        foreach (var edit in changes)
        {
            if (edit is null || !float.IsFinite(edit.Value) || Math.Abs(edit.Value) > 1000000
                || (uint)edit.Row >= rows.Length || (uint)edit.Index >= rows[edit.Row].Keys.Length
                || !changed.TryAdd((edit.Row, edit.Index), edit.Value)) throw new InvalidDataException("Invalid animation key.");
            var key = rows[edit.Row].Keys[edit.Index];
            var mask = key.ValueMask;
            if (mask == 0) BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(key.ValueOffset), edit.Value);
            else
            {
                if (edit.Value is not (0 or 1)) throw new InvalidDataException("Invalid visibility value.");
                ref var field = ref result[key.ValueOffset];
                field = (byte)((field & ~mask) | (edit.Value == 0 ? 0 : mask == 255 ? 1 : mask));
            }
        }
        var after = Read(result, embedded, frames, rate);
        if (rows.Length != after.Length) throw new InvalidDataException("Animation structure changed.");
        for (var i = 0; i < rows.Length; i++)
        {
            var a = rows[i];
            var b = after[i];
            if (a.Name != b.Name || a.Parameter != b.Parameter || a.Axis != b.Axis || a.Keys.Length != b.Keys.Length ||
                a.Keys.Where((k, n) => k.Frame != b.Keys[n].Frame ||
                    changed.GetValueOrDefault((i, n), k.Value[0]) != b.Keys[n].Value[0]).Any())
                throw new InvalidDataException("Animation key did not round trip.");
        }
        return result;
    }
}
