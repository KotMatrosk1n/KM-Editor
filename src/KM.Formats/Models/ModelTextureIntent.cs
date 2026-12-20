// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KM.Formats.Models;

public sealed record ModelTextureIntent(string Game, string Model, string Texture, string SourceHash, ModelTextureColorChange[] Changes, string EncodedHash = "",
    string Kind = "texture", ModelMaterialChange[]? MaterialChanges = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Motion = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Geometry = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Structure = null)
{
    public const string Domain = "workflow.modelTextures";
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    public string Serialize() => JsonSerializer.Serialize(this);
    public static ModelTextureIntent Parse(string? text)
    {
        if (text is not { Length: > 0 and <= 26 * 1024 * 1024 }) throw new InvalidDataException("Model edit is invalid.");
        var intent = JsonSerializer.Deserialize<ModelTextureIntent>(text) ?? throw new InvalidDataException("Texture edit is missing.");
        intent.Validate(); return intent;
    }
    public void Validate()
    {
        if (Game is not ("Sword" or "Shield" or "Scarlet" or "Violet" or "ZA" or "PLA") || Model is not { Length: > 0 and <= 1024 }
            || Texture is not { Length: > 0 and <= 1024 } || Kind is not ("texture" or "material" or "restore" or "animation" or "geometry" or "structure")
            || (Kind == "structure" && Structure is null)
            || (Structure is not null && (Kind is "texture" or "restore" || Structure.Length is 0 or > 512000))
            || (Kind == "geometry" ? Geometry is not { Length: > 0 and <= 12000000 }
                || (Game is "Sword" or "Shield" ? Path.GetExtension(Texture) != ".gfbmdl" : Path.GetExtension(Texture) is not (".trmbf" or ".trmsh")) : Geometry is not null)
            || (Kind == "animation" ? Motion is not { Length: > 0 and <= 12000000 }
                || (Game is "Sword" or "Shield" ? Path.GetExtension(Texture) != ".gfbanm" : Path.GetExtension(Texture) is not (".tranm" or ".tracm")) : Motion is not null)
            || (Kind == "texture" && !Texture.EndsWith(".bntx", StringComparison.Ordinal))
            || (Kind == "material" && Path.GetExtension(Texture) is not (".trmtr" or ".gfbmdl"))
            || TrinityPreviewReader.Resolve("catalog", Texture) != Texture || !Fingerprint(SourceHash)
            || (EncodedHash != "" && !Fingerprint(EncodedHash)) || Changes is null || Changes.Length > 32
            || Changes.Any(change => change is null || change.Name is { Length: > 80 } || change.Image is { Length: > 23000000 })
            || Changes.Count(change => change.Image is not null) > 1 || (Kind != "texture" && Changes.Length != 0)
            || MaterialChanges is { Length: > 512 } || MaterialChanges?.Any(c => c is null) == true
            || (Kind != "material" && !(Kind == "geometry" && Path.GetExtension(Texture) == ".gfbmdl") && MaterialChanges is { Length: > 0 })) throw new InvalidDataException("Model edit identity is invalid.");
    }
    private static bool Fingerprint(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
}

/// <summary>Bounded reuse of verified encodings during stage, review and apply.</summary>
public static class ModelTextureEncodingCache
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, ModelTextureEncoding> Entries = new(StringComparer.Ordinal);
    private static readonly Queue<string> Order = new();
    private static long bytes;
    public static ModelTextureEncoding Encode(byte[] source, ModelTextureIntent intent, byte[]? vanilla = null, IEnumerable<ModelTextureResource>? assets = null)
    {
        intent.Validate();
        if (ModelTextureIntent.Hash(source) != intent.SourceHash) throw new InvalidDataException("Texture source changed. Reload before editing.");
        if (intent.Structure is { } changes)
        {
            var input = intent.Kind == "structure" ? source :
                Encode(source, intent with { Structure = null, EncodedHash = "" }, vanilla, assets).Bytes;
            var output = ModelStructureDocument.Apply(input, intent.Texture, changes, assets);
            return Check(new(output, 1, 0, 0));
        }
        if (intent.Kind == "restore")
        {
            if (vanilla is null) throw new InvalidDataException("Vanilla model asset is unavailable.");
            return Check(new(vanilla, source.AsSpan().SequenceEqual(vanilla) ? 0 : 1, 0, 0));
        }
        if (intent.Kind == "geometry")
        {
            var bytes = ModelGeometryDocument.Apply(assets ?? throw new InvalidDataException("Missing model."), intent);
            if (intent.MaterialChanges is { Length: > 0 })
                bytes = new ModelMaterialDocument(bytes, true).Apply(intent.MaterialChanges);
            return Check(new(bytes, source.AsSpan().SequenceEqual(bytes) ? 0 : 1, 0, 0));
        }
        var key = ModelTextureIntent.Hash(Encoding.UTF8.GetBytes(intent.SourceHash + intent.Kind + Path.GetExtension(intent.Texture)
            + (intent.Kind == "animation" ? intent.Game + "/" + intent.Model : "")
            + JsonSerializer.Serialize(intent.Changes) + JsonSerializer.Serialize(intent.MaterialChanges) + intent.Motion));
        lock (Gate)
            if (Entries.TryGetValue(key, out var existing)) return Check(existing);
        ModelTextureEncoding result;
        if (intent.Kind == "animation")
        {
            var encoded = ModelAnimationDocument.Apply(source, intent.Motion!, Path.GetExtension(intent.Texture), assets);
            result = new(encoded, source.AsSpan().SequenceEqual(encoded) ? 0 : 1, 0, 0);
        }
        else if (intent.Kind == "material")
        {
            var packed = intent.Texture.EndsWith(".gfbmdl", StringComparison.Ordinal);
            var encoded = new ModelMaterialDocument(source, packed).Apply(intent.MaterialChanges ?? []);
            _ = new ModelMaterialDocument(encoded, packed);
            result = new(encoded, source.AsSpan().SequenceEqual(encoded) ? 0 : 1, 0, 0);
        }
        else result = new ModelTextureDocument(source).Recolor(intent.Changes);
        lock (Gate)
        {
            while (bytes + result.Bytes.Length > 64L * 1024 * 1024 && Order.TryDequeue(out var oldest))
                if (Entries.Remove(oldest, out var removed)) bytes -= removed.Bytes.Length;
            if (Entries.TryAdd(key, result)) { Order.Enqueue(key); bytes += result.Bytes.Length; }
        }
        return Check(result);
        ModelTextureEncoding Check(ModelTextureEncoding encoding)
        {
            if (intent.EncodedHash != "" && ModelTextureIntent.Hash(encoding.Bytes) != intent.EncodedHash)
                throw new InvalidDataException("Texture encoding changed. Stage the edit again.");
            return encoding with { Bytes = encoding.Bytes.ToArray() };
        }
    }
}
