// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using KM.Formats.SwSh;

namespace KM.Formats.Models;

/// <summary>Edits existing skeletal tracks in place in the clip's reference graph.
/// Clip identity, controller bindings and non-skeletal tables stay intact.</summary>
public static class ModelAnimationDocument
{
    private sealed record Motion(int Frames, int Rate, bool Loop, Channel[] Channels, ModelSignalChange[]? Signals = null, bool Root = false, bool Retime = false, int OriginalRate = 0, string[]? AddTracks = null, string? LinkedAsset = null);
    private sealed record Channel(string Bone, string Path, float[][] Samples);

    // Review and apply must agree even if one of the pending timing edits was removed.
    public static void ValidateTiming(IEnumerable<ModelTextureResource> assets, ModelTextureIntent intent,
        IEnumerable<ModelTextureIntent> pending)
    {
        if (intent.Kind != "animation" || intent.Motion is null) return;
        var edit = JsonSerializer.Deserialize<Motion>(intent.Motion, JsonSerializerOptions.Web);
        if (edit is not { Retime: true, LinkedAsset: { } linked } || edit.OriginalRate == edit.Rate) return;
        var material = Path.GetExtension(intent.Texture) == ".tracm" ? intent.Texture : linked;
        var resource = assets.SingleOrDefault(item => item.Id == material);
        if (resource is null || Path.GetExtension(material) != ".tracm")
            throw new InvalidDataException("The linked animation is missing.");
        // A missing or zero rate inherits timing and needs no separate file edit.
        var data = new ModelBuffer(resource.Bytes);
        var at = data.Field(data.Table(data.Root, 0), 2);
        if (at == 0 || data.U32(at) == 0) return;
        var other = pending.SingleOrDefault(item => item.Model == intent.Model && item.Texture == linked && item.Kind == "animation");
        var timing = other?.Motion is { } json ? JsonSerializer.Deserialize<Motion>(json, JsonSerializerOptions.Web) : null;
        if (timing is not { Retime: true } || timing.LinkedAsset != intent.Texture ||
            timing.Rate != edit.Rate || timing.OriginalRate != edit.OriginalRate)
            throw new InvalidDataException("Keep the linked animation timing edits together.");
    }

