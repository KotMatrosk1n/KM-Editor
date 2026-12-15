// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using KM.Formats.SwSh;

namespace KM.Formats.Models;

/// <summary>Edits existing skeletal tracks in place in the clip's reference graph.
/// Clip identity, timing, controller bindings and non-skeletal tables stay intact.</summary>
public static class ModelAnimationDocument
{
    private sealed record Motion(int Frames, int Rate, bool Loop, Channel[] Channels, ModelSignalChange[]? Signals = null);
    private sealed record Channel(string Bone, string Path, float[][] Samples);

    public static byte[] Apply(byte[] source, string motion, string extension)
    {
        var edit = JsonSerializer.Deserialize<Motion>(motion, JsonSerializerOptions.Web);
        if (edit?.Channels is not { Length: <= 2048 } || edit.Frames is < 1 or > 18000
            || (long)edit.Frames * edit.Channels.Length > 250000)
            throw new InvalidDataException("Invalid animation size.");

        if (extension == ".tracm" && edit.Channels.Length != 0 || extension == ".tranm" && edit.Signals is { Length: > 0 })
            throw new InvalidDataException("Animation channels do not match this resource.");
        if (edit.Signals is { Length: > 0 })
            source = ModelAnimationSignals.Apply(source, extension == ".gfbanm", edit.Frames, edit.Rate, edit.Signals);
        if (extension == ".tracm") return source;

        var channels = new Dictionary<(string Name, int Field), float[][]>();
        foreach (var channel in edit.Channels)
        {
            if (channel?.Bone is not { Length: > 0 and <= 1024 } || channel.Samples?.Length != edit.Frames)
                throw new InvalidDataException("Animation samples must cover the original clip.");
            var field = channel.Path switch { "scale" => 1, "rotation" => 3, "translation" => 5, _ => 0 };
            if (field == 0 || channel.Bone.Equals("origin", StringComparison.OrdinalIgnoreCase)
                || channel.Bone.Equals("root", StringComparison.OrdinalIgnoreCase) || !channels.TryAdd((channel.Bone, field), channel.Samples)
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

        if (channels.Count == 0)
        {
            var info = data.Table(data.Root, 0);
            if (data.Value(info, 1) != edit.Frames || data.Value(info, 2) != edit.Rate
                || (data.Value(info, 0) != 0) != edit.Loop) throw new InvalidDataException("Animation timing changed.");
            return source;
        }
        _ = Read(data);
        var output = new ModelTableBuilder(source);
        var skeletal = data.Table(data.Root, 1);
        var (start, count) = data.Vector(skeletal, 0, 4, 4096);
        for (var index = 0; index < count; index++)
        {
            var slot = start + index * 4;
            var entry = data.Offset(slot);
            if (data.Text(entry, 0) is not string name) continue;
            int[] fields = [1, 3, 5];
            if (!fields.Any(field => channels.ContainsKey((name, field)))) continue;
            // Never replace a record containing unknown extension fields.
            if (data.U16(entry - data.I32(entry)) > 18) throw new InvalidDataException("Unsupported animation track extension.");
            int Kind(int field) => data.Field(entry, field) is var at && at != 0 ? data.U8(at) : 0;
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
        var reopened = Read(new(result));
        foreach (var track in reopened.Tracks)
        {
            Verify(1, track.Scale);
            Verify(3, track.Rotation);
            Verify(5, track.Translation);
            void Verify(int field, PreviewKey[] keys)
            {
                if (!channels.TryGetValue((bones[track.Bone].Name, field), out var samples)) return;
                if (keys.Length != samples.Length || keys.Where((key, i) => key.Frame != i || key.Value
                    .Where((value, j) => Math.Abs(value - samples[i][j]) > (field == 3 ? .0002f : 0)).Any()).Any())
                    throw new InvalidDataException("Animation samples changed during encoding.");
            }
        }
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
