using EnshroudedSaveEditor.Core.Editing;
using EnshroudedSaveEditor.Core.Files;
using EnshroudedSaveEditor.Core.Model;
using EnshroudedSaveEditor.Core.Records;
using EnshroudedSaveEditor.GameData;
using S = EnshroudedSaveEditor.Tests.SyntheticSave;

namespace EnshroudedSaveEditor.Tests;

/// <summary><see cref="InventoryEditor.Duplicate"/>, on the synthetic save (<see cref="SyntheticSave"/>).</summary>
public sealed class DuplicateTests : IDisposable
{
    sealed class NoGame : IProcessProbe
    {
        public bool IsGameRunning() => false;
        public bool IsSteamRunning() => false;
    }

    static readonly IItemCatalog Items = ReferenceGameData.Load().Items;
    static readonly Func<uint, bool> IsItem = id => Items.Find(id) is not null;

    readonly string _tmp = Path.Combine(Path.GetTempPath(), "enshrouded-duplicate-" + Guid.NewGuid().ToString("N"));
    string _path = "";

    public void Dispose()
    {
        try { Directory.Delete(_tmp, true); } catch (IOException) { }
    }

    SaveSession Open(bool inPlaceOnly = false)
    {
        if (_path.Length == 0) _path = S.WriteTo(_tmp, inPlaceOnly);
        return SaveSession.Open(_path, IsItem);
    }

    static ItemRef Inv(byte slot) => new(ContainerKind.Inventory, slot);
    static ItemRef Eq(byte position) => new(ContainerKind.Equipped, position);
    static ItemRef Extra(byte slot) => new(ContainerKind.Extra, slot);

    static byte[] Encoded(ItemRecord r)
    {
        var b = new byte[r.EncodedLength];
        r.WriteTo(b);
        return b;
    }

    /// <summary>The record's bytes after its slot byte, to compare a copy with its source.</summary>
    static byte[] Content(ItemRecord r) => Encoded(r)[1..];

    [Fact]
    public void A_stack_is_copied_into_the_first_free_slot_with_its_count()
    {
        var s = Open(); var e = new InventoryEditor(s, Items);
        Assert.Equal(Inv(0), e.Duplicate(Inv(3)));
        Assert.Equal((S.CopperOre, 37), (e.At(Inv(0))!.ItemId, (int)e.At(Inv(0))!.Count));
        Assert.Equal(37, e.At(Inv(3))!.Count);
        Assert.Equal(1, s.ChangeCount);
    }

    [Fact]
    public void Gear_is_copied_with_every_field()
    {
        var s = Open(); var e = new InventoryEditor(s, Items);
        var to = e.Duplicate(Inv(5));
        var (copy, bow) = (e.At(to)!, e.At(Inv(5))!);
        Assert.Equal(0x33, copy.Flags);
        Assert.Equal(Content(bow), Content(copy));
    }

    [Fact]
    public void Each_copy_takes_the_next_free_slot()
    {
        var e = new InventoryEditor(Open(), Items);
        Assert.Equal([Inv(0), Inv(1), Inv(2), Inv(4)], Enumerable.Range(0, 4).Select(_ => e.Duplicate(Inv(3))));
    }

    [Fact]
    public void A_ghost_slot_counts_as_free_and_is_replaced()
    {
        var s = Open(); var e = new InventoryEditor(s, Items);
        foreach (var _ in Enumerable.Range(0, 5)) e.Duplicate(Inv(3));             // fills 0, 1, 2, 4, 6
        Assert.Equal(Inv(7), e.Duplicate(Inv(3)));
        var inSlot7 = s.Player.Container(ContainerKind.Inventory)!.Records.Where(r => r.Slot == 7).ToList();
        Assert.Equal(37, Assert.Single(inSlot7).Count);
    }

    [Fact]
    public void Equipped_gear_is_copied_into_the_backpack_and_stays_on()
    {
        var e = new InventoryEditor(Open(), Items);
        Assert.Equal(Inv(0), e.Duplicate(Eq(5)));
        Assert.Equal(S.AlchemistHat, e.At(Inv(0))!.ItemId);
        Assert.Equal(Content(e.At(Eq(5))!), Content(e.At(Inv(0))!));
    }

    [Fact]
    public void Copies_fill_the_backpack_then_its_extension_then_there_is_no_room()
    {
        var e = new InventoryEditor(Open(), Items);
        var free = InventoryLayout.BackpackGrid(e.ExtraCapacity).Count(r => e.At(r) is null);
        var copies = Enumerable.Range(0, free).Select(_ => e.Duplicate(Inv(3))).ToList();
        Assert.Equal(Extra(15), copies[^1]);
        Assert.Equal(InventoryEditor.NoRoom, Assert.Throws<EditRejectedException>(() => e.Duplicate(Inv(3))).Message);
    }

    [Fact]
    public void Empty_and_ghost_slots_cant_be_duplicated()
    {
        var s = Open(); var e = new InventoryEditor(s, Items);
        Assert.Throws<EditRejectedException>(() => e.Duplicate(Inv(0)));
        Assert.Throws<EditRejectedException>(() => e.Duplicate(Inv(7)));
        Assert.Equal(0, s.ChangeCount);
    }

    [Fact]
    public void An_inventory_that_isnt_fully_read_cant_duplicate()
    {
        var s = Open(inPlaceOnly: true); var e = new InventoryEditor(s, Items);
        Assert.Equal(InventoryEditor.NeedsFull, Assert.Throws<EditRejectedException>(() => e.Duplicate(Inv(3))).Message);
    }

    [Fact]
    public void Copies_save_and_read_back_as_exact_copies()
    {
        var s = Open(); var e = new InventoryEditor(s, Items);
        var stack = e.Duplicate(Inv(3));
        var bow = e.Duplicate(Inv(5));
        var hat = e.Duplicate(Eq(5));
        Assert.Equal(SaveResult.Saved, s.Save(new BackupService(Path.Combine(_tmp, "backups")), new NoGame()));

        var back = SaveSession.Open(_path, IsItem);
        Assert.Null(back.ReadOnlyReason);
        Assert.Equal(InventoryStatus.Full, back.Player.InventoryStatus);
        var b = new InventoryEditor(back, Items);
        Assert.Equal(Content(b.At(Inv(3))!), Content(b.At(stack)!));
        Assert.Equal(Content(b.At(Inv(5))!), Content(b.At(bow)!));
        Assert.Equal(Content(b.At(Eq(5))!), Content(b.At(hat)!));
    }
}
