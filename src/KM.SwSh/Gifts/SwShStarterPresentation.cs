// SPDX-License-Identifier: GPL-3.0-only
using KM.Core.Diagnostics;
using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.Models;
using KM.Formats.SwSh;
using KM.SwSh.Placement;

namespace KM.SwSh.Gifts;

internal sealed partial class SwShStarterPresentation(OpenedProject project)
{
    internal const string SourceInvalidCode = "KM-SWSH-GIFT-PRESENTATION-SOURCE-INVALID";
    internal const string TextPreservedCode = "KM-SWSH-GIFT-PRESENTATION-TEXT-PRESERVED";
    internal const string PlacementPath = "romfs/bin/archive/field/resident/placement.gfpak";
    internal static readonly ulong[] GiftHashes = [15057383039541199142UL, 16578209965379977056UL, 2926511046552020493UL];
    private static readonly ulong[][] Actors = [
        [0x94380622C10DE827, 0x304E963B9DA9CFF9, 0x63377A543E598274],
        [0x605DF2FBCB281B7F, 0x87AF6314F6CEA0E1, 0x2265B730A6B00C8C]];
    private readonly Dictionary<string, ProjectFileGraphEntry> graph = project.FileGraph.Entries.ToDictionary(e => e.RelativePath, StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, byte[]> Outputs { get; } = new(StringComparer.Ordinal);
    internal HashSet<ProjectFileReference> Sources { get; } = [];
    internal List<ValidationDiagnostic> Diagnostics { get; } = [];

    internal static bool IsStarter(SwShGiftPokemonRecord gift) => GiftHashes.Contains(gift.Hash1);

    internal void Build(byte[] finalGiftTable, IReadOnlySet<int>? slots = null)
    {
        var gifts = SwShGiftPokemonArchive.Parse(finalGiftTable).Gifts;
        var values = GiftHashes.Select(hash =>
        {
            var records = gifts.Where(g => g.Hash1 == hash).ToArray();
            if (records.Length != 1 || records[0].IsEgg != 0) throw new InvalidDataException("Each starter requires one non-egg gift record.");
            return new SwShStarterIdentity(records[0].Species, records[0].Form);
        }).ToArray();
        var currentGifts = SwShGiftPokemonArchive.Parse(Read("romfs/bin/script_event_data/add_poke.bin")).Gifts;
        var currentValues = GiftHashes.Select(hash => currentGifts.Single(g => g.Hash1 == hash))
            .Select(g => new SwShStarterIdentity(g.Species, g.Form)).ToArray();
        var previous = new SwShStarterIdentity[SwShStarterPresentationScript.Names.Length][];
        for (var script = 0; script < previous.Length; script++)
        {
            var path = $"romfs/bin/script/amx/{SwShStarterPresentationScript.Names[script]}.amx";
            var source = Read(path);
            previous[script] = SwShStarterPresentationScript.Read(source, script);
            var mapped = previous[script].ToArray();
            for (var slot = 0; slot < 3; slot++) if (slots is null || slots.Contains(slot)) mapped[slot] = values[slot];
            Outputs[path] = SwShStarterPresentationScript.Write(source, script, mapped);
        }
        VerifyModels(values.Where((_, slot) => slots is null || slots.Contains(slot)).ToArray());
        var pack = SwShPlacementPack.Open(Read(PlacementPath), Read(PlacementPath, true));
        var members = new[] { "a_0101.bin", "a_t0101_i0101.bin" };
        for (var area = 0; area < 2; area++)
        {
            var member = pack.GetFileByName(members[area]);
            for (var slot = 0; slot < 3; slot++)
                if (slots is null || slots.Contains(slot))
                    member = SwShPlacementSpeciesWriter.Write(member, Actors[area][slot], (uint)values[slot].Species, (uint)values[slot].Form);
            pack.SetFileByName(members[area], member);
        }
        Outputs[PlacementPath] = pack.Write();
        // Surviving scripts and the gift table identify generated wording after partial deletion.
        SwShStarterIdentity[][] known = [.. previous, currentValues];
        foreach (var text in ReadDialogue())
            WriteText(text, values, known, slots);
    }

    private void VerifyModels(SwShStarterIdentity[] values)
    {
        var catalog = new ModelBuffer(Read("romfs/bin/pokemon/table/poke_resource_table.gfbpmcatalog"));
        var rows = catalog.Tables(catalog.Root, 1, 8192);
        foreach (var value in values.Distinct())
        {
            var row = rows.FirstOrDefault(row =>
            {
                var id = catalog.Table(row, 0);
                int Number(int field) => catalog.Field(id, field) is var at && at != 0 ? catalog.U16(at) : 0;
                return id != 0 && Number(0) == value.Species && Number(1) == value.Form;
            });
            if (row == 0) throw new InvalidDataException("A selected starter form has no field model in the current model catalog.");
            var archive = catalog.Text(row, 3) ?? throw new InvalidDataException("Starter model archive is missing.");
            var pack = SwShGfPackFile.Parse(Read("romfs/" + archive));
            var model = catalog.Text(row, 1) ?? throw new InvalidDataException("Starter model resource is missing.");
            if (!HasResource(model, pack)) throw new InvalidDataException("The selected starter model resource is unavailable.");
            var reaction = false;
            var transitions = new HashSet<string>(StringComparer.Ordinal);
            foreach (var table in catalog.Tables(row, 4, 32))
            {
                var path = catalog.Text(table, 1);
                if (path is null) continue;
                var bytes = Resource(path, pack);
                var text = System.Text.Encoding.Latin1.GetString(bytes);
                foreach (var transition in new[] { "to_kw32_happyA01", "to_kw32_happyB01" })
                    if (text.Contains(transition, StringComparison.Ordinal)) transitions.Add(transition);
                var config = new ModelBuffer(bytes);
                var group = config.Table(config.Root, 6);
                if (group == 0) continue;
                foreach (var clip in config.Tables(group, 0, 2048))
                    if (config.Text(clip, 0) == "kw32_happyB01" && config.Text(clip, 1) is { } file && HasResource(file, pack)) reaction = true;
            }
            if (!reaction || transitions.Count != 2) throw new InvalidDataException("The selected starter form has no supported field reaction animation.");
        }
    }

    private bool HasResource(string path, SwShGfPackFile pack) => graph.ContainsKey("romfs/" + path)
        ? Read("romfs/" + path).Length > 0 : pack.ContainsFileName(Path.GetFileName(path));
    private byte[] Resource(string path, SwShGfPackFile pack) => graph.ContainsKey("romfs/" + path)
        ? Read("romfs/" + path) : pack.GetFileByName(Path.GetFileName(path));

    private IEnumerable<SwShStarterPresentationText> ReadDialogue()
    {
        SwShPersonalTable? personal = null;
        SwShPersonalTable? basePersonal = null;
        foreach (var language in SwShGameTextLanguage.SupportedMessageLanguages)
        {
            var files = SwShStarterPresentationText.Files(language).Where(file => graph.ContainsKey(file.Path)).ToArray();
            if (files.Length == 0) continue;
            var namesPath = SwShGameTextLanguage.CommonMessagePath(language, "monsname.dat");
            var names = SwShGameTextFile.Parse(Read(namesPath)).Lines;
            var baseNames = SwShGameTextFile.Parse(Read(namesPath, true)).Lines;
            foreach (var (path, rows) in files)
            {
                var source = SwShGameTextFile.Parse(Read(path));
                var vanilla = SwShGameTextFile.Parse(Read(path, true));
                if (source.Lines.Count != vanilla.Lines.Count || rows.Any(row => row.Index >= source.Lines.Count))
                    throw new InvalidDataException("Starter dialogue has an unsupported line layout.");
                SwShStarterIntroduction? introduction = null;
                if (rows.Any(row => row.Kind == SwShStarterPresentationText.Kind.Introduction))
                {
                    personal ??= SwShPersonalTable.Parse(Read(SwShPersonalTable.PersonalDataRelativePath));
                    basePersonal ??= SwShPersonalTable.Parse(Read(SwShPersonalTable.PersonalDataRelativePath, true));
                    var typesPath = SwShGameTextLanguage.CommonMessagePath(language, "typename.dat");
                    introduction = new(language, personal, basePersonal, SwShGameTextFile.Parse(Read(typesPath)).Lines,
                        SwShGameTextFile.Parse(Read(typesPath, true)).Lines);
                }
                yield return new(path, language, source, vanilla, names, baseNames, rows, introduction);
            }
        }
    }

    private void WriteText(SwShStarterPresentationText text, SwShStarterIdentity[] values,
        SwShStarterIdentity[][] previous, IReadOnlySet<int>? slots)
    {
        var lines = text.Source.Lines.ToArray();
        foreach (var row in text.Rows)
        {
            if (slots is not null && !slots.Contains(row.Slot)) continue;
            var wanted = text.Generate(row, values[row.Slot]);
            var current = lines[row.Index].Text;
            if (current == wanted) continue;
            if (current != text.Vanilla.Lines[row.Index].Text
                && !previous.Any(mapping => text.MatchesGenerated(row, mapping[row.Slot], current)))
            {
                Diagnostics.Add(new(DiagnosticSeverity.Warning, "Custom starter dialogue was preserved. Review this line in Text if it names the previous Pokemon.", text.Path,
                    SwShGiftPokemonWorkflowService.GiftPokemonEditDomain, $"line:{row.Index}") { Code = TextPreservedCode });
                continue;
            }
            lines[row.Index] = lines[row.Index] with { Text = wanted };
        }
        Outputs[text.Path] = text.Source.WritePreserving(lines);
    }

    private byte[] Read(string path, bool vanilla = false)
    {
        if (!vanilla && Outputs.TryGetValue(path, out var output)) return output;
        if (!graph.TryGetValue(path, out var entry)) throw new InvalidDataException($"Starter presentation source is missing: {path}.");
        var reference = vanilla ? entry.BaseFile : entry.LayeredFile ?? entry.BaseFile;
        if (reference is null) throw new InvalidDataException($"Starter presentation base source is missing: {path}.");
        Sources.Add(reference);
        var root = reference.Layer == ProjectFileLayer.Base ? project.Paths.BaseRomFsPath : project.Paths.OutputRootPath;
        if (string.IsNullOrWhiteSpace(root) || !path.StartsWith("romfs/", StringComparison.Ordinal)) throw new InvalidDataException("Starter source root is unavailable.");
        return File.ReadAllBytes(Path.Combine(root, reference.Layer == ProjectFileLayer.Base ? path[6..] : path));
    }
}
