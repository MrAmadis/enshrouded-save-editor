using AngleSharp.Dom;
using Bunit;
using EnshroudedSaveEditor.Core.Container;
using EnshroudedSaveEditor.Core.Editing;
using EnshroudedSaveEditor.Core.Files;
using EnshroudedSaveEditor.Core.Records;
using EnshroudedSaveEditor.GameData;
using EnshroudedSaveEditor.UI.Screens;
using EnshroudedSaveEditor.UI.Services;
using EnshroudedSaveEditor.UI.Tabs;
using Microsoft.Extensions.DependencyInjection;

namespace EnshroudedSaveEditor.Tests;

/// <summary>Owner's rule: temp copies of the fixtures, a temp app data root and a fake process probe only.</summary>
public sealed class InventoryTabTests : IDisposable
{
    const uint CopperOre = 0x2b9d5b6f;            // Materials, max 250
    const uint BronzeKey = 0x7d95401f;            // max 5
    const uint RingOfHealth = 0xf29b7aa9;         // Equipment/Ring
    const uint LesserRingOfHealth = 0x3993797a;   // character2 Equipped position 10
    const uint AlchemistHat = 0xe5a9ac59;         // character2 Equipped position 5
    const string FitModule = "./_content/EnshroudedSaveEditor.UI/fit.js";

