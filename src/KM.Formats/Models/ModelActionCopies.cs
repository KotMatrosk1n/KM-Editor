// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;

namespace KM.Formats.Models;

public static partial class ModelStructureDocument
{
    private sealed record ClipSource(int Field, string Extension, ModelTextureResource Asset);
    private sealed record Clip(string Hash, ClipSource[] Parts);

    private static Clip? ReadClip(ModelBuffer data, int entry, bool packed, string path,
        Dictionary<string, ModelTextureResource> assets)
    {
        var references = packed ? entry : data.Table(entry, 3);
        if (references == 0 || !packed && data.U16(references - data.I32(references)) > 12) return null;
        string[] extensions = packed ? [".gfbanm"] : [".tranm", ".tracm", ".traef", ".trcrv"];
        var files = new List<ClipSource>();
        for (var field = 0; field < extensions.Length; field++)
        {
            var child = packed ? entry : data.Table(references, field);
            if (child == 0) continue;
            if (data.Text(child, packed ? 1 : 0) is not { } file ||
                Path.GetExtension(file) != extensions[field] ||
                !assets.TryGetValue(TrinityPreviewReader.Resolve(path, file), out var asset)) return null;
            files.Add(new(field, extensions[field], asset));
        }
        if (!files.Any(f => f.Field == 0)) return null;
        var manifest = files.Select(f => new { f.Asset.Id, Hash = ModelTextureIntent.Hash(f.Asset.Bytes) });
        return new(ModelTextureIntent.Hash(JsonSerializer.SerializeToUtf8Bytes(manifest)), files.ToArray());
    }

    private static string ClipName(string path, Operation op, ClipSource part) =>
        Path.GetFileNameWithoutExtension(path) + "_km_" + op.Name + part.Extension;

    // Fork the files as they were when the user picked the action. Pending changes
    // to the original clip stay with that clip, even when applied in the same batch.
    public static Dictionary<string, byte[]> Copies(ModelTextureIntent intent, IEnumerable<ModelTextureResource> assets)
    {
        if (intent.Structure is null || Path.GetExtension(intent.Texture) is not (".tracr" or ".gfbanmcfg")) return [];
        var ops = JsonSerializer.Deserialize<Operation[]>(intent.Structure, JsonSerializerOptions.Web) ?? throw Invalid();
        if (!ops.Any(op => op.ClipHash != null)) return [];
        var source = assets.ToDictionary(a => a.Id, StringComparer.Ordinal);
        var data = new ModelBuffer(source[intent.Texture].Bytes);
        var packed = intent.Texture.EndsWith(".gfbanmcfg", StringComparison.Ordinal);
        return Copies(ops, intent.Texture, data, packed, source);
    }

    private static Dictionary<string, byte[]> Copies(Operation[] ops, string path, ModelBuffer data,
        bool packed, Dictionary<string, ModelTextureResource> source)
    {
        var entries = Entries(data, packed);
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var op in ops.Where(op => op.ClipHash != null))
        {
            if (op.Kind != "action" || (uint)op.Index >= entries.Length) throw Invalid();
            _ = Name(op.Name, []);
            var clip = ReadClip(data, entries[op.Index], packed, path, source);
            if (clip is null || clip.Hash != op.ClipHash)
                throw new InvalidDataException("The source animation changed. Reload the model before making a copy.");
            foreach (var part in clip.Parts)
            {
                var id = TrinityPreviewReader.Resolve(path, ClipName(path, op, part));
                if (source.ContainsKey(id) || !files.TryAdd(id, part.Asset.Bytes)) throw Invalid();
            }
        }
        return files;
    }
}
