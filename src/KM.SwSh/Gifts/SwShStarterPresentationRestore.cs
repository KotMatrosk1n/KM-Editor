// SPDX-License-Identifier: GPL-3.0-only
using KM.Core.Diagnostics;
using KM.Formats.SwSh;
using KM.SwSh.Placement;
using KM.SwSh.Workflows;

namespace KM.SwSh.Gifts;

internal sealed partial class SwShStarterPresentation
{
    internal const string PlacementPreservedCode = "KM-SWSH-GIFT-PRESENTATION-PLACEMENT-PRESERVED";

    internal void Restore(IReadOnlySet<int> slots)
    {
        var originals = SwShStarterPresentationScript.Original;
        var gifts = SwShGiftPokemonArchive.Parse(Read(SwShGiftPokemonWorkflowService.GiftPokemonDataPath)).Gifts;
        var current = GiftHashes.Select(hash => gifts.Single(gift => gift.Hash1 == hash))
            .Select(gift => new SwShStarterIdentity(gift.Species, gift.Form)).ToArray();
        var previous = new SwShStarterIdentity[SwShStarterPresentationScript.Names.Length][];
        var scripts = SwShStarterPresentationScript.Names.Select(name => $"romfs/bin/script/amx/{name}.amx").ToArray();
        for (var script = 0; script < scripts.Length; script++)
            previous[script] = graph.ContainsKey(scripts[script])
                ? SwShStarterPresentationScript.Read(Read(scripts[script]), script) : originals.ToArray();
        var owned = slots.Where(slot => previous.Any(mapping => mapping[slot] != originals[slot])).ToHashSet();
        var textSources = ReadDialogue().ToArray();
        foreach (var text in textSources)
            foreach (var row in text.Rows)
            {
                if (!slots.Contains(row.Slot) || owned.Contains(row.Slot)) continue;
                var identity = current[row.Slot];
                if (identity == originals[row.Slot] || identity.Species <= 0 || identity.Species >= text.Names.Count) continue;
                var line = text.Source.Lines[row.Index].Text;
                if (line != text.Vanilla.Lines[row.Index].Text && text.MatchesGenerated(row, identity, line))
                    owned.Add(row.Slot);
            }
        // A gift table edited without companion output does not acquire scene ownership on restore.
        if (owned.Count == 0) return;
        for (var script = 0; script < scripts.Length; script++)
        {
            if (!graph.ContainsKey(scripts[script])) continue;
            var mapping = previous[script].ToArray();
            foreach (var slot in owned) mapping[slot] = originals[slot];
            var source = Read(scripts[script]);
            var output = SwShStarterPresentationScript.Write(source, script, mapping);
            if (!source.AsSpan().SequenceEqual(output)) Outputs[scripts[script]] = output;
        }
        if (graph.ContainsKey(PlacementPath))
        {
            var source = Read(PlacementPath);
            var pack = SwShPlacementPack.Open(source, Read(PlacementPath, true));
            var changed = false;
            var members = new[] { "a_0101.bin", "a_t0101_i0101.bin" };
            for (var area = 0; area < members.Length; area++)
            {
                var member = pack.GetFileByName(members[area]);
                var before = member;
                foreach (var slot in owned)
                {
                    var actor = SwShPlacementZoneArchive.Parse(member).Zones.SelectMany(zone => zone.RawObjects)
                        .Single(row => row.ObjectType == "Critter" && row.Fields.Any(field =>
                            field.Field == "raw.Critter.Field_01.Field_00.Field_00.HashObjectName"
                            && field.Value.Equals($"0x{Actors[area][slot]:X16}", StringComparison.OrdinalIgnoreCase)));
                    int Value(string field) => int.Parse(actor.Fields.Single(f => f.Field == field).Value,
                        System.Globalization.CultureInfo.InvariantCulture);
                    var identity = new SwShStarterIdentity(Value("raw.Critter.Species"), Value("raw.Critter.Form"));
                    if (identity == originals[slot]) continue;
                    if (identity != current[slot] && !previous.Where((_, script) => SwShStarterPresentationScript.HasVoiceCalls(script))
                        .Any(mapping => mapping[slot] == identity))
                    {
                        Diagnostics.Add(new(DiagnosticSeverity.Warning,
                            "A separately edited starter placement was preserved. Review its species and form in Placement.", PlacementPath,
                            SwShGiftPokemonWorkflowService.GiftPokemonEditDomain) { Code = PlacementPreservedCode });
                        continue;
                    }
                    member = SwShPlacementSpeciesWriter.Write(member, Actors[area][slot], (uint)originals[slot].Species, (uint)originals[slot].Form);
                }
                if (!before.AsSpan().SequenceEqual(member)) { pack.SetFileByName(members[area], member); changed = true; }
            }
            if (changed) Outputs[PlacementPath] = pack.Write();
        }
        SwShStarterIdentity[][] known = [.. previous, current];
        foreach (var text in textSources)
        {
            var alreadyPlanned = Outputs.ContainsKey(text.Path);
            var source = Read(text.Path);
            WriteText(text, originals, known, owned);
            if (!alreadyPlanned && Outputs[text.Path].AsSpan().SequenceEqual(source)) Outputs.Remove(text.Path);
        }
    }
}
