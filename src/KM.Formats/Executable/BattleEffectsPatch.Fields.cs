// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace KM.Formats.Executable;

public sealed partial class BattleEffectsPatch
{
    public const string Domain = "workflow.battleEffects";
    public const string MainPath = "exefs/main";

    // Only nonzero move settings travel over the bridge. Each rule and move
    // have their own edit identity for discard, history and independent undo.
    public IReadOnlyDictionary<string, string> Fields(BattleEffects value)
    {
        static string Flag(bool enabled) => enabled ? "1" : "0";
        if (za) return new Dictionary<string, string>
        {
            ["petalDanceConfusion"] = Flag(value.PetalDanceConfusion),
            ["outrageConfusion"] = Flag(value.OutrageConfusion),
        };

        var fields = new Dictionary<string, string>
        {
            ["sereneGrace"] = value.SereneGrace.ToString(CultureInfo.InvariantCulture),
        };
        foreach (var id in value.LauncherMoves ?? BattleEffects.StandardLauncher)
            fields.Add(FormattableString.Invariant($"megaLauncher.{id}"), "1");
        void AddRules(string key, IReadOnlyDictionary<int, int>? bonuses)
        {
            if (bonuses is null) return;
            foreach (var (id, amount) in bonuses)
                fields.Add(FormattableString.Invariant($"{key}.{id}"), amount.ToString(CultureInfo.InvariantCulture));
        }
        AddRules("weatherPower", value.WeatherPower);
        AddRules("weatherAccuracy", value.WeatherAccuracy);
        for (var index = 0; index < 54; index++)
        {
            var id = ItemId(index);
            var type = DefaultType(id, galar);
            if (type < 0) continue;
            fields.Add(FormattableString.Invariant($"defaultTypes.{id}"), (1 << type).ToString(CultureInfo.InvariantCulture));
            var mask = value.ItemTypes?.GetValueOrDefault(id, 1 << type) ?? (1 << type);
            fields.Add(FormattableString.Invariant($"itemTypes.{id}"), mask.ToString(CultureInfo.InvariantCulture));
        }
        foreach (var (key, site) in chanceSites)
            fields.Add(key, (value.AbilityChances?.GetValueOrDefault(key, site.Default) ?? site.Default)
                .ToString(CultureInfo.InvariantCulture));
        if (!galar) fields.Add("loadedDice", Flag(value.LoadedDice));
        return fields;
    }

    public BattleEffects Update(BattleEffects current, IEnumerable<(string? Field, string? Value)> updates)
    {
        static InvalidDataException Invalid() => new("Review the selected moves and battle effect values.");
        static int Number(string text, int min, int max) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max
                ? n : throw Invalid();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        HashSet<int>? launcher = null;
        Dictionary<int, int>? power = null, accuracy = null, types = null;
        Dictionary<string, int>? chances = null;
        foreach (var (field, value) in updates)
        {
            if (field is null || value is null || !seen.Add(field) || value.Length is 0 or > 6 ||
                value.Length > 1 && value[0] == '0') throw Invalid();
            var separator = field.IndexOf('.');
            if (chanceSites.ContainsKey(field))
            {
                chances ??= current.AbilityChances is null ? [] : new(current.AbilityChances);
                chances[field] = Number(value, 0, 100);
            }
            else if (!za && separator > 0)
            {
                var suffix = field[(separator + 1)..];
                var id = Number(suffix, 1, 2401);
                if (suffix[0] == '0') throw Invalid();
                var key = field[..separator];
                if (key == "itemTypes")
                {
                    var mask = Number(value, 1, 524287);
                    if (!ValidTypes(id, mask)) throw Invalid();
                    types ??= current.ItemTypes is null ? [] : new(current.ItemTypes);
                    if (mask == (1 << DefaultType(id, galar))) types.Remove(id);
                    else types[id] = mask;
                    continue;
                }
                if (id >= 1024) throw Invalid();
                if (key == "megaLauncher")
                {
                    launcher ??= new(current.LauncherMoves ?? BattleEffects.StandardLauncher);
                    if (Number(value, 0, 1) == 1) launcher.Add(id);
                    else launcher.Remove(id);
                    continue;
                }
                var bonuses = key switch
                {
                    "weatherPower" => power ??= current.WeatherPower is null ? [] : new(current.WeatherPower),
                    "weatherAccuracy" => accuracy ??= current.WeatherAccuracy is null ? [] : new(current.WeatherAccuracy),
                    _ => throw Invalid(),
                };
                var amount = Number(value, 0, 65535);
                if (amount != 0 && !ValidWeather(amount)) throw Invalid();
                if (amount == 0) bonuses.Remove(id);
                else bonuses[id] = amount;
            }
            else
            {
                current = field switch
                {
                    "sereneGrace" when !za => current with { SereneGrace = Number(value, 1, 3) },
                    "loadedDice" when !za && !galar => current with { LoadedDice = Number(value, 0, 1) != 0 },
                    "petalDanceConfusion" when za => current with { PetalDanceConfusion = Number(value, 0, 1) != 0 },
                    "outrageConfusion" when za => current with { OutrageConfusion = Number(value, 0, 1) != 0 },
                    _ => throw Invalid(),
                };
            }
        }
        if (seen.Count == 0) throw Invalid();
        if (types is not null) current = current with { ItemTypes = types };
        if (chances is not null) current = current with { AbilityChances = chances };
        if (power is not null) current = current with { WeatherPower = power };
        if (accuracy is not null) current = current with { WeatherAccuracy = accuracy };
        if (launcher is not null) current = current with { LauncherMoves = launcher.Order().ToArray() };
        _ = Encode(current);
        return current;
    }
}
