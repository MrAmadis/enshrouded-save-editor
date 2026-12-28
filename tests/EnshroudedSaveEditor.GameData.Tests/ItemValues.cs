using EnshroudedSaveEditor.Core.Model;

namespace EnshroudedSaveEditor.Tests;

/// <summary>Items compared by value, perks included (a record compares its perk list by reference).</summary>
static class ItemValues
{
    static readonly IReadOnlyList<ItemPerk> None = [];

    public static IEnumerable<(ItemInfo Item, string Perks)> Of(IEnumerable<ItemInfo> items) =>
        items.Select(i => (i with { Perks = None }, string.Join("; ", i.Perks)));
}