    readonly string _root = Fixtures.CopyToTemp();
    readonly string _appData = Path.Combine(Path.GetTempPath(), "enshrouded-appdata-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _dirs = [];
    readonly BunitContext _ctx = new();

    public void Dispose()
    {
        _ctx.Dispose();
        foreach (var d in _dirs.Append(_root).Append(_appData))
            try { Directory.Delete(d, true); } catch { }
    }

    // character2: Amadis level 7. The backpack (Inventory 0–15, 32–39, Extra 0–15) is empty; the action bar is full:
    // Scorching Wand at 16 (level 11, Legendary, 352/363), Health Potion ×9 of 20 at 22, Fireball I ×87 of 500 at 30.
    EditorService Start(int character = 2)
    {
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;                      // fit.js: no browser here
        var options = new EditorOptions([_root], _appData, new EditorServiceTests.FakeProbe(), null);
        var editor = new EditorService(options, new GameDataProvider(ReferenceGameData.Load), new IconService(options.IconCacheRoot));
        _ctx.Services.AddSingleton(editor);
        _ctx.Services.AddSingleton<IAssetUrls>(new FakeAssets());
        editor.Open(C(character));
        return editor;
    }

    string C(int n) => Path.Combine(_root, $"character{n}.ksd");
    static ItemRef Inv(byte slot) => new(ContainerKind.Inventory, slot);
    static ItemRef Eq(byte position) => new(ContainerKind.Equipped, position);
    static ItemRef Extra(byte slot) => new(ContainerKind.Extra, slot);
    static string Slot(ItemRef r) => $"[data-ref='{r.Kind}:{r.Slot}']";

    static IEnumerable<SlotView> AllSlots(SessionView v) => v.Equipped.Concat(v.Backpack).Concat(v.Hotbar).Concat(v.Overflow);
    static ItemView? ItemAt(SessionView v, ItemRef r) => AllSlots(v).Single(s => s.Ref == r).Item;

    static IElement Chip(IRenderedComponent<InventoryTab> cut, string label) =>
        cut.FindAll(".detail .stack .chip").Single(c => c.TextContent.Trim() == label);

    /// <summary>Changes the temp copy with Core directly, the way a game save would (its backups go to a temp folder).</summary>
    void Plant(string path, Action<SaveSession> change)
    {
        var s = SaveSession.Open(path, Fixtures.ItemIds().Contains);
        change(s);
        s.MarkChanged();
        var backups = Path.Combine(Path.GetTempPath(), "enshrouded-plant-" + Guid.NewGuid().ToString("N"));
        _dirs.Add(backups);
        Assert.Equal(SaveResult.Saved, s.Save(new BackupService(backups), new EditorServiceTests.FakeProbe()));
    }

    // Owner, 2026-10-26: the inventory scales to fill the window. fit.js does the measuring; the tab hands it the element
    // once, has it measure again after every render (selection, banners, a new backpack), and lets go when it closes.
    [Fact]
    public async Task The_inventory_is_fitted_to_the_window()
    {
        Start();
        var fit = _ctx.JSInterop.SetupModule(FitModule);
        fit.SetupVoid("attach", _ => true).SetVoidResult();
        fit.SetupVoid("update", _ => true).SetVoidResult();
        fit.SetupVoid("detach", _ => true).SetVoidResult();
        var cut = _ctx.Render<InventoryTab>();

        var attach = Assert.Single(fit.Invocations["attach"]);
        Assert.Equal("fill", attach.Arguments[1]);
        cut.Find(Slot(Inv(30))).Click();
        Assert.NotEmpty(fit.Invocations["update"]);
        await _ctx.DisposeComponentsAsync();
        Assert.Single(fit.Invocations["detach"]);
    }

    [Fact]
    public void Selecting_a_stack_shows_stepper_with_max()
    {
        Start();
        var cut = _ctx.Render<InventoryTab>();
        Assert.Empty(cut.FindAll(".detail .stack"));
        Assert.Contains("Select an item", cut.Find(".detail").TextContent);

        cut.Find(Slot(Inv(30))).Click();

        Assert.Contains("sel", cut.Find(Slot(Inv(30))).ClassList);
        Assert.Equal("Fireball I", cut.Find(".detail .name").TextContent.Trim());
        Assert.Equal("Ammunition · Common", cut.Find(".detail .sub").TextContent.Trim());
        Assert.Equal("Action bar · slot 15", cut.Find(".detail .where").TextContent.Trim());
        Assert.Equal("87", cut.Find(".detail .stack input").GetAttribute("value"));
        Assert.Contains("max 500", cut.Find(".detail .stack").TextContent);
        Assert.Equal(["1", "Half", "Max"], cut.FindAll(".detail .stack .chip").Select(c => c.TextContent.Trim()));
        Assert.Empty(cut.FindAll(".detail .level"));          // a stack has no level, rarity or durability
        Assert.Empty(cut.FindAll(".detail .rarity"));
        Assert.Empty(cut.FindAll(".detail .durability"));
        Assert.False(cut.Find("button.remove").HasAttribute("disabled"));
    }

    [Fact]
    public void Max_chip_sets_count_to_max_stack()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(30))).Click();

        Chip(cut, "Max").Click();

        Assert.Equal(500, ItemAt(editor.Current, Inv(30))!.Count);
        Assert.Equal(["Fireball I 87 → 500"], editor.Current.Pending);
        Assert.Equal("500", cut.Find(".detail .stack input").GetAttribute("value"));
        Assert.True(Chip(cut, "Max").HasAttribute("disabled"));       // already at the value: no "Already …" edit
        Assert.True(cut.Find(".detail .stack button.plus").HasAttribute("disabled"));
        Assert.Equal("500", cut.Find(Slot(Inv(30)) + " .n").TextContent.Trim());

        Chip(cut, "Half").Click();
        Assert.Equal(250, ItemAt(editor.Current, Inv(30))!.Count);
        Chip(cut, "1").Click();
        Assert.Equal(1, ItemAt(editor.Current, Inv(30))!.Count);
        Assert.True(Chip(cut, "1").HasAttribute("disabled"));
        Assert.True(cut.Find(".detail .stack button.minus").HasAttribute("disabled"));
        Assert.Equal(["Fireball I 87 → 1"], editor.Current.Pending);   // one edit, not three
    }

    [Fact]
    public void Half_rounds_up_and_typing_the_same_count_is_skipped()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(22))).Click();                                   // Health Potion ×9 of 20

        Assert.False(Chip(cut, "Half").HasAttribute("disabled"));
        cut.Find(".detail .stack input").Change("9");
        Assert.Empty(editor.Current.Pending);
        Assert.Empty(cut.FindAll(".banner"));

        Chip(cut, "Half").Click();
        Assert.Equal(10, ItemAt(editor.Current, Inv(22))!.Count);          // 20 / 2
        cut.Find(".detail .stack button.plus").Click();
        Assert.Equal(11, ItemAt(editor.Current, Inv(22))!.Count);

        var (_, key) = editor.AddItem(BronzeKey, 1, null, null, null);
        cut.Find(Slot(key)).Click();
        Chip(cut, "Half").Click();
        Assert.Equal(3, ItemAt(editor.Current, key)!.Count);               // ⌈5 / 2⌉
    }

    [Fact]
    public void Gear_shows_level_rarity_and_durability()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Inv(16))).Click();                                   // Scorching Wand, level 11, Legendary, 352/363

        Assert.Equal("Scorching Wand", cut.Find(".detail .name").TextContent.Trim());
        Assert.Empty(cut.FindAll(".detail .stack"));                       // gear doesn't stack
        Assert.Equal("11", cut.Find(".detail .level input").GetAttribute("value"));
        Assert.Contains("levels 6–55", cut.Find(".detail .level").TextContent);     // 1–50 plus its 5 enhancements
        Assert.Equal("Legendary", cut.Find(".detail .rarity select").GetAttribute("value"));
        var durability = cut.FindAll(".detail .durability input");
        Assert.Equal(["352", "363"], durability.Select(i => i.GetAttribute("value")));

        cut.Find(".detail .level button.plus").Click();
        cut.Find(".detail .rarity select").Change("Epic");
        cut.Find(".detail .rarity select").Change("Epic");                 // the same rarity again: skipped
        cut.FindAll(".detail .durability input")[0].Change("363");
        cut.FindAll(".detail .durability input")[1].Change("300");         // the current value follows a lower maximum

        Assert.Equal(
        [
            "Scorching Wand level 11 → 12",
            "Scorching Wand Legendary → Epic (enhancements 5 → 4)",
            "Scorching Wand durability 352/363 → 300/300",
        ], editor.Current.Pending);
        Assert.Empty(cut.FindAll(".banner"));
        cut.Find(".detail .level input").Change("55");
        Assert.Contains("Enter a number from 5 to 54", cut.Find(".detail .level").TextContent);
        cut.Find(".detail .level input").Change("54");
        Assert.True(cut.Find(".detail .level button.plus").HasAttribute("disabled"));
        Assert.Equal(54, ItemAt(editor.Current, Inv(16))!.Level);
    }

    // Owner, 2026-12-28: the upgrades that cost Runes, which the game calls enhancements.
    [Fact]
    public void Enhancements_are_set_up_to_the_rarity()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Inv(16))).Click();                                   // Scorching Wand, level 11, Legendary, 5 enhancements
        Assert.Equal("Enhancements", cut.Find(".detail .enhancements label").TextContent.Trim());
        Assert.Equal("5", cut.Find(".detail .enhancements input").GetAttribute("value"));
        Assert.True(cut.Find(".detail .enhancements button.plus").HasAttribute("disabled"));
        cut.Find(".detail .enhancements input").Change("2");
        Assert.Equal("8", cut.Find(".detail .level input").GetAttribute("value"));
        cut.Find(".detail .rarity select").Change("Rare");
        Assert.Contains("max 3", cut.Find(".detail .enhancements").TextContent);

        Assert.Equal(["Scorching Wand enhancements 5 → 2", "Scorching Wand Legendary → Rare"], editor.Current.Pending);

        cut.Find(Slot(Inv(30))).Click();                                   // Fireball I has none
        Assert.Empty(cut.FindAll(".detail .perk"));
        Assert.Empty(cut.FindAll(".detail .enhancements"));
    }

    // Owner, 2026-12-28: what the enhancements do, the active ones coloured and the others grey.
    [Fact]
    public void The_enhancements_are_listed_with_the_active_ones_marked()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(16))).Click();                                   // Scorching Wand, Legendary, 5 enhancements
        var perks = ReferenceGameData.Load().Items.Find(ItemAt(editor.Current, Inv(16))!.Id)!.Perks;

        Assert.Equal(perks.Select(p => p.Name), cut.FindAll(".detail .perk .perk-name").Select(e => e.TextContent.Trim()));
        Assert.Equal(perks.Where(p => p.Value.Length > 0).Select(p => p.Value), cut.FindAll(".detail .perk .perk-value").Select(e => e.TextContent.Trim()));
        Assert.Equal(5, cut.FindAll(".detail .perk.active").Count);

        cut.Find(".detail .enhancements input").Change("2");
        Assert.Equal([true, true, false, false, false], cut.FindAll(".detail .perk").Select(e => e.ClassList.Contains("active")));
        Assert.Empty(cut.FindAll(".detail .perk .needs"));
        cut.Find(".detail .rarity select").Change("Rare");                 // 3 fit: the last two need a higher rarity
        Assert.Equal(["Needs Epic rarity", "Needs Legendary rarity"], cut.FindAll(".detail .perk .needs").Select(e => e.TextContent.Trim()));
    }

    // Session B: the game sets a fixed-level item's level (base plus enhancements), so it is shown, not edited.
    [Fact]
    public void Fixed_level_gear_shows_its_level_read_only()
    {
        Start();
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Eq(5))).Click();                                     // Alchemist Apprentice Hat: level 10, base 5
        Assert.Empty(cut.FindAll(".detail .level input, .detail .level button"));
        Assert.Equal("10", cut.Find(".detail .level .value").TextContent.Trim());
        Assert.Contains("set by the game: base 5 plus enhancements", cut.Find(".detail .level").TextContent);
        Assert.NotNull(cut.Find(".detail .rarity select"));                // its rarity can still change

        cut.Find(Slot(Inv(20))).Click();                                   // Torch: level 1, base 1
        Assert.Equal("1", cut.Find(".detail .level .value").TextContent.Trim());
        Assert.Equal("set by the game", cut.Find(".detail .level .max").TextContent.Trim());
    }

    [Fact]
    public void Remove_from_backpack_removes_the_stack_and_clears_the_selection()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(30))).Click();

        cut.Find("button.remove").Click();

        Assert.Null(ItemAt(editor.Current, Inv(30)));
        Assert.Equal(["Removed Fireball I ×87"], editor.Current.Pending);
        Assert.Contains("Select an item", cut.Find(".detail").TextContent);
        Assert.Contains("addslot", cut.Find(Slot(Inv(30))).ClassList);
    }

    [Fact]
    public void Equipped_shows_16_positions_with_the_appearance_ones_apart()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();

        var equipped = cut.FindAll(".equipped [data-ref^='Equipped:']");
        Assert.Equal(16, equipped.Count);
        Assert.Equal(Enumerable.Range(0, 16).Select(i => $"Equipped:{i}").Order(), equipped.Select(e => e.GetAttribute("data-ref")!).Order());
        var appearance = cut.FindAll(".appearance [data-ref^='Equipped:']");
        Assert.Equal(["Equipped:0", "Equipped:1", "Equipped:2", "Equipped:3", "Equipped:4"], appearance.Select(e => e.GetAttribute("data-ref")));
        Assert.Contains("Appearance", cut.Find(".appearance").TextContent);
        Assert.Equal(InventoryLayout.EquipPositions.Select(p => (string?)p.Label),
            Enumerable.Range(0, 16).Select(i => cut.Find(Slot(Eq((byte)i))).GetAttribute("data-label")));
        Assert.Equal("pos://" + InventoryLayout.EquipPositions[0], cut.Find(Slot(Eq(0)) + " img").GetAttribute("src"));   // empty: the position glyph
        Assert.Contains("empty", cut.Find(Slot(Eq(0))).ClassList);
        Assert.Empty(cut.FindAll(".equipped .addslot"));                   // new items go into the backpack only

        Assert.Equal(AlchemistHat, editor.Current.Equipped[5].Item!.Id);
        cut.Find(Slot(Eq(5))).Click();
        Assert.Equal("Alchemist Apprentice Hat", cut.Find(".detail .name").TextContent.Trim());
        Assert.Equal("Equipped · Helmet", cut.Find(".detail .where").TextContent.Trim());
        Assert.Empty(cut.FindAll("button.remove"));                         // taking gear off isn't available
        Assert.Equal("10", cut.Find(".detail .level .value").TextContent.Trim());
    }

    [Fact]
    public void Backpack_grid_follows_the_view_order_with_a_plus_in_free_slots()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();

        var grid = cut.FindAll(".backpack .bag .slot");
        Assert.Equal(editor.Current.Backpack.Select(s => $"{s.Ref.Kind}:{s.Ref.Slot}"), grid.Select(e => e.GetAttribute("data-ref")));
        Assert.Equal(40, grid.Count);
        Assert.All(grid, e => Assert.Contains("addslot", e.ClassList));
        Assert.All(grid, e => Assert.Equal("+", e.TextContent.Trim()));
        Assert.Contains("0 / 40", cut.Find(".backpack .ph").TextContent);
        Assert.Equal("+ Add item", cut.Find("button.add-item").TextContent.Trim());
    }

    [Fact]
    public void Action_bar_rows_render_16_slots()
    {
        Start();
        var cut = _ctx.Render<InventoryTab>();

        Assert.Equal("Action bar", cut.Find(".action-bar h4").TextContent.Trim());
        var slots = cut.FindAll(".action-bar .slot");
        Assert.Equal(16, slots.Count);
        Assert.Equal(InventoryLayout.HotbarSlots.Select(s => $"Inventory:{s}"), slots.Select(e => e.GetAttribute("data-ref")));
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7", "8"], slots.Take(8).Select(e => e.QuerySelector(".k")!.TextContent.Trim()));
        Assert.All(slots.Skip(8), e => Assert.Null(e.QuerySelector(".k")));
        Assert.Equal(2, cut.FindAll(".action-bar .bag-grid").Count);       // two rows of 8
        Assert.Equal("87", cut.Find(Slot(Inv(30)) + " .n").TextContent.Trim());
        Assert.Contains("r1", cut.Find(Slot(Inv(30))).ClassList);          // Fireball I is Common
        Assert.Contains("r5", cut.Find(Slot(Inv(16))).ClassList);          // this Scorching Wand is Legendary
        Assert.Empty(cut.FindAll(Slot(Inv(16)) + " .n"));                  // gear: no count badge
    }

    [Fact]
    public void No_overflow_strip_when_nothing_is_outside_the_backpack()
    {
        Start();
        Assert.Empty(_ctx.Render<InventoryTab>().FindAll(".outside"));
    }

    [Fact]
    public void Overflow_record_planted_past_the_extension_can_be_moved_into_a_free_slot()
    {
        Plant(C(2), s => s.Player.Container(ContainerKind.Extra)!.Records.Add(new ItemRecord(20, CopperOre, 5)));
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();

        Assert.Contains("Outside the backpack", cut.Find(".outside").TextContent);
        var outside = Assert.Single(cut.FindAll(".outside .slot"));
        Assert.Equal("Extra:20", outside.GetAttribute("data-ref"));
        outside.Click();
        Assert.Equal("Outside the backpack", cut.Find(".detail .where").TextContent.Trim());

        cut.Find(Slot(Extra(20))).DragStart();
        cut.Find(Slot(Inv(3))).Drop();

        Assert.Empty(cut.FindAll(".outside"));
        Assert.Empty(editor.Current.Overflow);
        Assert.Equal((CopperOre, 5), (ItemAt(editor.Current, Inv(3))!.Id, ItemAt(editor.Current, Inv(3))!.Count));
        Assert.Equal(["Moved Copper Ore"], editor.Current.Pending);
        Assert.Contains("sel", cut.Find(Slot(Inv(3))).ClassList);            // the moved stack stays selected
    }

    [Fact]
    public void Dragging_within_the_backpack_moves_or_swaps()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Inv(30))).DragStart();
        cut.Find(Slot(Inv(35))).Drop();
        cut.Find(Slot(Inv(35))).DragStart();
        cut.Find(Slot(Inv(22))).Drop();

        Assert.Equal(["Moved Fireball I", "Swapped Fireball I and Health Potion"], editor.Current.Pending);
        Assert.Equal("Fireball I", ItemAt(editor.Current, Inv(22))!.Name);
        Assert.Equal("Health Potion", ItemAt(editor.Current, Inv(35))!.Name);
        Assert.Contains("sel", cut.Find(Slot(Inv(22))).ClassList);
        Assert.Equal("Fireball I", cut.Find(".detail .name").TextContent.Trim());
    }

    [Fact]
    public void Dragging_a_ring_onto_an_equipped_ring_swaps_them()
    {
        var editor = Start();
        editor.AddItem(RingOfHealth, 1, null, null, Inv(35));
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Inv(35))).DragStart();
        cut.Find(Slot(Eq(10))).Drop();

        Assert.Equal(RingOfHealth, editor.Current.Equipped[10].Item!.Id);
        Assert.Equal(LesserRingOfHealth, ItemAt(editor.Current, Inv(35))!.Id);
        Assert.Equal("Swapped Ring of Health and Lesser Ring of Health", editor.Current.Pending[^1]);
        Assert.Empty(cut.FindAll(".banner"));
        Assert.Contains("sel", cut.Find(Slot(Eq(10))).ClassList);
        Assert.Equal("Equipped · Ring", cut.Find(".detail .where").TextContent.Trim());
    }

    // Owner, 2026-10-27: dragging gear into a free slot takes it off, and into an empty position it fits puts it on.
    [Fact]
    public void Dragging_gear_off_and_back_on()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Eq(5))).DragStart();
        cut.Find(Slot(Inv(0))).Drop();

        Assert.Null(editor.Current.Equipped[5].Item);
        Assert.Equal(AlchemistHat, ItemAt(editor.Current, Inv(0))!.Id);
        Assert.Equal("Unequipped Alchemist Apprentice Hat", editor.Current.Pending[^1]);
        Assert.Contains("sel", cut.Find(Slot(Inv(0))).ClassList);

        cut.Find(Slot(Inv(0))).DragStart();
        cut.Find(Slot(Eq(5))).Drop();

        Assert.Equal(AlchemistHat, editor.Current.Equipped[5].Item!.Id);
        Assert.Equal("Equipped Alchemist Apprentice Hat", editor.Current.Pending[^1]);
        Assert.Empty(cut.FindAll(".banner"));
    }

    [Fact]
    public void Dropping_what_does_not_fit_an_empty_position_shows_why()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Inv(30))).DragStart();
        cut.Find(Slot(Eq(0))).Drop();

        Assert.Contains("doesn't go in", cut.Find(".banner").TextContent);
        Assert.Empty(editor.Current.Pending);
        Assert.Equal("Fireball I", ItemAt(editor.Current, Inv(30))!.Name);
    }

    [Fact]
    public void The_selected_equipped_item_can_be_unequipped()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Eq(5))).Click();

        cut.Find("button.unequip").Click();

        Assert.Null(editor.Current.Equipped[5].Item);
        Assert.Equal(AlchemistHat, ItemAt(editor.Current, Inv(0))!.Id);
        Assert.Contains("sel", cut.Find(Slot(Inv(0))).ClassList);          // the selection follows the item
        Assert.Empty(cut.FindAll("button.unequip"));                         // it's in the backpack now
    }

    [Fact]
    public void Add_disabled_for_InPlaceOnly_character()
    {
        File.WriteAllBytes(C(2), Fixtures.InPlaceOnlyCharacter2());
        var editor = Start();
        Assert.Equal(InventoryStatus.InPlaceOnly, editor.Current.Inventory);
        var cut = _ctx.Render<InventoryTab>();

        Assert.Equal(InventoryEditor.NeedsFull, cut.Find(".banner").TextContent.Trim());
        Assert.True(cut.Find("button.add-item").HasAttribute("disabled"));
        Assert.Equal(InventoryEditor.NeedsFull, cut.Find("button.add-item").GetAttribute("title"));
        Assert.All(cut.FindAll(".addslot"), e => Assert.True(e.HasAttribute("disabled")));
        Assert.All(cut.FindAll(".slot"), e => Assert.NotEqual("true", e.GetAttribute("draggable")));

        cut.Find(Slot(Inv(30))).Click();
        Assert.True(cut.Find("button.remove").HasAttribute("disabled"));
        Chip(cut, "Max").Click();                                           // same-size edits still work
        Assert.Equal(["Fireball I 87 → 500"], editor.Current.Pending);
    }

    [Fact]
    public void A_full_character_can_drag_add_and_remove()
    {
        Start();
        var cut = _ctx.Render<InventoryTab>();

        Assert.Empty(cut.FindAll(".banner"));
        Assert.False(cut.Find("button.add-item").HasAttribute("disabled"));
        Assert.Equal("true", cut.Find(Slot(Inv(30))).GetAttribute("draggable"));
        Assert.Equal("true", cut.Find(Slot(Eq(5))).GetAttribute("draggable"));
        Assert.All(cut.FindAll(".addslot"), e => Assert.False(e.HasAttribute("disabled")));
    }

    [Fact]
    public void Unreadable_inventory_says_so()
    {
        var file = KsdFile.Parse(File.ReadAllBytes(C(2)));
        var raw = file["player_character"].GetData();
        var statusEnd = PlayerCharacter.LevelOffset + 12 + 5 * 30 + 4 + 27 + 30;   // as InventoryEditorTests.NotFound_inventory_rejects_every_edit
        file["player_character"].SetData(raw.AsSpan(0, statusEnd).ToArray().Concat(new byte[64]).ToArray());
        File.WriteAllBytes(C(2), file.ToBytes());
        var editor = Start();
        Assert.Equal(InventoryStatus.NotFound, editor.Current.Inventory);

        var cut = _ctx.Render<InventoryTab>();

        Assert.Equal("Inventory couldn't be read for this character.", cut.Find(".banner").TextContent.Trim());
        Assert.Empty(cut.FindAll(".slot"));
        Assert.Empty(cut.FindAll("button.add-item"));
    }

    [Fact]
    public void Read_only_session_disables_every_control()
    {
        File.WriteAllBytes(C(2), Fixtures.PatchBlock(File.ReadAllBytes(C(2)), "player_character", b => b[10] = 7));
        var editor = Start();
        Assert.True(editor.Current.ReadOnly);
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Inv(16))).Click();                                    // items can still be looked at

        Assert.Equal("Scorching Wand", cut.Find(".detail .name").TextContent.Trim());
        Assert.All(cut.FindAll(".detail input, .detail button, .detail select, button.add-item, .addslot"),
            e => Assert.True(e.HasAttribute("disabled")));
        Assert.All(cut.FindAll(".slot"), e => Assert.NotEqual("true", e.GetAttribute("draggable")));
    }

    [Fact]
    public void Empty_slot_plus_opens_add_item_for_that_slot()
    {
        Start(1);                                                           // character1: action bar slots 30 and 31 are free
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Inv(30))).Click();

        Assert.NotNull(cut.Find(".add-dialog"));
        Assert.Equal("Action bar · slot 15", cut.Find(".add-dialog .goes-to").TextContent.Trim());
        cut.Find(".add-dialog button.close").Click();
        Assert.Empty(cut.FindAll(".add-dialog"));

        cut.Find(Slot(Extra(1))).Click();
        Assert.Equal("Backpack · slot 26", cut.Find(".add-dialog .goes-to").TextContent.Trim());
    }

    [Fact]
    public void Unknown_items_show_their_id_and_one_of_them_is_not_a_stack()
    {
        Plant(C(1), s => s.Player.Container(ContainerKind.Equipped)!.Records.Single(r => r.Slot == 0).ItemId = 0xdeadbeef);
        Start(1);
        var cut = _ctx.Render<InventoryTab>();

        Assert.Empty(cut.FindAll(Slot(Eq(0)) + " .n"));
        cut.Find(Slot(Eq(0))).Click();
        Assert.Equal("Unknown item deadbeef", cut.Find(".detail .name").TextContent.Trim());
        Assert.Equal("Unknown", cut.Find(".detail .sub").TextContent.Trim());
        Assert.Empty(cut.FindAll(".detail .stack"));
        Assert.Equal("Equipped · Helmet appearance", cut.Find(".detail .where").TextContent.Trim());
    }

    [Fact]
    public void Editor_hosts_the_inventory_tab()
    {
        Start();
        var cut = _ctx.Render<Editor>();

        cut.FindAll("button.tab").Single(t => t.TextContent == "Inventory").Click();

        Assert.NotNull(cut.Find(".inventory"));
        cut.Find(Slot(Inv(30))).Click();
        Chip(cut.FindComponent<InventoryTab>(), "Max").Click();
        cut.Find("button.show-edits").Click();
        Assert.Contains("Fireball I 87 → 500", cut.Find(".pending .edits").TextContent);
        cut.Find(".pending button.undo").Click();                          // undo works from this tab too
        Assert.Equal("87", cut.Find(Slot(Inv(30)) + " .n").TextContent.Trim());
    }

    static string[] GemNames(IRenderedComponent<InventoryTab> cut) =>
        cut.FindAll(".gem-row b").Select(b => b.TextContent).ToArray();

    [Fact]
    public void A_gem_is_picked_levelled_and_removed_in_the_selected_panel()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(16))).Click();                                   // Scorching Wand, Legendary, 5 of 5, empty slot

        Assert.Equal("Choose a gem", cut.Find(".gem .change-gem").TextContent.Trim());
        cut.Find(".gem .change-gem").Click();
        Assert.Equal(29, GemNames(cut).Length);
        Assert.NotNull(cut.Find(".detail-body.picking > .fields"));        // hidden, keeping the panel's height
        cut.Find(".gem-picker input").Input("burning second");
        Assert.Contains("Gem of Burning", GemNames(cut));
        Assert.True(GemNames(cut).Length < 29);
        cut.Find(".gem-row[data-id='da5cbec2']").Click();

        Assert.Empty(cut.FindAll(".gem-picker"));
        Assert.Equal("Gem of Burning", cut.Find(".gem-in b").TextContent);
        Assert.Equal("7", cut.Find(".gem .stepper input").GetAttribute("value"));   // the character's level
        Assert.Contains("levels 1–55", cut.Find(".gem").TextContent);
        cut.Find(".gem .stepper input").Change("12");
        Assert.Equal(["Put Gem of Burning (level 12) in Scorching Wand"], editor.Current.Pending);

        cut.Find(".gem .change-gem").Click();
        Assert.Equal("true", cut.Find(".gem-row[data-id='da5cbec2']").GetAttribute("aria-pressed"));
        cut.Find(".gem-row[data-id='ea2b601d']").Click();                  // Gem of Skulls keeps the level
        Assert.Equal("12", cut.Find(".gem .stepper input").GetAttribute("value"));

        cut.Find(".gem .remove-gem").Click();
        Assert.Empty(cut.FindAll(".gem-in"));
    }

    [Fact]
    public void The_gem_list_closes_on_cancel_escape_and_another_item()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(16))).Click();

        cut.Find(".gem .change-gem").Click();
        cut.Find(".gem-picker .cancel").Click();
        Assert.Empty(cut.FindAll(".gem-picker"));

        cut.Find(".gem .change-gem").Click();
        cut.Find(".gem-picker input").Input("fire");
        cut.Find(".gem-picker").KeyDown("Escape");                         // the browser clears the search first
        Assert.NotEmpty(cut.FindAll(".gem-picker"));
        cut.Find(".gem-picker input").Input("");
        cut.Find(".gem-picker").KeyDown("Escape");
        Assert.Empty(cut.FindAll(".gem-picker"));

        cut.Find(".gem .change-gem").Click();
        cut.Find(Slot(Inv(30))).Click();
        cut.Find(Slot(Inv(16))).Click();
        Assert.Empty(cut.FindAll(".gem-picker"));
        Assert.Empty(editor.Current.Pending);
    }

    [Fact]
    public void A_closed_gem_slot_offers_the_enhancements_and_keeps_its_gem()
    {
        var editor = Start();
        editor.SetGem(Inv(16), 0xda5cbec2, 12);
        editor.SetEnhancements(Inv(16), 3);
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(16))).Click();

        Assert.Equal("Gem of Burning", cut.Find(".gem-in b").TextContent);
        Assert.Contains("needs 5 of 5 enhancements", cut.Find(".gem-closed").TextContent);
        Assert.True(cut.Find(".gem .change-gem").HasAttribute("disabled"));
        Assert.False(cut.Find(".gem .remove-gem").HasAttribute("disabled"));

        cut.Find(".gem .open-gem-slot").Click();
        Assert.Empty(cut.FindAll(".gem-closed"));
        Assert.Equal(5, ItemAt(editor.Current, Inv(16))!.Enhancements);
        Assert.False(cut.Find(".gem .change-gem").HasAttribute("disabled"));
    }

    [Fact]
    public void A_weapon_without_a_gem_slot_says_so()
    {
        Plant(C(2), s => s.Player.Container(ContainerKind.Inventory)!.Records.Single(r => r.Slot == 16).Gem = null);
        Start();
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Inv(16))).Click();
        Assert.Equal("This weapon has no gem slot.", cut.Find(".no-gem-slot").TextContent);
        Assert.Empty(cut.FindAll(".gem button"));
        cut.Find(Slot(Inv(30))).Click();                                   // ammunition: no gem field at all
        Assert.Empty(cut.FindAll(".gem"));
    }

    [Fact]
    public void An_unknown_gem_shows_its_id()
    {
        Plant(C(2), s => s.Player.Container(ContainerKind.Inventory)!.Records.Single(r => r.Slot == 16).Gem = (0xdeadbeef, 9));
        Start();
        var cut = _ctx.Render<InventoryTab>();

        cut.Find(Slot(Inv(16))).Click();
        Assert.Equal("Unknown gem deadbeef", cut.Find(".gem-in b").TextContent);
        cut.Find(".gem .stepper button.plus").Click();
        Assert.Equal("10", cut.Find(".gem .stepper input").GetAttribute("value"));
    }
}
