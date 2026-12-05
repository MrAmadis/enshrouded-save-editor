using EnshroudedSaveEditor.Core.Container;
using EnshroudedSaveEditor.Core.Editing;
using EnshroudedSaveEditor.Core.Files;
using EnshroudedSaveEditor.Core.Model;
using EnshroudedSaveEditor.Core.Records;
using EnshroudedSaveEditor.GameData;

namespace EnshroudedSaveEditor.Tests;

/// <summary>
/// Checks that hold for any character save, run on the folder named by the <c>ENSHROUDED_SAVES</c> environment variable
/// (for example a Steam <c>remote</c> folder): every <c>characterN.ksd</c> and game backup of one in it or its
/// <c>backup</c> subfolder. Unlike the other tests they assert nothing about a particular character, so they can be run
/// on any game build's saves, such as after a patch. The saves are copied to a temp folder; the originals are only read.
/// Without the variable the theories run once and skip.
/// </summary>
public sealed class AnySaveFolderTests : IDisposable
{
    public const string Variable = "ENSHROUDED_SAVES";
    const string NoFolder = "(" + Variable + " not set)";

    sealed class NoGame : IProcessProbe
    {
        public bool IsGameRunning() => false;
        public bool IsSteamRunning() => false;
    }

    static readonly Func<uint, bool> AnyItem = static _ => true;

    readonly string _tmp = Path.Combine(Path.GetTempPath(), "enshrouded-any-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_tmp, true); } catch (IOException) { }
    }

