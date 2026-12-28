using EnshroudedSaveEditor.Core.Editing;
using EnshroudedSaveEditor.Core.Model;

namespace EnshroudedSaveEditor.UI.Services;

/// <summary>
/// The Add item dialog as it was left, so that it opens the same way again while the app runs: the search and filters,
/// and the items picked but not added yet. Opening a character drops the picks and keeps the filters.
/// </summary>
public sealed class AddItemState
{
    public string Query { get; set; } = "";
    public ItemCategory? Category { get; set; }
    public string? SubCategory { get; set; }
    public Rarity? RarityFilter { get; set; }

    /// <summary>The items to add, in the order they were picked.</summary>
    public List<AddItemPick> Picks { get; } = [];

    /// <summary>The rarity for every picked item that has one; null leaves each at its usual rarity.</summary>
    public Rarity? Rarity { get; set; }

    /// <summary>The enhancements for every picked item, each up to what it can have (<see cref="EnhancementsOf"/>).</summary>
    public int Enhancements { get; set; }

    /// <summary>The rarity the pick is added at.</summary>
    public Rarity RarityOf(AddItemPick p) => p.HasRarity ? Rarity ?? p.Item.BaseRarity : p.Item.BaseRarity;

    /// <summary>The most enhancements the pick can have at its rarity.</summary>
    public int MaxEnhancementsOf(AddItemPick p) => p.HasRarity ? p.Item.MaxEnhancements(RarityOf(p)) : 0;

    /// <summary>The enhancements the pick is added with.</summary>
    public int EnhancementsOf(AddItemPick p) => Math.Min(Enhancements, MaxEnhancementsOf(p));

    /// <summary>The pick's level once added, enhancements included; null when it gets none.</summary>
    public int? LevelOf(AddItemPick p) => p.Level is { } level ? Math.Min(level + EnhancementsOf(p), InventoryLayout.MaxItemLevel) : null;

    public void ClearPicks()
    {
        Picks.Clear();
        Rarity = null;
        Enhancements = 0;
    }
}

/// <summary>An item picked in the Add item dialog, with how many and at what level to add it.</summary>
public sealed class AddItemPick(CatalogEntryView item, int? level, bool hasRarity)
{
    public CatalogEntryView Item { get; } = item;

    public int Count { get; set; } = 1;

    /// <summary>The level without enhancements; null when the new record gets no level field.</summary>
    public int? Level { get; set; } = level;

    public bool HasRarity { get; } = hasRarity;
}

/// <summary>One item for <see cref="EditorService.AddItems"/>; a null level or rarity is the item's default.</summary>
/// <param name="Level">The level without <paramref name="Enhancements"/>, which add one each.</param>
public sealed record NewItem(uint Id, int Count, int? Level, Rarity? Rarity, int Enhancements = 0);
