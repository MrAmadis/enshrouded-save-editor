using System.Buffers.Binary;
using EnshroudedSaveEditor.Core.Files;
using EnshroudedSaveEditor.Core.Records;

namespace EnshroudedSaveEditor.Tests;

/// <summary>
/// player_character v6 (the game's December 2026 patch), on payloads built here so no save fixture is needed. The
/// shape follows real v6 saves (docs/research/player-character.md §7): a 30-byte tail, and a status entry with
/// field-mask bit 0 (1 byte).
/// </summary>
public class PlayerCharacterV6Tests
{
    const uint Backpack = 0xfc3d5c4c;
    const uint CopperOre = 0x2b9d5b6f;

    /// <summary>A minimal strict-layout payload: one skill, one status entry, one Equipped and one Inventory record.</summary>
    static byte[] Build(int tailLength, ushort statusMask = 0x000d)
    {
        var o = new List<byte>(new byte[PlayerCharacter.LevelOffset]);
        void U16(ushort v) { var b = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, v); o.AddRange(b); }
        void U32(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); o.AddRange(b); }
        void Rec(byte slot, uint id, ushort count) { o.Add(slot); U32(id); U16(count); o.Add(0); }

        U32(10); U32(1000);                         // level, XP
        U32(1); U32(0x1f0e1d2c); o.Add(1);          // one skill, rank 1

        U32(1);                                     // one status entry
        U32(0x1b940242); o.AddRange(new byte[16]); U16(statusMask);
        if ((statusMask & 0x01) != 0) o.Add(0x12);  // bit 0: 1 byte
        if ((statusMask & 0x04) != 0) U32(0x3f800000);
        if ((statusMask & 0x08) != 0) o.Add(0x07);

        U32(0x0000_8000);                           // Equipped mask: the backpack position only
        Rec(0, Backpack, 1);
        o.AddRange([0x05, 1, 0x02, 0]);             // inventory header: 1 Inventory, 0 Extra
        Rec(3, CopperOre, 5);

        var tail = new byte[tailLength];
        tail[2] = 3;                                // 02 00 03 00 …
        tail[0] = 2;
        o.AddRange(tail);
        return o.ToArray();
    }

    [Fact]
    public void V6_tail_is_fully_recognised_and_round_trips()
    {
        var data = Build(30);
        var pc = PlayerCharacter.Parse(data, _ => true);
        Assert.Equal(InventoryStatus.Full, pc.InventoryStatus);
        Assert.Equal((10u, 1000u), (pc.Level, pc.Xp));
        Assert.Equal(Backpack, Assert.Single(pc.Container(ContainerKind.Equipped)!.Records).ItemId);
        Assert.Equal(data, pc.ToBytes());
    }

    [Fact]
    public void V5_tail_is_still_recognised()
    {
        var data = Build(22, statusMask: 0x000c);
        var pc = PlayerCharacter.Parse(data, _ => true);
        Assert.Equal(InventoryStatus.Full, pc.InventoryStatus);
        Assert.Equal(data, pc.ToBytes());
    }

    [Theory, InlineData(21), InlineData(26), InlineData(31)]
    public void Other_tail_lengths_are_not_the_strict_layout(int tailLength) =>
        Assert.NotEqual(InventoryStatus.Full, PlayerCharacter.Parse(Build(tailLength), _ => true).InventoryStatus);

    [Fact]
    public void Status_field_bit_0_is_one_byte()
    {
        // Mask 0d (bits 0, 2, 3) as in a real v6 save: if bit 0 were any size but 1, the tail wouldn't land at 30 bytes.
        Assert.Equal(InventoryStatus.Full, PlayerCharacter.Parse(Build(30, statusMask: 0x000d), _ => true).InventoryStatus);
    }

    [Fact]
    public void V6_inventory_edits_write_back_and_keep_the_tail()
    {
        var data = Build(30);
        var pc = PlayerCharacter.Parse(data, _ => true);
        var inv = pc.Container(ContainerKind.Inventory)!.Records;
        inv[0].Count = 99;
        inv.Add(new ItemRecord(7, CopperOre, 1));
        pc.Level = 25;

        var bytes = pc.ToBytes();
        var re = PlayerCharacter.Parse(bytes, _ => true);
        Assert.Equal(InventoryStatus.Full, re.InventoryStatus);
        Assert.Equal(25u, re.Level);
        Assert.Equal(new[] { (3, 99), (7, 1) }, re.Container(ContainerKind.Inventory)!.Records.Select(r => ((int)r.Slot, (int)r.Count)));
        Assert.Equal(data[^30..], bytes[^30..]);
    }

    [Theory, InlineData("character_data", 3u), InlineData("character_data", 4u), InlineData("player_character", 5u), InlineData("player_character", 6u)]
    public void December_2026_section_versions_are_supported(string section, uint version) =>
        Assert.True(SupportedVersions.IsSupported(section, version));

    [Theory, InlineData("character_data", 5u), InlineData("player_character", 7u)]
    public void Later_section_versions_stay_unsupported(string section, uint version) =>
        Assert.False(SupportedVersions.IsSupported(section, version));
}
