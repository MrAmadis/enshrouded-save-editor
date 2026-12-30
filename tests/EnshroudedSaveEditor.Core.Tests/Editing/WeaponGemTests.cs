using EnshroudedSaveEditor.Core.Container;
using EnshroudedSaveEditor.Core.Editing;
using EnshroudedSaveEditor.Core.Files;
using EnshroudedSaveEditor.Core.Model;
using EnshroudedSaveEditor.Core.Records;
using EnshroudedSaveEditor.GameData;

namespace EnshroudedSaveEditor.Tests;

/// <summary>Gems in weapons (docs/research/gems-spires-recipes.md). Owner's rule: temp copies of the fixtures only.</summary>
public sealed class WeaponGemTests : IDisposable
{
    const uint GemOfBurning = 0xda5cbec2, GemOfSkulls = 0xea2b601d, CopperOre = 0x2b9d5b6f;
    static readonly ItemRef Wand = new(ContainerKind.Inventory, 16);        // character2: Scorching Wand, Legendary, flags 33
    static readonly ItemRef Fireball = new(ContainerKind.Inventory, 30);

    readonly string _tmp = Fixtures.CopyToTemp();
    readonly IItemCatalog _items = ReferenceGameData.Load().Items;

    public void Dispose()
    {
        try { Directory.Delete(_tmp, true); } catch { }
    }

    static Func<uint, bool> IsItem => Fixtures.ItemIds().Contains;
    static string Refused(Action edit) => Assert.Throws<EditRejectedException>(edit).Message;

    /// <summary>character2 with the wand at its 5 enhancements, so its slot is open.</summary>
    (SaveSession Session, InventoryEditor Editor) Start(bool open = true)
    {
        var s = SaveSession.Open(Path.Combine(_tmp, "character2.ksd"), IsItem);
        var e = new InventoryEditor(s, _items);
        var wand = e.At(Wand)!;
        wand.Rarity = ((byte)Rarity.Legendary, (byte)(open ? 5 : 3));
        wand.Gem = (0, 0);
        return (s, e);
    }

    [Fact]
    public void A_gem_goes_into_an_open_slot_and_is_written()
    {
        var (s, e) = Start();
        e.SetGem(Wand, GemOfBurning, 12);

        var back = PlayerCharacter.Parse(s.Player.ToBytes(), IsItem, 5).Container(ContainerKind.Inventory)!.Records.Single(r => r.Slot == 16);
        Assert.Equal((GemOfBurning, (byte)12), back.Gem);
        Assert.Equal(1, s.ChangeCount);
    }

    [Fact]
    public void A_gem_can_be_replaced_levelled_and_removed()
    {
        var (_, e) = Start();
        e.SetGem(Wand, GemOfBurning, 12);
        e.SetGem(Wand, GemOfSkulls, 12);
        e.SetGem(Wand, GemOfSkulls, 55);
        Assert.Equal((GemOfSkulls, (byte)55), e.At(Wand)!.Gem);
        e.RemoveGem(Wand);
        Assert.Equal((0u, (byte)0), e.At(Wand)!.Gem);                       // the slot stays, empty
        Assert.Equal("Scorching Wand has no gem in it.", Refused(() => e.RemoveGem(Wand)));
    }

    [Fact]
    public void Gem_edits_that_dont_fit_are_refused_and_change_nothing()
    {
        var (s, e) = Start();
        Assert.Equal("The level must be between 1 and 55.", Refused(() => e.SetGem(Wand, GemOfBurning, 56)));
        Assert.Equal("The level must be between 1 and 55.", Refused(() => e.SetGem(Wand, GemOfBurning, 0)));
        Assert.Equal("Only weapon gems go into a gem slot.", Refused(() => e.SetGem(Wand, CopperOre, 1)));
        Assert.Equal("Only weapon gems go into a gem slot.", Refused(() => e.SetGem(Wand, 0xdeadbeef, 1)));
        Assert.Equal("Fireball I has no gem slot.", Refused(() => e.SetGem(Fireball, GemOfBurning, 1)));
        e.At(Wand)!.Gem = null;
        Assert.Equal("Scorching Wand has no gem slot.", Refused(() => e.SetGem(Wand, GemOfBurning, 1)));
        Assert.Equal(0, s.ChangeCount);
    }

    // "Fully upgrade the weapon to unlock the Gem Slot."
    [Fact]
    public void The_slot_opens_with_every_enhancement_the_rarity_allows()
    {
        var (_, e) = Start(open: false);
        Assert.Equal("The gem slot opens at 5 of 5 enhancements.", Refused(() => e.SetGem(Wand, GemOfBurning, 5)));
        e.SetRarity(Wand, Rarity.Rare);                                     // 3 of 3
        e.SetGem(Wand, GemOfBurning, 5);

        e.SetEnhancements(Wand, 2);
        Assert.Equal((GemOfBurning, (byte)5), e.At(Wand)!.Gem);             // kept, though the slot is closed
        Assert.Equal("The gem slot opens at 3 of 3 enhancements.", Refused(() => e.SetGem(Wand, GemOfBurning, 6)));
        e.RemoveGem(Wand);                                                  // always possible
    }

    // A gem the game data doesn't know (a newer game) keeps its id; only its level can change.
    [Fact]
    public void An_unknown_gem_can_be_levelled()
    {
        var (_, e) = Start();
        e.At(Wand)!.Gem = (0xdeadbeef, 5);
        e.SetGem(Wand, 0xdeadbeef, 6);
        Assert.Equal((0xdeadbeef, (byte)6), e.At(Wand)!.Gem);
        Assert.Equal("Already level 6", Refused(() => e.SetGem(Wand, 0xdeadbeef, 6)));
    }

    // The game writes loose gems with flags 01, a level only. A gem an older editor added without one isn't copied.
    [Fact]
    public void A_new_loose_gem_gets_a_level()
    {
        var pc = SaveSession.Open(Path.Combine(_tmp, "character2.ksd"), IsItem).Player;
        var gem = NewItemFields.Create(_items.Find(GemOfBurning)!, 0, 1, null, null, pc, _items);
        Assert.Equal((0x01, (byte?)7), (gem.Flags, gem.Level));              // the character's level

        pc.Container(ContainerKind.Inventory)!.Records.Single(r => r.Slot == 30).ItemId = GemOfBurning;   // flags 00
        Assert.Equal(0x01, NewItemFields.Create(_items.Find(GemOfBurning)!, 0, 1, 12, null, pc, _items).Flags);
    }
}
