// SPDX-License-Identifier: GPL-3.0-only
using KM.Formats.Models;

namespace KM.Formats.SwSh;

public static partial class SwShAnimationWriter
{
    private const string Battle = "Top/battle_default";
    private const string Attack = Battle + "/attack";
    // Sword 1.3.2 dispatches these flags even when a converted form has only
    // the first motion. Reuse its animation and exit path for absent variants.
    private static readonly string[] Families = ["to_ba20_buturi", "to_ba21_tokusyu"];

    public static byte[] CompleteBattleAttackRoutes(byte[] raw)
    {
        var graph = new ModelBuffer(raw);
        var machines = graph.Table(graph.Root, 4);
        if (machines == 0) return raw;
        var baseMachine = graph.Tables(machines, 0, 128)
            .FirstOrDefault(machine => string.Equals(graph.Text(machine, 0), "Base", StringComparison.OrdinalIgnoreCase));
        if (baseMachine == 0) return raw;
        var top = graph.Table(baseMachine, 1);
        if (top == 0) return raw;
        var battle = graph.Tables(top, 5, 256).FirstOrDefault(state => graph.Text(state, 0) == Battle);
        if (battle == 0) return raw;
        var attack = graph.Tables(battle, 5, 256).FirstOrDefault(state => graph.Text(state, 0) == Attack);
        if (attack == 0) return raw;
        var states = graph.Tables(attack, 5, 256);
        var writer = new ModelTableBuilder(raw);
        var references = new List<(int At, int Target)>();

        foreach (var state in states.Where(state => graph.Text(state, 0) is Attack + "/Entry" or Attack + "/Any"))
        {
            var transitions = graph.Tables(state, 4, 256);
            var conditions = transitions.SelectMany(transition => graph.Tables(transition, 6, 256)
                .Select(condition => (Transition: transition, Condition: condition, Flag: graph.Text(condition, 0))))
                .ToArray();
            var aliases = new List<(int Transition, int Condition, string Flag)>();
            foreach (var family in Families)
            {
                var templates = conditions.Where(entry => entry.Flag == family + "01").Take(2).ToArray();
                if (templates.Length != 1)
                    continue;
                var template = templates[0];
                foreach (var suffix in new[] { "02", "03", "04" })
                {
                    var flag = family + suffix;
                    if (!conditions.Any(entry => entry.Flag == flag))
                        aliases.Add((template.Transition, template.Condition, flag));
                }
            }

            if (aliases.Count == 0)
                continue;

            var slots = writer.Vector(state, 4, transitions.Length + aliases.Count);
            for (var i = 0; i < transitions.Length; i++)
                references.Add((slots[i], transitions[i]));
            for (var i = 0; i < aliases.Count; i++)
            {
                var (transition, trigger, flag) = aliases[i];
                var copy = CloneTable(transition);
                writer.Pointer(slots[transitions.Length + i], copy);
                references.Add((writer.Field(copy, 0), graph.Table(transition, 0)));
                var inputs = graph.Tables(transition, 6, 256);
                var inputSlots = writer.Vector(copy, 6, inputs.Length);
                for (var j = 0; j < inputs.Length; j++)
                {
                    if (inputs[j] != trigger)
                    {
                        references.Add((inputSlots[j], inputs[j]));
                        continue;
                    }

                    var condition = CloneTable(trigger);
                    writer.Pointer(inputSlots[j], condition);
                    writer.Text(condition, 0, flag);
                    if (graph.Table(trigger, 3) is var value && value != 0)
                        references.Add((writer.Field(condition, 3), value));
                }
            }
        }

        if (references.Count == 0)
            return raw;
        var original = writer.Append(raw);
        foreach (var (at, target) in references)
            writer.Pointer(at, original + target);
        return writer.Finish(graph.Root);

        int CloneTable(int table)
        {
            var metadata = table - graph.I32(table);
            var newMetadata = writer.Append(graph.Slice(metadata, graph.U16(metadata)));
            var newTable = writer.Append(graph.Slice(table, graph.U16(metadata + 2)));
            writer.Int32(newTable, newTable - newMetadata);
            return newTable;
        }
    }
}
