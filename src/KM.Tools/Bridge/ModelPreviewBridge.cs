// SPDX-License-Identifier: GPL-3.0-only
using System.IO.Compression;
using System.Text.Json;
using KM.Api.Models;
using KM.Core.Projects;
using KM.Formats.Models;
using KM.PLA.Models;
using KM.SV.Models;
using KM.SwSh.Models;
using KM.ZA.Models;
namespace KM.Tools.Bridge;

internal static class ModelPreviewBridge
{
    internal static object Properties(ModelTexturesRequest request)
    {
        var project = Open(request.Paths);
        if (request.Animation is not null) return Animation(project, request);
        var assets = Assets(project, request.Id);
        if (request.Geometry) return Geometry(project, request, assets);
        return new {
            Assets = assets.Select(a => new { a.Id, Size = a.Bytes.Length, SourceHash = ModelTextureIntent.Hash(a.Bytes), a.Archive }),
            VanillaAssets = RestorationAssets(project, request.Id).Select(a => new { a.Id, Size = a.Bytes.Length, SourceHash = ModelTextureIntent.Hash(a.Bytes), a.Archive }),
            Structures = ModelStructureDocument.Describe(assets).ToArray(),
            Materials = assets.Where(a => Path.GetExtension(a.Id) is ".trmtr" or ".gfbmdl")
                .Select(a => new { a.Id, SourceHash = ModelTextureIntent.Hash(a.Bytes), Fields = new ModelMaterialDocument(a.Bytes, a.Id.EndsWith(".gfbmdl", StringComparison.Ordinal)).Fields })
        };
    }

    private const string PackageName = "km-model.json";
    private sealed record Package(int Version, string Model, string Game, ModelAssetChangeDto[] Assets, ModelTextureChangeDto[] Textures);
    private static void ValidatePackage(ModelTextureResource[] assets, IReadOnlyCollection<ModelTextureIntent> edits)
    {
        foreach (var edit in edits)
        {
            ModelGeometryDocument.ValidatePair(assets, edit, edits);
            ModelAnimationDocument.ValidateTiming(assets, edit, edits);
        }
    }

