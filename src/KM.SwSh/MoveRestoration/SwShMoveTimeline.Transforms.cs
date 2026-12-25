// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace KM.SwSh.MoveRestoration;

internal sealed partial record SwShMoveTimeline
{
    internal readonly record struct Transform(int Start, int End, Vector3 Value, bool Scale,
        int Target = 0, int Node = 0, int Rate = 100, bool AdjustSize = false, bool Flip = false, bool Rotate = true);

    // Keep coordinates in donor units until the BSEQ is written. Scale is
    // dimensionless. Position uses metres in the donor and cm in Sword/Shield.
    private static ILookup<string, Transform> SceneTransforms(Buffer data, Action[] actions)
    {
        var keys = new List<(string Actor, Transform Value)>();
        var actors = actions.Where(a => a.Kind == "Particle/Emit").Select(a => a.Actor).ToHashSet(StringComparer.Ordinal);
        foreach (var action in actions)
        {
            if (!actors.Contains(action.Actor) ||
                action.Kind is not ("GameObject/SetTranslation" or "GameObject/AttachTransform" or "GameObject/SetScale"))
                continue;
            var scale = action.Kind == "GameObject/SetScale";
            var vector = scale ? Vector3.One : Vector3.Zero;
            var target = "";
            var node = "";
            var adjust = false;
            foreach (var arg in data.Children(action.Table, 9))
            {
                var name = data.Text(arg, 0);
                var type = data.Byte(arg, 1);
                switch (name, type)
                {
                    case ("Target", 4): target = data.Text(data.Target(arg, 2), 0); break;
                    case ("Node", 4): node = data.Text(data.Target(arg, 2), 0); break;
                    case ("Scale" or "Translation", 5): vector = data.Vector(data.Target(arg, 2), 0); break;
                    case ("IsAdjustScale", 3): adjust = data.Byte(data.Target(arg, 2), 0) != 0; break;
                }
            }
            if (scale)
                keys.Add((action.Actor, new(action.Start, action.End, vector, true)));
            else if (target == "ATK" || target.StartsWith("DEF", StringComparison.Ordinal))
            {
                var anchor = node switch
                {
                    "eff_front01" => 5,
                    "eff_rangeattack01" or "eff_rangeattack02" => 2,
                    "eff_headcenter01" => 4,
                    "origin" or "" => 15,
                    _ => 0
                };
                // An attachment starts at the key. Its end is the detach time,
                // not the duration of a translation to the attachment.
                var end = action.Kind == "GameObject/AttachTransform" ? action.Start : action.End;
                keys.Add((action.Actor, new(action.Start, end, vector, false, target == "ATK" ? 0 : 1,
                    anchor, AdjustSize: adjust)));
            }
        }
        return keys.ToLookup(k => k.Actor, k => k.Value, StringComparer.Ordinal);
    }

    private static Transform[] ArceusTransforms(Buffer data, int[] keys)
    {
        var result = new List<Transform>();
        foreach (var key in keys)
        {
            var op = data.Byte(key, 0);
            if (op is not (9 or 13)) continue;
            var table = data.Target(key, 1);
            var start = data.Frame(table, 0);
            var end = data.Frame(table, 1);
            if (op == 13)
            {
                result.Add(new(start, end, data.Vector(table, 2), true));
                continue;
            }
            var target = data.Byte(table, 2);
            var rate = data.Number(table, 5);
            if (target > 1 || rate is < -1000 or > 1000)
                throw new InvalidDataException("Invalid Legends Arceus particle target or rate.");
            var anchor = data.Byte(table, 3) switch
            {
                3 or 4 or 8 => 2,
                5 or 6 => 5,
                _ => 0
            };
            result.Add(new(start, end, data.Vector(table, 4), false, target, anchor, rate,
                data.Byte(table, 7) != 0, data.Byte(table, 6) != 0, data.Byte(table, 8) != 0));
        }
        return result.ToArray();
    }

    // A track can emit repeatedly. Carry its initial pose into each lifetime,
    // then apply the later keys in order. Multiple camera/size branches can
    // supply simultaneous alternatives. Keep one per property and interval.
    private static Transform[] During(IEnumerable<Transform> keys, int start, int stop)
    {
        var result = new List<Transform>();
        foreach (var group in keys.Where(k => k.Start <= stop).GroupBy(k => k.Scale))
        {
            var initial = group.Where(k => k.Start <= start && k.End <= start)
                .OrderByDescending(k => k.End).ThenByDescending(k => k.Start).Take(1);
            var rest = group.Where(k => k.Start > start || k.End > start).OrderBy(k => k.Start);
            foreach (var k in initial.Concat(rest))
            {
                var from = Math.Max(k.Start, start);
                var to = Math.Clamp(k.End, from, stop);
                if (!result.Any(r => r.Scale == k.Scale && r.Start == from && r.End == to))
                    result.Add(k with { Start = from, End = to });
            }
        }
        return result.ToArray();
    }
}
