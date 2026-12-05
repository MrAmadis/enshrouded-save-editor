using System.Buffers.Binary;
using System.Text;
using EnshroudedSaveEditor.Core.Container;
using ZstdSharp;

namespace EnshroudedSaveEditor.Tests;

/// <summary>
/// A small character save built in code, so tests can run without anyone's real saves. It has the shape of a save from
/// the game's December 2026 build (character_data 4, player_character 6) and uses item ids from the bundled reference
/// data, so the editor recognises its items. Its contents are fixed: tests may rely on every value listed here.
/// <list type="bullet">
/// <item>Character: <see cref="Name"/>, slot 0, level <see cref="Level"/>, <see cref="Xp"/> XP, no skills.</item>
/// <item>Equipped: <see cref="AlchemistHat"/> in position 5 (helmet) with a level and rarity, <see cref="SmallBackpack"/>
/// in position 15 (2 rows, so 16 Extra slots).</item>
/// <item>Inventory: <see cref="CopperOre"/> ×37 in slot 3, <see cref="WolfsSnarlLongbow"/> in slot 5 with every gear field
/// (level, durability, rarity, gem socket), a ghost (an empty remembered Copper Ore stack) in slot 7, and <see cref="FireballI"/> ×87
/// in slot 16 (action bar key 1). Slots 0–2 are free. Extra: empty.</item>
/// </list>
/// </summary>
public static class SyntheticSave
{
    public const string Name = "Test Hero";
    public const uint Level = 10;
    public const uint Xp = 1000;

    public const uint AlchemistHat = 0xe5a9ac59;        // Equipment/Helmet
    public const uint SmallBackpack = 0xde38058e;       // Backpack_T1_NEW, 2 rows
    public const uint CopperOre = 0x2b9d5b6f;           // Materials, max 250
    public const uint WolfsSnarlLongbow = 0x29433573;   // Weapons/RangedBow, levels 1–50
    public const uint FireballI = 0xe988b200;           // Ammunition, max 500

    /// <summary>The longbow's fields, as written.</summary>
    public const byte BowLevel = 20;
    public static readonly (uint Current, uint Max) BowDurability = (300, 400);
    public static readonly (byte Rarity, byte Extra) BowRarity = (3, 3);

