// SPDX-License-Identifier: GPL-3.0-only

namespace KM.ZA.FashionUnlock;

internal static class ZaFashionUnlockCategories
{
    // Display order differs from the ownership getter's native category numbers.
    private static readonly (string Id, int Bit)[] Clothing =
    [
        ("tops", 9), ("bottoms", 8), ("allInOne", 0), ("headwear", 5), ("eyewear", 6),
        ("gloves", 3), ("legwear", 1), ("footwear", 2), ("satchels", 4), ("earrings", 7),
    ];

    internal const int FullWardrobe = (1 << 10) - 1;
    internal static readonly string[] Salon =
        ["hairstyles", "hairColor", "colorBlocking", "balayage", "eyebrowColor", "eyelashColor", "contacts"];

    internal static int WardrobeMask(IReadOnlyList<string> categories) =>
        Clothing.Where(item => categories.Contains(item.Id)).Sum(item => 1 << item.Bit);

    internal static string[] Selection(int mask, IEnumerable<string> salon) =>
        [.. Clothing.Where(item => (mask & (1 << item.Bit)) != 0).Select(item => item.Id),
            .. Salon.Where(salon.Contains)];

    internal static bool IsValid(IReadOnlyList<string> categories) =>
        categories.Count > 0 && categories.SequenceEqual(Selection(WardrobeMask(categories), categories));

    // Requests and pending edits from earlier versions had no category selection.
    internal static string[] Resolve(string payload, IReadOnlyList<string> current) =>
        payload == "true" ? Selection(FullWardrobe, [.. current, "hairstyles"]) : payload.Split(',');
}
