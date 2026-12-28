namespace EnshroudedSaveEditor.Core.Model;

/// <summary>The item categories, in the order of the reference data's <c>cats</c> list.</summary>
public enum ItemCategory
{
    Ammunition, AnimalFood, Blueprints, BuildTools, Collectibles, ColorPalette, Consumables, Currency,
    Customization, Equipment, FishingRod, Instrument, Materials, Tools, WeaponGem, Weapons,
}

/// <summary>Item rarity, with the values the save file uses.</summary>
public enum Rarity : byte { Common = 1, Uncommon, Rare, Epic, Legendary }

/// <summary>Equipment slots, in the order of the reference data's <c>slots</c> list.</summary>
public enum EquipSlot { None, Arms, Boots, Chest, Helmet, Legs, Ring, Shield, Weapon }

/// <summary>A perk an enhancement unlocks, as the game words it.</summary>
/// <param name="Value">"+4%" or "+20"; empty when the game data gives none.</param>
/// <param name="Description">Empty when the name says it all ("Critical Strike Chance").</param>
public sealed record ItemPerk(string Name, string Value, string Description);

/// <param name="Perks">The item's perks (0 to 5), in the order enhancements unlock them.</param>
public sealed record ItemInfo(
    uint Id, string Name, ItemCategory Category, Rarity BaseRarity, int MaxStack, int MinLevel, int MaxLevel,
    EquipSlot Slot, string? WeaponType, string InternalName, string Description, IReadOnlyList<ItemPerk> Perks, bool NoRarity)
{
    /// <summary>
    /// The game sets this item's level (<see cref="MinLevel"/> equals <see cref="MaxLevel"/>, 0–0 included): its base,
    /// <see cref="MinLevel"/>, plus the enhancements in the rarity field's second byte. It rewrites any other level.
    /// </summary>
    public bool FixedLevel => MinLevel == MaxLevel;
}

public interface IItemCatalog
{
    ItemInfo? Find(uint id);
    IReadOnlyList<ItemInfo> All { get; }
}
