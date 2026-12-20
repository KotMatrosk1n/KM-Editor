// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.ZA;
using KM.ZA.ScriptedBosses;
using KM.ZA.Workflows;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace KM.ZA.Moves;

internal static partial class ZaBossHitboxes
{
    internal sealed record Parameter(int Move, int Bullet, string Name, int[] Offsets, int? LinkedBullet = null)
    {
        public string Field => LinkedBullet is { } linked
            ? $"hitbox.{Bullet}+{linked}.{Name}"
            : $"hitbox.{Bullet}.{Name}";

        public ZaMoveEditableField Describe(IReadOnlyList<ZaScriptedBossProfileRecord> profiles)
        {
            if (Name == "species")
            {
                var choices = profiles.Where(profile => profile.SpeciesId != Darkrai)
                    .DistinctBy(profile => profile.SpeciesId)
                    .OrderBy(profile => profile.SpeciesId)
                    .Select(profile => new ZaMoveEditableFieldOption(profile.SpeciesId,
                        $"{profile.SpeciesId} {profile.Name}"));
                return new(Field, "Additional species", "integer", 0, 9999,
                    [new(0, "Original only"), .. choices]);
            }

            var signed = Name.StartsWith("offset", StringComparison.Ordinal);
            return new(Field, $"Bullet {Bullet} {Name}", "decimal", signed ? -1000 : 0, 1000, []);
        }
    }

    public static IEnumerable<ZaTrinityStandalonePack> TimelinePacks =>
        Layouts.Select(layout => layout.Pack).OfType<ZaTrinityStandalonePack>();

    public static ZaTrinityStandalonePack? FindTimelinePack(string path) =>
        path.EndsWith(".trtml", StringComparison.OrdinalIgnoreCase)
            ? Layouts.FirstOrDefault(layout => string.Equals(layout.Path, path, StringComparison.OrdinalIgnoreCase))?.Pack
            : null;

    internal sealed record Layout(string Path, Parameter[] Parameters)
    {
        public Layout(string path, string digest, int originalSize, Parameter[][] groups)
            : this(path, groups.SelectMany(group => group).ToArray())
        {
            Digest = digest;
            if (path.EndsWith(".trtml", StringComparison.Ordinal))
            {
                // Include the optional copy made by AddSwingLaunch in the reviewed pack size.
                Pack = new(path, Parameters.Any(p => p.Name == "species")
                    ? checked(originalSize * 2 + 4)
                    : originalSize);
            }
        }

        public ZaTrinityStandalonePack? Pack { get; }
        public string Target => Pack is null ? "bullet" : "timeline";
        private string Digest { get; } = "";

        public bool TryRead(byte[] original, byte[] active, out byte[] bytes, out int species)
        {
            bytes = [];
            species = 0;
            if (Convert.ToHexString(SHA256.HashData(original)) != Digest)
            {
                return false;
            }

            bytes = active;
            if (active.Length != original.Length)
            {
                if (!Parameters.Any(p => p.Name == "species")
                    || !TryUnwrapSwing(active, original.Length, out bytes, out species))
                {
                    return false;
                }
            }

            // Offsets and field types are only valid for this layout. Permit prior
            // edits to known values but reject unrelated or repacked structures.
            var masked = bytes.ToArray();
            foreach (var parameter in Parameters)
            {
                float? first = null;
                foreach (var offset in parameter.Offsets)
                {
                    var value = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset));
                    if (!float.IsFinite(value) || (first is not null && first != value))
                    {
                        return false;
                    }

                    first = value;
                    original.AsSpan(offset, 4).CopyTo(masked.AsSpan(offset));
                }
            }