    public static byte[] Apply(byte[] source, string motion, string extension, IEnumerable<ModelTextureResource>? assets = null)
    {
        var edit = JsonSerializer.Deserialize<Motion>(motion, JsonSerializerOptions.Web);
        if (edit?.Channels is not { Length: <= 2048 } || edit.Frames is < 1 or > 18000
            || (long)edit.Frames * edit.Channels.Length > 250000)
            throw new InvalidDataException("Invalid animation size.");

        if (extension == ".tracm" && edit.Channels.Length != 0 || extension == ".tranm" && edit.Signals is { Length: > 0 })
            throw new InvalidDataException("Animation channels do not match this resource.");
        if (edit.Signals is { Length: > 0 })
            source = ModelAnimationSignals.Apply(source, extension == ".gfbanm", edit.Frames,
                edit.Retime ? edit.OriginalRate : edit.Rate, edit.Signals);
        if (extension == ".tracm")
        {
            if (!edit.Retime || edit.Rate == edit.OriginalRate) return source;
            // Material tracks can use their own clock. Preserve its ratio to the skeleton.
            var original = new ModelBuffer(source);
            var config = original.Table(original.Root, 0);
            var at = original.Field(config, 2);
            if (at == 0 || original.U32(at) == 0) return source;
            if (edit.Rate is < 1 or > 240 || edit.OriginalRate is < 1 or > 240) throw new InvalidDataException("Invalid material timing.");
            var scaled = original.U32(at) * (long)edit.Rate;
            if (scaled % edit.OriginalRate != 0 || scaled / edit.OriginalRate is < 1 or > 240)
                throw new InvalidDataException("Material timing cannot be represented at this frame rate.");
            var resultBytes = source.ToArray();
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(resultBytes.AsSpan(at), (int)(scaled / edit.OriginalRate));
            return resultBytes;
        }

        var channels = new Dictionary<(string Name, int Field), float[][]>();
        foreach (var channel in edit.Channels)
        {
            if (channel?.Bone is not { Length: > 0 and <= 1024 } || channel.Samples?.Length != edit.Frames)
                throw new InvalidDataException("Animation samples must cover the original clip.");
            var field = channel.Path switch { "scale" => 1, "rotation" => 3, "translation" => 5, _ => 0 };
            if (field == 0 || !edit.Root && (channel.Bone.Equals("origin", StringComparison.OrdinalIgnoreCase)
                || channel.Bone.Equals("root", StringComparison.OrdinalIgnoreCase)) || !channels.TryAdd((channel.Bone, field), channel.Samples)
                || channel.Samples.Any(v => v is null || v.Length != (field == 3 ? 4 : 3)
                    || v.Any(f => !float.IsFinite(f) || Math.Abs(f) > 1000000)
                    || (field == 3 && Math.Abs(v.Sum(f => f * f) - 1) > .0001f)))
                throw new InvalidDataException("Invalid animation channel.");
        }
        var bones = channels.Keys.Select(k => k.Name).Distinct(StringComparer.Ordinal)
            .Select(name => new PreviewBone(name, -1, -1, false, [], [], [], [])).ToArray();
        var data = new ModelBuffer(source);
        PreviewClip Read(ModelBuffer buffer)
        {
            var clip = PreviewRigReader.Animation(buffer, "verify", bones);
            if (clip.Frames != edit.Frames || clip.Rate != edit.Rate || clip.Loop != edit.Loop || clip.Tracks.Length != bones.Length)
                throw new InvalidDataException("Animation timing or bone names do not match the original clip.");
            return clip;
        }

        var output = new ModelTableBuilder(source);
        if (edit.Retime)
        {
            var info = data.Table(data.Root, 0);
            if (edit.Rate is < 1 or > 240 || data.U16(info - data.I32(info)) > 10
                || edit.OriginalRate != data.Value(info, 2))
                throw new InvalidDataException("This clip has unsupported timing data.");
            if (edit.Frames != data.Value(info, 1))
            {
                if (edit.Signals is { Length: > 0 }) throw new InvalidDataException("Linked tracks require the original frame range.");
                // An untouched dense or sparse track would still refer to the old frame range.
                foreach (var entry in data.Tables(data.Table(data.Root, 1), 0, 4096))
                    foreach (var field in new[] { 1, 3, 5 })
                        if (data.Field(entry, field) is var at && at != 0 && data.U8(at) > 1
                            && !channels.ContainsKey((data.Text(entry, 0) ?? "", field)))
                            throw new InvalidDataException("Retime every moving track together.");
            }
            var replacement = output.Table(3);
            output.Reference(data.Root, 0, replacement);
            output.Int32(output.Field(replacement, 0), edit.Loop ? 1 : 0);
            output.Int32(output.Field(replacement, 1), edit.Frames);
            output.Int32(output.Field(replacement, 2), edit.Rate);
        }
        else if (channels.Count == 0)
        {
            var info = data.Table(data.Root, 0);
            if (data.Value(info, 1) != edit.Frames || data.Value(info, 2) != edit.Rate
                || (data.Value(info, 0) != 0) != edit.Loop) throw new InvalidDataException("Animation timing changed.");
            return source;
        }
        var added = edit.AddTracks ?? [];
        if (added.Length > 0)
        {
            if (assets == null || added.Length > 512 || added.Distinct(StringComparer.Ordinal).Count() != added.Length)
                throw new InvalidDataException("Invalid animation targets.");
            var rig = ModelGeometryDocument.AnimationTargets(assets);
            foreach (var name in added)
                if (rig.Count(b => b.Name == name) != 1 || !bones.Any(b => b.Name == name))
                    throw new InvalidDataException("Each new animation track needs a unique bone on this model.");
        }
        if (!edit.Retime)
        {
            var info = data.Table(data.Root, 0);
            var existing = bones.Where(b => !added.Contains(b.Name, StringComparer.Ordinal)).ToArray();
            if (data.Value(info, 1) != edit.Frames || data.Value(info, 2) != edit.Rate
                || (data.Value(info, 0) != 0) != edit.Loop
                || existing.Length > 0 && PreviewRigReader.Animation(data, "verify", existing).Tracks.Length != existing.Length)
                throw new InvalidDataException("Animation timing or bone names do not match the original clip.");
        }
        var skeletal = data.Table(data.Root, 1);
        var (start, count) = data.Vector(skeletal, 0, 4, 4096);
        // FlatBuffer offsets point forward. Rebuild the vector only for new tracks,
        // keeping the original slot order and the encoded samples of untouched curves.
        if (count + added.Length > 4096) throw new InvalidDataException("Too many animation tracks.");
        var slots = added.Length == 0 ? null : output.Vector(skeletal, 0, count + added.Length);
        for (var index = 0; index < count + added.Length; index++)
        {
            var slot = slots == null ? start + index * 4 : slots[index];
            var entry = index < count ? data.Offset(start + index * 4) : 0;
            var name = entry == 0 ? added[index - count] : data.Text(entry, 0);
            if (slots != null && (name == null || entry != 0 && added.Contains(name, StringComparer.Ordinal)))
                throw new InvalidDataException("Animation track name is missing or duplicated.");
            int[] fields = [1, 3, 5];
            if (name == null || slots == null && !fields.Any(field => channels.ContainsKey((name, field)))) continue;
            if (entry != 0 && data.U16(entry - data.I32(entry)) > 18) throw new InvalidDataException("Unsupported animation track extension.");
            int Kind(int field) => entry != 0 && data.Field(entry, field) is var at && at != 0 ? data.U8(at) : 0;
            if (fields.Any(field => Kind(field) > 4)) throw new InvalidDataException("Unsupported curve type.");
            var absent = fields.Where(field => !channels.ContainsKey((name, field)) && Kind(field) == 0)
                .SelectMany(field => new[] { field, field + 1 }).ToHashSet();
            var track = output.Table(7, absent: absent);
            output.Pointer(slot, track);
            output.Text(track, 0, name);
            foreach (var field in fields)
            {
                if (absent.Contains(field)) continue;
                var stride = field == 3 ? 6 : 12;
                if (!channels.TryGetValue((name, field), out var samples))
                {
                    output.Int32(output.Field(track, field), Kind(field));
                    output.Reference(track, field + 1, CopyCurve(data, output, data.Table(entry, field + 1), Kind(field), stride));
                    continue;
                }
                var payload = new byte[stride * samples.Length];
                for (var i = 0; i < samples.Length; i++)
                {
                    var bytes = field == 3 ? SwShAnimationWriter.PackRotation(samples[i]) : ModelTableBuilder.Floats(samples[i]);
                    bytes.CopyTo(payload, stride * i);
                }
                output.Int32(output.Field(track, field), 2);
                var dense = output.Table(1);
                output.Reference(track, field + 1, dense);
                output.Blob(dense, 0, payload, samples.Length);
            }
        }
        var result = output.Finish(data.Root);
        if (channels.Count == 0)
        {
            var verified = new ModelBuffer(result);
            var info = verified.Table(verified.Root, 0);
            if (verified.Value(info, 1) != edit.Frames || verified.Value(info, 2) != edit.Rate
                || (verified.Value(info, 0) != 0) != edit.Loop) throw new InvalidDataException("Timing verification failed.");
            return result;
        }
        var reopened = Read(new(result));
        var verifiedChannels = new HashSet<(string, int)>();
        foreach (var track in reopened.Tracks)
        {
            Verify(1, track.Scale);
            Verify(3, track.Rotation);
            Verify(5, track.Translation);
            void Verify(int field, PreviewKey[] keys)
            {
                if (!channels.TryGetValue((bones[track.Bone].Name, field), out var samples)) return;
                if (!verifiedChannels.Add((bones[track.Bone].Name, field)) || keys.Length != samples.Length
                    || keys.Where((key, i) => key.Frame != i || key.Value.Length != samples[i].Length || key.Value
                    .Where((value, j) => Math.Abs(value - samples[i][j]) > (field == 3 ? .0002f : 0)).Any()).Any())
                    throw new InvalidDataException("Animation samples changed during encoding.");
            }
        }
        if (verifiedChannels.Count != channels.Count) throw new InvalidDataException("Animation channel missing after encoding.");
        return result;
    }

    // Copy sibling curves without resampling, including the original key widths and packed quaternion bytes.
    private static int CopyCurve(ModelBuffer data, ModelTableBuilder output, int source, int kind, int stride)
    {
        var fields = kind >= 3 ? 2 : 1;
        if (data.U16(source - data.I32(source)) > 4 + 2 * fields)
            throw new InvalidDataException("Unsupported animation curve extension.");
        if (kind == 1) return output.Table(1, new Dictionary<int, byte[]> { [0] = data.Slice(data.Field(source, 0), stride).ToArray() },
            new Dictionary<int, int> { [0] = stride });
        var table = output.Table(fields);
        for (var field = 0; field < fields; field++)
        {
            var width = field == fields - 1 ? stride : kind == 3 ? 2 : 1;
            var (at, count) = data.Vector(source, field, width, 18000);
            output.Blob(table, field, data.Slice(at, width * count), count);
        }
        return table;
    }
}