    private static object Geometry(OpenedProject project, ModelTexturesRequest request, ModelTextureResource[] assets)
    {
        if (request.Texture is null) return ModelGeometryDocument.Read(assets);
        const int limit = 64 * 1024 * 1024;
        var target = assets.SingleOrDefault(r => r.Id == request.Texture && Path.GetExtension(r.Id) is ".trmbf" or ".gfbmdl" or ".trskl")
            ?? throw new InvalidDataException("Select a mesh from this model.");
        if (request.Import is { } upload)
        {
            if (upload.Length > (limit + 2) / 3 * 4) throw new InvalidDataException("Model file is too large.");
            var bytes = Convert.FromBase64String(upload);
            if (request.Bundle)
            {
                using var zip = new ZipArchive(new MemoryStream(bytes, false), ZipArchiveMode.Read);
                if (zip.Entries.Count > assets.Length + 1 || zip.Entries.Sum(e => e.Length) > limit)
                    throw new InvalidDataException("Model package is too large.");
                byte[] Read(ZipArchiveEntry entry)
                {
                    var member = new byte[checked((int)entry.Length)];
                    using var stream = entry.Open();
                    stream.ReadExactly(member);
                    if (stream.ReadByte() >= 0) throw new InvalidDataException("Invalid package entry.");
                    return member;
                }
                var members = zip.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);
                if (members.TryGetValue(PackageName, out var manifest))
                {
                    var package = JsonSerializer.Deserialize<Package>(Read(manifest), JsonSerializerOptions.Web);
                    if (package is not { Version: 1, Assets.Length: <= 2048, Textures.Length: <= 2048 }
                        || package.Model != request.Id || package.Game != project.Paths.SelectedGame.ToString()
                        || members.Count != assets.Length + 1 || assets.Any(a => !members.ContainsKey(a.Id)))
                        throw new InvalidDataException("The package does not match this model.");
                    var changes = package.Assets.Select(c => AssetIntent(project, request.Id, c))
                        .Concat(package.Textures.Select(c => Intent(project, request.Id, c))).ToDictionary(c => c.Texture);
                    if (changes.Values.Any(c => c.Kind == "restore" || !assets.Any(a => a.Id == c.Texture)))
                        throw new InvalidDataException("Unknown model resource.");
                    ValidatePackage(assets, changes.Values);
                    // Replay edits against the active source. Never stage raw files supplied by an archive.
                    var decoded = assets.Select(a =>
                    {
                        var expected = changes.TryGetValue(a.Id, out var change)
                            ? ModelTextureEncodingCache.Encode(a.Bytes, change, assets: assets).Bytes : a.Bytes;
                        if (!expected.AsSpan().SequenceEqual(Read(members[a.Id]))) throw new InvalidDataException("Model package contents changed.");
                        return a with { Bytes = expected };
                    }).ToArray();
                    return new { Mesh = ModelGeometryDocument.Read(decoded), Package = package };
                }
                if (!members.TryGetValue(target.Id, out var member)) throw new InvalidDataException("The package has no matching mesh.");
                bytes = Read(member);
            }
            if (bytes.Length > limit) throw new InvalidDataException("Mesh too large.");
            return ModelGeometryDocument.Read(assets.Select(a => a == target ? a with { Bytes = bytes } : a).ToArray());
        }
        var edits = (request.AssetChanges ?? []).Select(c => AssetIntent(project, request.Id, c))
            .Concat((request.TextureChanges ?? []).Select(c => Intent(project, request.Id, c)))
            .Where(c => request.Bundle || c.Texture == target.Id).ToDictionary(c => c.Texture, StringComparer.Ordinal);
        if (edits.Values.Any(e => e.Kind == "restore" || !assets.Any(a => a.Id == e.Texture)))
            throw new InvalidDataException("Check the selected model assets.");
        byte[] Encode(ModelTextureResource a) => edits.TryGetValue(a.Id, out var edit)
            ? ModelTextureEncodingCache.Encode(a.Bytes, edit, assets: assets).Bytes : a.Bytes;
        if (!request.Bundle) return new { Bytes = Convert.ToBase64String(Encode(target)) };
        ValidatePackage(assets, edits.Values);
        if (assets.Sum(a => (long)a.Bytes.Length) > limit) throw new InvalidDataException("Model package is too large.");
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            var manifest = JsonSerializer.SerializeToUtf8Bytes(new Package(1, request.Id, project.Paths.SelectedGame.ToString()!,
                request.AssetChanges ?? [], request.TextureChanges ?? []), JsonSerializerOptions.Web);
            using (var entry = zip.CreateEntry(PackageName, CompressionLevel.Fastest).Open()) entry.Write(manifest);
            long total = manifest.Length;
            foreach (var asset in assets)
            {
                if (asset.Id.Contains(':') || asset.Id.Contains((char)92) || asset.Id.Split('/').Any(p => p is "" or "." or ".."))
                    throw new InvalidDataException("Invalid model asset name.");
                var encoded = Encode(asset);
                if ((total += encoded.Length) > limit) throw new InvalidDataException("Model package is too large.");
                using var writer = zip.CreateEntry(asset.Id, CompressionLevel.Fastest).Open();
                writer.Write(encoded);
            }
        }
        if (output.Length > limit) throw new InvalidDataException("Model package is too large.");
        return new { Bytes = Convert.ToBase64String(output.ToArray()) };
    }

    internal static object StageAsset(ModelAssetStageRequest request)
    {
        var project = Open(request.Paths);
        var session = request.Session is null ? null : EditSessionBridgeMapper.ToCore(request.Session);
        ModelTextureIntent? intent = request.RestoreVanilla ? null : AssetIntent(project, request.Id,
            request.Change ?? throw new InvalidDataException("Model change is missing."));
        var updated = project.Paths.SelectedGame switch {
            ProjectGame.Sword or ProjectGame.Shield => request.RestoreVanilla
                ? new SwShModelTextureEditSessionService().RestoreVanilla(project.Paths, session, request.Id)
                : new SwShModelTextureEditSessionService().Stage(project.Paths, session, intent!),
            ProjectGame.ZA => request.RestoreVanilla
                ? new ZaModelTextureEditSessionService().RestoreVanilla(project.Paths, session, request.Id)
                : new ZaModelTextureEditSessionService().Stage(project.Paths, session, intent!),
            ProjectGame.PLA => request.RestoreVanilla
                ? new PlaModelEditSessionService().RestoreVanilla(project.Paths, session, request.Id)
                : new PlaModelEditSessionService().Stage(project.Paths, session, intent!),
            _ => request.RestoreVanilla ? new SvModelTextureEditSessionService().RestoreVanilla(project.Paths, session, request.Id)
                : new SvModelTextureEditSessionService().Stage(project.Paths, session, intent!)
        };
        return new { Session = EditSessionBridgeMapper.ToDto(updated) };
    }

    private static ModelTextureResource[] Assets(OpenedProject project, string id, bool vanilla = false) => project.Paths.SelectedGame switch {
        ProjectGame.Sword or ProjectGame.Shield => new SwShModelPreviewService().Assets(project, id, vanilla),
        ProjectGame.ZA => new ZaModelPreviewService().Assets(project, id, vanilla),
        ProjectGame.PLA => new PlaModelPreviewService().Assets(project, id, vanilla),
        _ => new SvModelPreviewService().Assets(project, id, vanilla)
    };
    private static ModelTextureResource[] RestorationAssets(OpenedProject project, string id) => project.Paths.SelectedGame switch {
        ProjectGame.Sword or ProjectGame.Shield => new SwShModelPreviewService().RestorationAssets(project, id),
        ProjectGame.ZA => new ZaModelPreviewService().RestorationAssets(project, id),
        ProjectGame.PLA => new PlaModelPreviewService().RestorationAssets(project, id),
        _ => new SvModelPreviewService().RestorationAssets(project, id)
    };
    private static object Animation(OpenedProject project, ModelTexturesRequest request)
    {
        var scene = project.Paths.SelectedGame switch
        {
            ProjectGame.Sword or ProjectGame.Shield => new SwShModelPreviewService().Prepare(project, request.Id, request.Animation),
            ProjectGame.ZA => new ZaModelPreviewService().Prepare(project, request.Id, request.Animation),
            ProjectGame.PLA => new PlaModelPreviewService().Prepare(project, request.Id, request.Animation),
            _ => new SvModelPreviewService().Prepare(project, request.Id, request.Animation)
        };
        var rig = scene.Rig;
        var clip = rig?.Clip;
        var reference = rig?.Clips.SingleOrDefault(c => c.Id == request.Animation);
        if (rig is null || clip is null || clip.Id != request.Animation || reference?.Skeleton is null)
            throw new InvalidDataException("Select a skeletal animation.");
        var resources = Assets(project, request.Id);
        var asset = resources.Single(a => a.Id == reference.Skeleton);
        var hash = ModelTextureIntent.Hash(asset.Bytes);
        var embedded = asset.Id.EndsWith(".gfbanm", StringComparison.Ordinal);
        var companion = embedded ? asset : resources.SingleOrDefault(a => a.Id == reference.Material
            && a.Id.EndsWith(".tracm", StringComparison.Ordinal));
        if (request.Export is { } change)
        {
            var target = change.Asset == asset.Id ? asset : companion;
            if (target is null || change.Asset != target.Id || change.SourceHash != ModelTextureIntent.Hash(target.Bytes)
                || change.Restore || change.Changes is not { Length: 0 })
                throw new InvalidDataException("Animation source changed.");
            var bytes = change.Motion is null ? target.Bytes :
                ModelTextureEncodingCache.Encode(target.Bytes, AssetIntent(project, request.Id, change), assets: resources).Bytes;
            return new { Bytes = Convert.ToBase64String(bytes) };
        }
        if (request.Import is { } upload)
        {
            if (upload.Length > 12000000) throw new InvalidDataException("Animation file is too large.");
            var bytes = Convert.FromBase64String(upload);
            if (request.ImportSignals && companion is not null)
                companion = companion with { Bytes = bytes };
            if (!request.ImportSignals || embedded)
            {
                clip = PreviewRigReader.Animation(new ModelBuffer(bytes), "import", rig.Bones);
                if (clip.Tracks.Length == 0) throw new InvalidDataException("No matching animation tracks.");
                if (request.ImportSignals) clip = SwShPreviewAnimation.Read(new ModelBuffer(bytes), clip, []);
            }
            else clip = clip with { Tracks = [] };
        }
        object? signals = null;
        if ((request.Import is null || request.ImportSignals) && companion is not null && (clip.Materials.Length > 0 || clip.Visibility.Length > 0))
        {
            var uses = rig.Clips.Where(c => (embedded ? c.Skeleton : c.Material) == companion.Id).Select(c => c.Id);
            signals = ModelAnimationSignals.Describe(companion, embedded, clip, uses);
        }
        else if (request.Import is null && !embedded && companion is not null)
        {
            signals = new { companion.Id, SourceHash = ModelTextureIntent.Hash(companion.Bytes),
                Bindings = rig.Clips.Where(c => c.Material == companion.Id).Select(c => c.Id), Rows = Array.Empty<object>() };
        }
        return new { asset.Id, SourceHash = hash, rig.Bones, Clip = clip, Signals = signals,
            Bindings = rig.Clips.Where(c => c.Skeleton == asset.Id).Select(c => c.Id), reference.Material };
    }

    private static ModelTextureIntent AssetIntent(OpenedProject project, string id, ModelAssetChangeDto change)
    {
        if (change.Changes is null || change.Changes.Length > 512 || change.Changes.Any(c => c is null)) throw new InvalidDataException("Model properties are invalid.");
        var intent = new ModelTextureIntent(project.Paths.SelectedGame.ToString()!, id, change.Asset, change.SourceHash, [],
            Kind: change.Restore ? "restore" : change.Geometry is not null ? "geometry" : change.Motion is not null ? "animation" :
                change.Structure is not null && change.Changes.Length == 0 ? "structure" : "material",
            Structure: change.Structure, Motion: change.Motion, Geometry: change.Geometry, MaterialChanges: change.Changes.Select(c => new ModelMaterialChange(c.Key, c.Values, c.Text)).ToArray());
        intent.Validate(); return intent;
    }

    private static ModelTextureColorChange Layer(ModelTextureColorDto value) =>
        new(value.From, value.To, value.Tolerance, value.Opacity, value.Enabled, value.Name, value.Seed, value.Image);

    private sealed record TextureSample(int ThumbnailWidth, int ThumbnailHeight, string Pixels, string[] Colors);

    private static TextureSample SampleTexture(byte[] pixels, int sourceWidth, int sourceHeight)
    {
        var width = Math.Min(256, sourceWidth); var height = Math.Max(1, sourceHeight * width / sourceWidth);
        if (height > 256) { width = Math.Max(1, width * 256 / height); height = 256; }
        var thumbnail = new byte[width * height * 4];
        var colors = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
        {
            var source = ((y * sourceHeight / height) * sourceWidth + x * sourceWidth / width) * 4;
            pixels.AsSpan(source, 4).CopyTo(thumbnail.AsSpan((y * width + x) * 4));
            if (pixels[source + 3] == 0) continue;
            var color = $"#{pixels[source]:X2}{pixels[source + 1]:X2}{pixels[source + 2]:X2}";
            colors[color] = colors.GetValueOrDefault(color) + 1;
        }
        return new(width, height, Convert.ToBase64String(thumbnail),
            colors.OrderByDescending(pair => pair.Value).Take(16).Select(pair => pair.Key).ToArray());
    }

    internal static object Textures(ModelTexturesRequest request)
    {
        var project = Open(request.Paths);
        var resources = Resources(project, request.Id);
        if (request.Texture is not null)
        {
            if (request.Texture.Length > 1024 || request.Changes is { Length: > 32 } || request.Changes?.Any(c => c is null) == true)
                throw new InvalidDataException("Texture preview changes are invalid.");
            var resource = resources.SingleOrDefault(r => r.Id == request.Texture) ?? throw new InvalidDataException("Texture is not part of the model.");
            var hash = ModelTextureIntent.Hash(resource.Bytes);
            if (hash != request.SourceHash) throw new InvalidDataException("Texture source changed. Reload the model.");
            var texture = PreviewTexture.Read(resource.Bytes);
            byte[] pixels;
            try
            {
                var document = new ModelTextureDocument(resource.Bytes);
                pixels = document.Preview((request.Changes ?? []).Select(c => Layer(c)).ToArray());
            }
            catch (InvalidDataException) when (request.Changes is null or { Length: 0 })
            {
                pixels = texture.Format is 0x0b01 or 0x0b06 ? texture.Blocks.ToArray() : ModelTextureDocument.PixelBytes(new BCnEncoder.Decoder.BcDecoder().DecodeRaw(texture.Blocks, texture.Width, texture.Height,
                    texture.Format switch { 0x1d01 => BCnEncoder.Shared.CompressionFormat.Bc4, 0x1e01 => BCnEncoder.Shared.CompressionFormat.Bc5,
                        0x1a01 or 0x1a06 => BCnEncoder.Shared.CompressionFormat.Bc1WithAlpha,
                        0x1b01 or 0x1b06 => BCnEncoder.Shared.CompressionFormat.Bc2,
                        0x1c01 or 0x1c06 => BCnEncoder.Shared.CompressionFormat.Bc3,
                        0x2001 or 0x2006 => BCnEncoder.Shared.CompressionFormat.Bc7,
                        _ => throw new InvalidDataException("Texture layout is unsupported.") }));
            }
            if (request.ThumbnailOnly) return SampleTexture(pixels, texture.Width, texture.Height);
            return new { texture.Width, texture.Height, SourceHash = hash, Pixels = Convert.ToBase64String(pixels) };
        }
        return resources.Select(resource => ModelDerivedCache<object>.Get(resource.Bytes,
            resource.Id + System.Text.Json.JsonSerializer.Serialize(resource.Materials), () =>
        {
            ModelTextureDocument? document = null;
            try { document = new ModelTextureDocument(resource.Bytes); } catch (InvalidDataException) { }
            var preview = PreviewTexture.Read(resource.Bytes);
            var pixels = document?.Pixels() ?? (preview.Format is 0x0b01 or 0x0b06 ? preview.Blocks.ToArray()
                : ModelTextureDocument.PixelBytes(new BCnEncoder.Decoder.BcDecoder().DecodeRaw(preview.Blocks, preview.Width, preview.Height,
                preview.Format switch { 0x1d01 => BCnEncoder.Shared.CompressionFormat.Bc4, 0x1e01 => BCnEncoder.Shared.CompressionFormat.Bc5,
                    0x1a01 or 0x1a06 => BCnEncoder.Shared.CompressionFormat.Bc1WithAlpha,
                    0x1b01 or 0x1b06 => BCnEncoder.Shared.CompressionFormat.Bc2,
                    0x1c01 or 0x1c06 => BCnEncoder.Shared.CompressionFormat.Bc3,
                    0x2001 or 0x2006 => BCnEncoder.Shared.CompressionFormat.Bc7,
                    _ => throw new InvalidDataException("Texture layout is unsupported for color editing.") })));
            var sample = SampleTexture(pixels, preview.Width, preview.Height);
            var info = checked((int)BitConverter.ToInt64(resource.Bytes, checked((int)BitConverter.ToInt64(resource.Bytes, 40))));
            return new { resource.Id, resource.Materials, SourceHash = ModelTextureIntent.Hash(resource.Bytes), preview.Width, preview.Height,
                Editable = document is not null, MipCount = BitConverter.ToUInt16(resource.Bytes, info + 22), Format = BitConverter.ToUInt32(resource.Bytes, info + 28).ToString("X4"),
                sample.ThumbnailWidth, sample.ThumbnailHeight, sample.Pixels, sample.Colors };
        }, value => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(value).LongLength)).ToArray();
    }

    internal static object StageTexture(ModelTextureStageRequest request)
    {
        var project = Open(request.Paths);
        var intent = Intent(project, request.Id, request.Change);
        var session = request.Session is null ? null : EditSessionBridgeMapper.ToCore(request.Session);
        var updated = project.Paths.SelectedGame switch
        {
            ProjectGame.Sword or ProjectGame.Shield => new SwShModelTextureEditSessionService().Stage(project.Paths, session, intent),
            ProjectGame.ZA => new ZaModelTextureEditSessionService().Stage(project.Paths, session, intent),
            ProjectGame.PLA => new PlaModelEditSessionService().Stage(project.Paths, session, intent),
            _ => new SvModelTextureEditSessionService().Stage(project.Paths, session, intent)
        };
        return new { Session = EditSessionBridgeMapper.ToDto(updated) };
    }

    private static ModelTextureResource[] Resources(OpenedProject project, string id) => project.Paths.SelectedGame switch
    {
        ProjectGame.Sword or ProjectGame.Shield => new SwShModelPreviewService().Textures(project, id),
        ProjectGame.ZA => new ZaModelPreviewService().Textures(project, id),
        ProjectGame.PLA => new PlaModelPreviewService().Textures(project, id),
        _ => new SvModelPreviewService().Textures(project, id)
    };
    private static ModelTextureIntent Intent(OpenedProject project, string id, ModelTextureChangeDto change)
    {
        if (change?.Changes is null || change.Changes.Length > 32 || change.Changes.Any(color => color is null))
            throw new InvalidDataException("Texture color edits are invalid.");
        var intent = new ModelTextureIntent(project.Paths.SelectedGame.ToString() ?? throw new InvalidDataException("Select a game."), id, change.Texture, change.SourceHash,
            change.Changes.Select(color => Layer(color)).ToArray());
        intent.Validate(); return intent;
    }

    internal static object Catalog(ModelCatalogRequest request)
    {
        var project = Open(request.Paths);
        return project.Paths.SelectedGame switch
        {
            ProjectGame.Sword or ProjectGame.Shield => new SwShModelPreviewService().Catalog(project),
            ProjectGame.ZA => new ZaModelPreviewService().Catalog(project),
            ProjectGame.PLA => new PlaModelPreviewService().Catalog(project),
            _ => new SvModelPreviewService().Catalog(project)
        };
    }

    internal static object Prepare(ModelPrepareRequest request)
    {
        if (request.TransferId is not { Length: 32 } || !request.TransferId.All(char.IsAsciiHexDigit))
            throw new InvalidDataException("Invalid model transfer identifier.");
        if (request.Resolution is not (1 or 2 or 4)) throw new InvalidDataException("Model preview resolution is invalid.");
        var project = Open(request.Paths);
        var replacements = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var restoring = false;
        if (request.AssetChanges is { Length: > 0 } assetChanges)
        {
            if (assetChanges.Length > 2048 || assetChanges.Any(c => c is null) || assetChanges.Select(c => c.Asset).Distinct().Count() != assetChanges.Length)
                throw new InvalidDataException("Model preview changes are invalid.");
            restoring = assetChanges.Any(c => c.Restore);
            if (restoring && (assetChanges.Any(c => !c.Restore) || request.TextureChanges is { Length: > 0 }))
                throw new InvalidDataException("Preview complete model restoration separately from other edits.");
            var assets = (restoring ? RestorationAssets(project, request.Id) : Assets(project, request.Id)).ToDictionary(a => a.Id, StringComparer.Ordinal);
            var vanilla = restoring ? Assets(project, request.Id, true).ToDictionary(a => a.Id, StringComparer.Ordinal) : null;
            foreach (var change in assetChanges)
            {
                var intent = AssetIntent(project, request.Id, change);
                if (!assets.TryGetValue(change.Asset, out var asset)) throw new InvalidDataException("Model asset association changed.");
                replacements.Add(asset.Id, ModelTextureEncodingCache.Encode(asset.Bytes, intent, vanilla?.GetValueOrDefault(asset.Id)?.Bytes, assets.Values).Bytes);
            }
            if (restoring)
            {
                if (vanilla!.Values.Any(asset => !assets[asset.Id].Bytes.AsSpan().SequenceEqual(asset.Bytes) && !replacements.ContainsKey(asset.Id)))
                    throw new InvalidDataException("Preview restoration must include every changed original model asset.");
                // Restore Vanilla owns the original graph. Loading that graph also
                // handles original members absent from a replacement archive.
                project = project with { Paths = project.Paths with { OutputRootPath = null } };
                replacements.Clear();
            }
        }
        byte[] Transform(string path, byte[] bytes) => replacements.GetValueOrDefault(path) ?? bytes;
        PreviewScene Prepare(string? animation) => project.Paths.SelectedGame switch
        {
            ProjectGame.Sword or ProjectGame.Shield => new SwShModelPreviewService().Prepare(project, request.Id, animation, transform: Transform),
            ProjectGame.ZA => new ZaModelPreviewService().Prepare(project, request.Id, animation, transform: Transform),
            ProjectGame.PLA => new PlaModelPreviewService().Prepare(project, request.Id, animation, transform: Transform),
            _ => new SvModelPreviewService().Prepare(project, request.Id, animation, transform: Transform)
        };
        var scene = Prepare(restoring ? "rest" : request.Animation);
        if (restoring && request.Animation != "rest")
        {
            if (request.Animation is null || scene.Rig.Clips.Any(clip => clip.Id == request.Animation)) scene = Prepare(request.Animation);
            else scene = scene with { Rig = scene.Rig with { Warnings = [.. scene.Rig.Warnings, "animationUnavailable"] } };
        }
        if (request.TextureChanges is { Length: > 0 } changes)
        {
            if (changes.Length > 32 || changes.Any(change => change is null) || changes.Select(change => change.Texture).Distinct().Count() != changes.Length)
                throw new InvalidDataException("Preview texture edits are invalid.");
            var resources = Resources(project, request.Id);
            var textures = scene.Textures.ToArray();
            foreach (var change in changes)
            {
                var intent = Intent(project, request.Id, change);
                var resource = resources.SingleOrDefault(texture => texture.Id == intent.Texture)
                    ?? throw new InvalidDataException("Preview texture is not associated with this model.");
                if (ModelTextureIntent.Hash(resource.Bytes) != intent.SourceHash) throw new InvalidDataException("Preview texture changed. Reload the model.");
                var document = new ModelTextureDocument(resource.Bytes);
                for (var i = 0; i < textures.Length; i++)
                    if (textures[i].SourcePath == resource.Id || textures[i].SourcePath == Path.GetFileName(resource.Id))
                        textures[i] = new(document.Width, document.Height, document.Srgb ? 0x0b06u : 0x0b01u, document.Preview(intent.Changes)) { SourcePath = textures[i].SourcePath };
            }
            scene = scene with { Textures = textures };
        }
        scene = scene with { Textures = scene.Textures.Select(texture => PreviewTextureResolution.Select(texture, request.Resolution)).ToArray() };
        var folder = Path.Combine(Path.GetTempPath(), "km-editor-model-preview");
        var path = Path.Combine(folder, request.TransferId + ".kmv");
        // The native host owns a delete-on-close handle. Even a cancelled worker or host
        // crash cannot leave a completed transfer accumulating on disk.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length != 0) throw new InvalidDataException("Model transfer is already populated.");
        scene.Write(stream, request.Resolution);
        if (stream.Length > 96L * 1024 * 1024) throw new InvalidDataException("Model preview exceeds the transfer budget.");
        return new { Ready = true };
    }

    private static OpenedProject Open(KM.Api.Projects.ProjectPathsDto paths)
    {
        var core = ProjectBridgeMapper.ToCore(paths);
        if (core.SelectedGame is not (ProjectGame.Sword or ProjectGame.Shield or ProjectGame.Scarlet or ProjectGame.Violet or ProjectGame.ZA or ProjectGame.PLA))
            throw new InvalidDataException("Select a supported game for the 3D Model Editor.");
        return new ProjectWorkspaceService().ValidateAndOpen(core);
    }
}
