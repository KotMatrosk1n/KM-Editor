// SPDX-License-Identifier: GPL-3.0-only
using KM.Formats.SwSh;

namespace KM.SwSh.Gifts;

internal sealed record SwShStarterIntroduction(string Language, SwShPersonalTable Personal, SwShPersonalTable BasePersonal,
    IReadOnlyList<SwShGameTextLine> Types, IReadOnlyList<SwShGameTextLine> BaseTypes)
{
    internal string Render(string line, SwShStarterIdentity original, string oldName, SwShStarterIdentity identity, string name)
    {
        var type = PrimaryType(Personal, identity);
        return Substitute(line, TypeName(BaseTypes, PrimaryType(BasePersonal, original)), oldName, TypeName(Types, type), name);
    }

    internal bool Matches(string current, string line, SwShStarterIdentity original, string oldName, string name)
    {
        var oldType = TypeName(BaseTypes, PrimaryType(BasePersonal, original));
        // A previously generated line may still have the stock label after a type was renamed.
        return MatchesType(Types) || MatchesType(BaseTypes);

        bool MatchesType(IReadOnlyList<SwShGameTextLine> labels)
        {
            for (var i = 0; i < labels.Count; i++)
                if (!string.IsNullOrWhiteSpace(labels[i].Text) && current == Substitute(line, oldType, oldName, TypeName(labels, i), name))
                    return true;
            return false;
        }
    }

    private static int PrimaryType(SwShPersonalTable table, SwShStarterIdentity identity)
    {
        if ((uint)identity.Species >= (uint)table.Records.Count)
            throw new InvalidDataException("Starter species has no personal data.");
        var species = table.Records[identity.Species];
        var index = identity.Form > 0 && species.FormStatsIndex > 0
            ? species.FormStatsIndex + identity.Form - 1 : identity.Species;
        if ((uint)index >= (uint)table.Records.Count || (uint)identity.Form >= Math.Max(1, species.FormCount))
            throw new InvalidDataException("Starter form has no personal data.");
        return table.Records[index].Type1;
    }

    private string TypeName(IReadOnlyList<SwShGameTextLine> names, int type)
    {
        if ((uint)type >= (uint)names.Count || string.IsNullOrWhiteSpace(names[type].Text))
            throw new InvalidDataException("Starter type has no localized name.");
        var name = names[type].Text;
        // German uses Pflanzen in this compound even though the type is Pflanze.
        return Language == "German" && name == "Pflanze" ? "Pflanzen" : name;
    }

    private static string Substitute(string line, string oldType, string oldName, string type, string name)
    {
        // Locate both tokens in the original. A species name can itself contain a type word.
        var t = line.IndexOf(oldType, StringComparison.Ordinal);
        var n = line.IndexOf(oldName, StringComparison.Ordinal);
        if (t < 0 || n < t + oldType.Length)
            throw new InvalidDataException("Starter introduction has an unsupported name or type layout.");
        return line[..t] + type + line[(t + oldType.Length)..n] + name + line[(n + oldName.Length)..];
    }
}