            return masked.AsSpan().SequenceEqual(original);
        }

        public byte[] Apply(byte[] original, byte[] active, IReadOnlyList<PendingEdit> edits)
        {
            if (!TryRead(original, active, out var source, out var species))
            {
                throw DiagnosticFailure.Invalid(ZaMovesDiagnosticCodes.HitboxSourceStale, "Boss hitbox source changed. Reload the move.", Target);
            }

            var output = source.ToArray();
            var assigned = new Dictionary<int, float>();
            foreach (var edit in edits)
            {
                var parameter = Parameters.Single(p => p.Field == edit.Field
                    && p.Move.ToString(CultureInfo.InvariantCulture) == edit.RecordId);
                if (parameter.Name == "species")
                {
                    species = int.Parse(edit.NewValue!, CultureInfo.InvariantCulture);
                    continue;
                }

                var value = float.Parse(edit.NewValue!, CultureInfo.InvariantCulture);
                foreach (var offset in parameter.Offsets)
                {
                    if (assigned.TryGetValue(offset, out var other) && other != value)
                    {
                        throw DiagnosticFailure.Invalid(ZaMovesDiagnosticCodes.HitboxConflict, "Conflicting edits to a shared boss hitbox.", Target);
                    }

                    assigned[offset] = value;
                    BinaryPrimitives.WriteSingleLittleEndian(output.AsSpan(offset), value);
                }
            }

            if (species != 0)
            {
                output = AddSwingLaunch(output, species);
            }

            if (!TryRead(original, output, out var verified, out var actualSpecies)
                || actualSpecies != species
                || assigned.Any(pair => BinaryPrimitives.ReadSingleLittleEndian(verified.AsSpan(pair.Key)) != pair.Value))
            {
                throw DiagnosticFailure.Invalid(ZaMovesDiagnosticCodes.HitboxVerification, "Could not verify the updated boss hitboxes.", Target);
            }

            return output;
        }
    }

    // Only applicable to the digest-checked 2.0.2 Brutal Swing timeline.
    // Its first ATK group references shared FlatBuffer strings and vtables.
    // Copy the backing data with it so all its relative references stay valid.
    private const int Darkrai = 491;
    private const int GroupCount = 176;
    private const int FirstEntry = GroupCount + 4;
    private const int AttackGroup = 5556;
    private const int ConditionString = 5604;

    private static byte[] AddSwingLaunch(byte[] source, int species)
    {
        if (species is <= 0 or > 9999 or Darkrai)
        {
            throw new InvalidDataException("Invalid additional Brutal Swing species.");
        }

        var copy = source.Length + 4;
        var result = new byte[copy + source.Length];
        source.AsSpan(0, GroupCount).CopyTo(result);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(GroupCount), 6);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(FirstEntry), copy + AttackGroup - FirstEntry);
        source.AsSpan(FirstEntry).CopyTo(result.AsSpan(FirstEntry + 4));
        source.CopyTo(result, copy);
        var tag = result.AsSpan(copy + ConditionString, 16);
        tag.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(tag, 8);
        Encoding.ASCII.GetBytes(FormattableString.Invariant($"Poke{species:D4}"), tag[4..]);
        return result;
    }

    private static bool TryUnwrapSwing(byte[] active, int size, out byte[] source, out int species)
    {
        source = [];
        species = 0;
        if (active.Length != size * 2 + 4
            || !int.TryParse(active.AsSpan(size + 4 + ConditionString + 8, 4),
                NumberStyles.None, CultureInfo.InvariantCulture, out species)
            || species is <= 0 or Darkrai)
        {
            return false;
        }

        source = active.AsSpan(0, size).ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(GroupCount), 5);
        active.AsSpan(FirstEntry + 4, size - FirstEntry).CopyTo(source.AsSpan(FirstEntry));
        return AddSwingLaunch(source, species).AsSpan().SequenceEqual(active);
    }

    private static Parameter[] Shape(int move, int bullet, int radius, int height, int lifetime) =>
        new[] { ("radius", radius), ("height", height), ("lifetime", lifetime) }
            .Where(pair => pair.Item2 != 0)
            .Select(pair => new Parameter(move, bullet, pair.Item1, [pair.Item2]))
            .ToArray();

    private static Parameter[] Vector(int move, int bullet, string name, params int[] offsets) =>
        "XYZ".Select((axis, index) => new Parameter(move, bullet, name + axis,
            offsets.Select(offset => offset + 4 * index).ToArray())).ToArray();

    private static Parameter[] SharedScale(int move, int bullet, int linkedBullet, int offset) =>
        Vector(move, bullet, "scale0", offset)
            .Select(parameter => parameter with { LinkedBullet = linkedBullet }).ToArray();

    public static int ReadAdditionalSwingSpecies(OpenedProject project, ZaWorkflowFileSource fileSource)
    {
        var layout = Layouts.Single(candidate => candidate.Parameters.Any(p => p.Name == "species"));
        try
        {
            var active = fileSource.Read(project, layout.Path);
            var original = fileSource.ReadBase(project, layout.Path);
            return layout.TryRead(original.Bytes, active.Bytes, out _, out var species) ? species : 0;
        }
        catch (Exception exception) when ((exception is IOException or InvalidDataException or UnauthorizedAccessException)
            && !fileSource.IsBoundedSemanticLimit(exception))
        {
            // Original compatibility evidence still applies when the timeline isn't available.
            return 0;
        }
    }

    public static string? TargetFor(int move, string field) =>
        Layouts.FirstOrDefault(layout => layout.Parameters.Any(p => p.Move == move && p.Field == field))?.Target;

    public static bool IsField(string? field) => field?.StartsWith("hitbox.", StringComparison.Ordinal) == true;

    public static IEnumerable<IGrouping<Layout, PendingEdit>> Group(IEnumerable<PendingEdit> edits) =>
        edits.Where(edit => IsField(edit.Field)).GroupBy(edit => Layouts.Single(layout =>
            layout.Parameters.Any(p => p.Field == edit.Field && p.Move.ToString(CultureInfo.InvariantCulture) == edit.RecordId)));

    public static IEnumerable<ZaMoveEditableField> Load(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        ZaMoveRecord[] moves,
        IReadOnlyList<ZaScriptedBossProfileRecord> profiles)
    {
        var targets = moves.Where(move => move.PlayerDamageRows.Count > 0).ToDictionary(move => move.MoveId);
        var fields = new Dictionary<string, ZaMoveEditableField>();
        foreach (var layout in Layouts)
        {
            if (!layout.Parameters.Any(parameter => targets.ContainsKey(parameter.Move)))
            {
                continue;
            }

            try
            {
                var original = fileSource.ReadBase(project, layout.Path);
                var active = fileSource.Read(project, layout.Path);
                if (!layout.TryRead(original.Bytes, active.Bytes, out var bytes, out var species))
                {
                    continue;
                }

                foreach (var group in layout.Parameters.GroupBy(parameter => parameter.Move))
                {
                    if (!targets.TryGetValue(group.Key, out var move))
                    {
                        continue;
                    }

                    var values = new Dictionary<string, double>(move.Hitboxes);
                    var sources = new Dictionary<string, ProjectFileReference>(move.HitboxSources);
                    var vanilla = move.VanillaValues.ToList();
                    foreach (var parameter in group)
                    {
                        var field = parameter.Field;
                        var value = parameter.Name == "species" ? species
                            : BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(parameter.Offsets[0]));
                        var baseline = parameter.Name == "species" ? 0
                            : BinaryPrimitives.ReadSingleLittleEndian(original.Bytes.AsSpan(parameter.Offsets[0]));
                        values.Add(field, double.Parse(value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
                        sources.Add(field, new(active.SourceLayer, active.RelativePath));
                        vanilla.Add(new(field, baseline.ToString("R", CultureInfo.InvariantCulture)));
                        fields.TryAdd(field, parameter.Describe(profiles));
                    }

                    targets[group.Key] = move with { Hitboxes = values, HitboxSources = sources, VanillaValues = vanilla };
                }
            }
            catch (Exception exception) when ((exception is IOException or InvalidDataException or UnauthorizedAccessException)
                && !fileSource.IsBoundedSemanticLimit(exception))
            {
                // Keep optional failures quiet until the user requests one of the affected fields.
                if (DiagnosticFailure.From(exception)?.Code == ZaMovesDiagnosticCodes.HitboxPack)
                {
                    foreach (var parameter in layout.Parameters)
                    {
                        if (targets.TryGetValue(parameter.Move, out var move))
                            move.InvalidPackFields.Add(parameter.Field);
                    }
                }
            }
        }

        for (var index = 0; index < moves.Length; index++)
        {
            if (targets.TryGetValue(moves[index].MoveId, out var move))
            {
                moves[index] = move;
            }
        }

        return fields.Values;
    }
}
