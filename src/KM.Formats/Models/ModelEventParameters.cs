// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;

namespace KM.Formats.Models;

public static partial class ModelStructureDocument
{
    public sealed record EventParameter(string Key, string Value, byte Kind);

    private static EventParameter? ReadParameter(ModelBuffer data, int p)
    {
        if (data.Text(p, 0) is not { Length: > 0 } key || data.Field(p, 1) == 0) return null;
        var kind = data.U8(data.Field(p, 1));
        var value = data.Table(p, 2);
        if (value == 0 || data.U16(p - data.I32(p)) > 10 || data.U16(value - data.I32(value)) > 6) return null;
        var text = kind switch
        {
            4 => data.Text(value, 0),
            1 when key is "Probability" or "No" or "Priority" => data.Value(value, 0).ToString(CultureInfo.InvariantCulture),
            3 when key is "Follow" or "Fllow" or "Attribute" or "TriggerOnlyTopWeighted" =>
                data.Field(value, 0) == 0 || data.U8(data.Field(value, 0)) == 0 ? "0" : "1",
            _ => null
        };
        return text == null ? null : new(key, text, kind);
    }

    private static string Detail(IEnumerable<EventParameter> parameters) =>
        string.Join(" / ", parameters.Where(p => p.Value.Length > 0 && (p.Kind == 4 || p.Key == "No")).Take(3).Select(p => p.Value));

    private static HashSet<(string Event, EventParameter Parameter)> Choices(ModelTextureResource[] assets, bool packed)
    {
        var values = new HashSet<(string, EventParameter)>();
        foreach (var asset in assets.Where(a => Path.GetExtension(a.Id) == (packed ? ".gfbanm" : ".traef")))
            foreach (var cue in Cues(new(asset.Bytes), packed))
                foreach (var p in cue.Parameters) values.Add((cue.Name, p));
        return values;
    }

    private static Cue ChangeParameters(Cue cue, Dictionary<string, string>? edits,
        Lazy<HashSet<(string Event, EventParameter Parameter)>> choices)
    {
        if (edits == null) return cue;
        var parameters = cue.Parameters.ToArray();
        foreach (var (key, value) in edits)
        {
            var index = Array.FindIndex(parameters, p => p.Key == key);
            if (index < 0 || parameters.Count(p => p.Key == key) != 1 || value is null) throw Invalid();
            var next = parameters[index] with { Value = value };
            var valid = next.Kind switch
            {
                3 => value is "0" or "1",
                1 when key == "Probability" => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                    && n is >= 0 and <= 100 && n.ToString(CultureInfo.InvariantCulture) == value,
                _ => choices.Value.Contains((cue.Name, next))
            };
            if (!valid) throw new InvalidDataException("Choose an available value for the game event.");
            parameters[index] = next;
        }
        return cue with { Parameters = parameters, Detail = Detail(parameters) };
    }

    private static void WriteParameters(Edit edit, ModelBuffer data, bool local, int template,
        int table, int field, Dictionary<string, string>? changes)
    {
        var writer = edit.Writer;
        var links = new List<(int At, int Target)>();
        var vector = data.Table(template, field);
        if (vector == 0) writer.Vector(table, field, 0);
        else if (changes is not { Count: > 0 }) links.Add((writer.Field(table, field), vector));
        else
        {
            var source = data.Tables(template, field, 64);
            var cells = writer.Vector(table, field, source.Length);
            for (var i = 0; i < source.Length; i++)
            {
                if (ReadParameter(data, source[i]) is not { } p || !changes.TryGetValue(p.Key, out var value))
                {
                    links.Add((cells[i], source[i]));
                    continue;
                }
                var parameter = writer.Table(3);
                writer.Pointer(cells[i], parameter);
                writer.Text(parameter, 0, p.Key);
                writer.Int32(writer.Field(parameter, 1), p.Kind);
                var child = writer.Table(1);
                writer.Reference(parameter, 2, child);
                if (p.Kind == 4) writer.Text(child, 0, value);
                else writer.Int32(writer.Field(child, 0), int.Parse(value, CultureInfo.InvariantCulture));
            }
        }
        if (links.Count == 0) return;
        // A donor may share vtables outside the parameter vector.
        if (local) foreach (var link in links) edit.Keep(link.At, link.Target);
        else
        {
            var blob = writer.Append(data.Slice(0, data.Length), 16);
            foreach (var link in links) writer.Pointer(link.At, blob + link.Target);
        }
    }
}