    /// <summary>The saves in <see cref="Variable"/>'s folder, as paths relative to it.</summary>
    public static TheoryData<string> Saves()
    {
        var data = new TheoryData<string>();
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } root && Directory.Exists(root))
        {
            var files = Directory.EnumerateFiles(root, "character*.ksd")
                .Concat(Directory.Exists(Path.Combine(root, "backup"))
                    ? Directory.EnumerateFiles(Path.Combine(root, "backup"), "character*.ksd.backup-*")
                    : []);
            foreach (var f in files.Order(StringComparer.Ordinal))
                data.Add(Path.GetRelativePath(root, f).Replace('\\', '/'));
        }
        if (data.Count == 0) data.Add(NoFolder);
        return data;
    }

    /// <summary>Copies one save to the temp folder as <c>character0.ksd</c> (a name the game uses) and returns its path.</summary>
    string Copy(string relative)
    {
        if (relative == NoFolder) Assert.Skip($"Set {Variable} to a folder of character saves to run these tests.");
        var source = Path.Combine(Environment.GetEnvironmentVariable(Variable)!, relative);
        Directory.CreateDirectory(_tmp);
        var path = Path.Combine(_tmp, "character0.ksd");
        File.Copy(source, path);
        return path;
    }

    /// <summary>
    /// Game backups from a character's first minutes lack sections or records the editor needs; they open (or fail)
    /// as the editor reports them and aren't checked further.
    /// </summary>
    static void SkipUnlessPlayed(KsdFile file)
    {
        if (file.Find("character_data") is null || file.Find("player_character") is null)
            Assert.Skip("Not a played character: no character_data or player_character section.");
    }

    [Theory, MemberData(nameof(Saves))]
    public void Every_section_has_a_supported_version_and_a_valid_checksum(string save)
    {
        var file = KsdFile.Parse(File.ReadAllBytes(Copy(save)));
        Assert.Equal(SupportedVersions.Container, file.Version);
        Assert.All(file.Sections, s =>
        {
            Assert.True(SupportedVersions.IsSupported(s.Name, s.DataVersion), $"'{s.Name}' has data version {s.DataVersion}.");
            Assert.True(s.ChecksumValid, $"'{s.Name}' has a bad checksum.");
        });
    }

    [Theory, MemberData(nameof(Saves))]
    public void Every_save_opens_editable_and_writes_back_unchanged(string save)
    {
        var path = Copy(save);
        var file = KsdFile.Parse(File.ReadAllBytes(path));
        SkipUnlessPlayed(file);

        var s = SaveSession.Open(path, AnyItem);
        Assert.Null(s.ReadOnlyReason);
        Assert.Equal(file["character_data"].GetData(), s.Character.ToBytes());
        Assert.Equal(file["player_character"].GetData(), s.Player.ToBytes());
        Assert.Equal(file.ToBytes(), File.ReadAllBytes(path));
    }

    [Theory, MemberData(nameof(Saves))]
    public void An_edit_saves_verifies_and_reads_back(string save)
    {
        var path = Copy(save);
        SkipUnlessPlayed(KsdFile.Parse(File.ReadAllBytes(path)));
        var before = SaveSession.Open(path, AnyItem);
        var knowledge = before.Knowledge.ToBytes();
        var level = before.Player.Level == 200 ? 199u : before.Player.Level + 1;
        before.Player.Level = level;

        // On a fully read inventory, also change a stack: the record must be written back where it was found.
        ItemRecord? stack = before.Player.InventoryStatus == InventoryStatus.Full
            ? before.Player.Container(ContainerKind.Inventory)!.Records.FirstOrDefault(r => !r.IsGhost && r.Count is > 1 and < ushort.MaxValue)
            : null;
        if (stack is not null) stack.Count++;
        before.MarkChanged();

        Assert.Equal(SaveResult.Saved, before.Save(new BackupService(Path.Combine(_tmp, "backups")), new NoGame()));

        var file = KsdFile.Parse(File.ReadAllBytes(path));
        Assert.All(file.Sections, s => Assert.True(s.ChecksumValid, $"'{s.Name}' has a bad checksum after saving."));
        var after = SaveSession.Open(path, AnyItem);
        Assert.Null(after.ReadOnlyReason);
        Assert.Equal(level, after.Player.Level);
        Assert.Equal(before.Player.InventoryStatus, after.Player.InventoryStatus);
        Assert.Equal(knowledge, after.Knowledge.ToBytes());
        if (stack is not null)
            Assert.Equal(stack.Count, after.Player.Container(ContainerKind.Inventory)!.Records.Single(r => r.Slot == stack.Slot).Count);
    }

    [Theory, MemberData(nameof(Saves))]
    public void A_duplicated_item_saves_as_an_exact_copy(string save)
    {
        var path = Copy(save);
        SkipUnlessPlayed(KsdFile.Parse(File.ReadAllBytes(path)));
        var s = SaveSession.Open(path, AnyItem);
        if (s.Player.InventoryStatus != InventoryStatus.Full) Assert.Skip("Duplicating needs a fully read inventory.");
        var items = ReferenceGameData.Load().Items;
        var editor = new InventoryEditor(s, items);
        var source = s.Player.Container(ContainerKind.Inventory)!.Records
            .Concat(s.Player.Container(ContainerKind.Extra)!.Records)
            .Where(r => !r.IsGhost && items.Find(r.ItemId) is not { Category: ItemCategory.Customization })
            .MaxBy(r => System.Numerics.BitOperations.PopCount(r.Flags));   // the item with the most fields to copy
        if (source is null) Assert.Skip("No item in the backpack to duplicate.");
        var from = new ItemRef(s.Player.Containers.Single(c => c.Records.Contains(source)).Kind, source.Slot);
        if (InventoryLayout.BackpackGrid(editor.ExtraCapacity).All(r => editor.At(r) is not null)) Assert.Skip("The backpack is full.");

        var to = editor.Duplicate(from);
        Assert.Equal(SaveResult.Saved, s.Save(new BackupService(Path.Combine(_tmp, "backups")), new NoGame()));

        var after = new InventoryEditor(SaveSession.Open(path, AnyItem), items);
        var original = Encoded(source)[1..];                           // everything after the slot byte
        Assert.Equal(original, Encoded(after.At(to)!)[1..]);
        Assert.Equal(original, Encoded(after.At(from)!)[1..]);
    }

    static byte[] Encoded(ItemRecord r)
    {
        var b = new byte[r.EncodedLength];
        r.WriteTo(b);
        return b;
    }
}
