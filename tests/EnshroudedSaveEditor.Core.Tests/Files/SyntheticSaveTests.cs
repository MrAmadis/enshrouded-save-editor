using EnshroudedSaveEditor.Core.Container;
using EnshroudedSaveEditor.Core.Editing;
using EnshroudedSaveEditor.Core.Files;
using EnshroudedSaveEditor.Core.Records;
using EnshroudedSaveEditor.GameData;
using S = EnshroudedSaveEditor.Tests.SyntheticSave;

namespace EnshroudedSaveEditor.Tests;

/// <summary>The synthetic save is one the editor reads as a real one, with exactly the contents it documents.</summary>
public sealed class SyntheticSaveTests : IDisposable
{
    readonly string _tmp = Path.Combine(Path.GetTempPath(), "enshrouded-synthetic-" + Guid.NewGuid().ToString("N"));
    static readonly Func<uint, bool> IsItem = id => ReferenceGameData.Load().Items.Find(id) is not null;

    public void Dispose()
    {
        try { Directory.Delete(_tmp, true); } catch (IOException) { }
    }

    [Fact]
    public void The_container_is_valid_and_writes_back_byte_for_byte()
    {
        var bytes = S.Build();
        var file = KsdFile.Parse(bytes);
        Assert.Equal(SupportedVersions.Container, file.Version);
        Assert.Equal(["character_data", "player_character", "player_knowledge"], file.Sections.Select(s => s.Name));
        Assert.Equal([4u, 6u, 100u], file.Sections.Select(s => s.DataVersion));
        Assert.All(file.Sections, s => Assert.True(s.ChecksumValid));
        Assert.All(file.Sections, s => Assert.True(s.Compressed));
        Assert.Equal(bytes, file.ToBytes());
    }

    [Fact]
    public void The_locator_lists_it_as_an_editable_character()
    {
        S.WriteTo(_tmp);
        var c = Assert.Single(new SaveLocator().Scan(_tmp));
        Assert.Equal((CharacterStatus.Ok, S.Name, (int)S.Level, S.Xp, 0), (c.Status, c.Name, c.Level, c.Xp, c.SlotIndex));
    }

    [Fact]
    public void It_opens_editable_with_the_documented_contents()
    {
        var s = SaveSession.Open(S.WriteTo(_tmp), IsItem);
        Assert.Null(s.ReadOnlyReason);
        Assert.Equal(S.Name, s.Character.Name);
        Assert.Equal((S.Level, S.Xp), (s.Player.Level, s.Player.Xp));
        Assert.Empty(s.Player.Skills);
        Assert.Equal(InventoryStatus.Full, s.Player.InventoryStatus);

        var e = new InventoryEditor(s, ReferenceGameData.Load().Items);
        Assert.Equal(S.AlchemistHat, e.At(new(ContainerKind.Equipped, 5))!.ItemId);
        Assert.Equal(S.SmallBackpack, e.At(new(ContainerKind.Equipped, 15))!.ItemId);
        Assert.Equal(16, e.ExtraCapacity);
        Assert.Equal((S.CopperOre, 37), (e.At(Inv(3))!.ItemId, (int)e.At(Inv(3))!.Count));
        var bow = e.At(Inv(5))!;
        Assert.Equal((S.WolfsSnarlLongbow, (byte?)S.BowLevel, S.BowDurability, S.BowRarity, ((uint, byte)?)(0u, (byte)0)),
            (bow.ItemId, bow.Level, bow.Durability!.Value, bow.Rarity!.Value, bow.Gem));
        Assert.Null(e.At(Inv(7)));                                                     // the ghost counts as empty
        Assert.True(s.Player.Container(ContainerKind.Inventory)!.Records.Single(r => r.Slot == 7).IsGhost);
        Assert.Equal((S.FireballI, 87), (e.At(Inv(16))!.ItemId, (int)e.At(Inv(16))!.Count));
        Assert.All(new byte[] { 0, 1, 2 }, slot => Assert.Null(e.At(Inv(slot))));
        Assert.Empty(s.Player.Container(ContainerKind.Extra)!.Records);
    }

    [Fact]
    public void Its_records_write_back_unchanged()
    {
        var path = S.WriteTo(_tmp);
        var file = KsdFile.Parse(File.ReadAllBytes(path));
        var s = SaveSession.Open(path, IsItem);
        Assert.Equal(file["character_data"].GetData(), s.Character.ToBytes());
        Assert.Equal(file["player_character"].GetData(), s.Player.ToBytes());
        Assert.Equal(file["player_knowledge"].GetData(), s.Knowledge.ToBytes());
    }

    [Fact]
    public void The_in_place_only_variant_allows_only_same_size_edits()
    {
        var s = SaveSession.Open(S.WriteTo(_tmp, inPlaceOnly: true), IsItem);
        Assert.Null(s.ReadOnlyReason);
        Assert.Equal(InventoryStatus.InPlaceOnly, s.Player.InventoryStatus);
    }

    static ItemRef Inv(byte slot) => new(ContainerKind.Inventory, slot);
}