    /// <summary>
    /// The whole <c>.ksd</c> file. With <paramref name="inPlaceOnly"/> the tail's first byte is changed, so the strict
    /// inventory layout isn't recognised and only same-size edits are allowed (<c>InventoryStatus.InPlaceOnly</c>).
    /// </summary>
    public static byte[] Build(bool inPlaceOnly = false)
    {
        var sections = new (string Name, byte TypeId, uint DataVersion, byte[] Data)[]
        {
            ("character_data", 10, 4, CharacterData()),
            ("player_character", 9, 6, PlayerCharacter(inPlaceOnly)),
            ("player_knowledge", 15, 100, [100, 0, 0, 0, 0, 0, 0, 0]),
        };
        var blocks = sections.Select(s => Block(s.TypeId, s.DataVersion, s.Data)).ToList();
        var names = sections.Select(s => Encoding.UTF8.GetBytes(s.Name)).ToList();

        const int header = 48, entry = 20;
        var blocksEnd = header + blocks.Sum(b => b.Length);
        var tableAt = (blocksEnd + 15) & ~15;
        var total = tableAt + blocks.Count * entry + names.Sum(n => n.Length);
        var o = new byte[total];

        "SV2C"u8.CopyTo(o);
        BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(4), 2);           // container version
        BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(6), header);
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(8), (uint)total);
        Enumerable.Range(1, 16).Select(i => (byte)i).ToArray().CopyTo(o, 12);  // file GUID
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(28), 100);         // revision
        BinaryPrimitives.WriteUInt64LittleEndian(o.AsSpan(32), 1_796_000_000); // saved at (late November 2026)
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(0x28), (uint)(tableAt - 0x28));
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(0x2C), (uint)blocks.Count);

        var blockAt = header;
        var nameAt = tableAt + blocks.Count * entry;
        for (var i = 0; i < blocks.Count; i++)
        {
            blocks[i].CopyTo(o, blockAt);
            var at = tableAt + i * entry;
            BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at), (uint)(nameAt - at));
            BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at + 4), (uint)names[i].Length);
            BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at + 8), (uint)blockAt);
            BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at + 12), (uint)blocks[i].Length);
            BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at + 16), KsdChecksum.Compute(blocks[i]));
            names[i].CopyTo(o, nameAt);
            blockAt += blocks[i].Length;
            nameAt += names[i].Length;
        }
        return o;
    }

    /// <summary>Writes the save as <c>character0.ksd</c> into <paramref name="folder"/> (created if needed) and returns its path.</summary>
    public static string WriteTo(string folder, bool inPlaceOnly = false)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "character0.ksd");
        File.WriteAllBytes(path, Build(inPlaceOnly));
        return path;
    }

    /// <summary><c>[tag S2BH][u32 block version 2][u8 type][u8 zstd 1][u32 data version]</c>, then the zstd frame.</summary>
    static byte[] Block(byte typeId, uint dataVersion, byte[] data)
    {
        using var c = new Compressor(3);
        var body = c.Wrap(data).ToArray();
        var b = new byte[14 + body.Length];
        "S2BH"u8.CopyTo(b);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 2);
        b[8] = typeId;
        b[9] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(10), dataVersion);
        body.CopyTo(b, 14);
        return b;
    }

    /// <summary>Slot, Steam storage tag, name, GUID, then an opaque rest.</summary>
    static byte[] CharacterData()
    {
        var o = new Writer();
        o.U8(0);
        o.Bytes(0x93, 0x7B, 0x40, 0xB6);
        var name = Encoding.UTF8.GetBytes(Name);
        o.U32((uint)name.Length);
        o.Bytes(name);
        o.Bytes(Enumerable.Range(0x40, 16).Select(i => (byte)i).ToArray());
        o.U32(0);
        return o.ToArray();
    }

    /// <summary>The layout in docs/research/player-character.md §1 and §7.</summary>
    static byte[] PlayerCharacter(bool inPlaceOnly)
    {
        var o = new Writer();
        o.Bytes(new byte[58]);                              // appearance header (its floats 0.0)
        o.U32(Level); o.U32(Xp);
        o.U32(0);                                           // no skills

        o.U32(1);                                           // one status entry: mask 0c (f32 1.0, u8 7), 27 bytes
        o.U32(0x89cb0b34); o.Bytes(new byte[16]); o.U16(0x000c); o.U32(0x3f800000); o.U8(7);

        o.U32(1u << 5 | 1u << 15);                          // Equipped: positions 5 and 15
        o.U8(0); o.U32(AlchemistHat); o.U16(1); o.U8(0x11); o.U8(10); o.U8(1); o.U8(1);   // level 10, Uncommon
        o.U8(1); o.U32(SmallBackpack); o.U16(1); o.U8(0);

        o.Bytes(0x05, 4, 0x02, 0);                          // inventory header: 4 Inventory, 0 Extra
        o.U8(3); o.U32(CopperOre); o.U16(37); o.U8(0);
        o.U8(5); o.U32(WolfsSnarlLongbow); o.U16(1); o.U8(0x33);
        o.U8(BowLevel); o.U32(BowDurability.Current); o.U32(BowDurability.Max); o.U8(BowRarity.Rarity); o.U8(BowRarity.Extra);
        o.U32(0); o.U8(0);                                  // empty gem socket
        o.U8(7); o.U32(CopperOre); o.U16(0); o.U8(0);       // ghost: a remembered empty Copper Ore stack
        o.U8(16); o.U32(FireballI); o.U16(87); o.U8(0);

        o.Bytes(inPlaceOnly ? (byte)0x09 : (byte)0x02, 0x00, 0x03, 0x00);   // 30-byte v6 tail
        o.Bytes(new byte[26]);
        return o.ToArray();
    }

    sealed class Writer
    {
        readonly List<byte> _b = [];
        public void U8(byte v) => _b.Add(v);
        public void U16(ushort v) { Span<byte> s = stackalloc byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(s, v); _b.AddRange(s); }
        public void U32(uint v) { Span<byte> s = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(s, v); _b.AddRange(s); }
        public void Bytes(params byte[] v) => _b.AddRange(v);
        public byte[] ToArray() => [.. _b];
    }
}
