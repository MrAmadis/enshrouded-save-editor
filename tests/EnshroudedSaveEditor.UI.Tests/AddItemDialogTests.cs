using System.Globalization;
using Bunit;
using EnshroudedSaveEditor.Core.Editing;
using EnshroudedSaveEditor.Core.Model;
using EnshroudedSaveEditor.Core.Records;
using EnshroudedSaveEditor.GameData;
using EnshroudedSaveEditor.UI.Services;
using EnshroudedSaveEditor.UI.Tabs;
using Microsoft.Extensions.DependencyInjection;

namespace EnshroudedSaveEditor.Tests;

/// <summary>Owner's rule: temp copies of the fixtures, a temp app data root and a fake process probe only.</summary>
public sealed class AddItemDialogTests : IDisposable
{
    const uint CopperOre = 0x2b9d5b6f;            // Materials, max 250
    const uint WolfsSnarlLongbow = 0x29433573;    // Weapons/RangedBow, levels 1–50
    const uint RingOfHealth = 0xf29b7aa9;         // Equipment/Ring, levels 10–10
    const uint Torch = 0xcf128197;                // Weapons; character2's own torch has a level and no rarity
    const uint WaterPouch = 0xe4831ad8;           // levels 0–0; character1's has a level field (flags 05)

    readonly string _root = Fixtures.CopyToTemp();
    readonly string _appData = Path.Combine(Path.GetTempPath(), "enshrouded-appdata-" + Guid.NewGuid().ToString("N"));
    readonly BunitContext _ctx = new();

    public void Dispose()
    {
        _ctx.Dispose();
        foreach (var d in new[] { _root, _appData })
            try { Directory.Delete(d, true); } catch { }
    }

    // character2: Amadis level 7, an empty backpack of 40 slots (Inventory 0–15, 32–39, Extra 0–15).
    EditorService Start(int character = 2)
    {
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;                      // fit.js: no browser here
        var options = new EditorOptions([_root], _appData, new EditorServiceTests.FakeProbe(), null);
        var editor = new EditorService(options, new GameDataProvider(ReferenceGameData.Load), new IconService(options.IconCacheRoot));
        _ctx.Services.AddSingleton(editor);
        _ctx.Services.AddSingleton<IAssetUrls>(new FakeAssets());
        editor.Open(Path.Combine(_root, $"character{character}.ksd"));
        return editor;
    }

    IRenderedComponent<InventoryTab> OpenDialog()
    {
        var cut = _ctx.Render<InventoryTab>();
        cut.Find("button.add-item").Click();
        Assert.NotNull(cut.Find(".add-dialog"));
        return cut;
    }

    static string Count(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
    static string Id(uint id) => id.ToString("x8", CultureInfo.InvariantCulture);
    static List<string> TileNames(IRenderedComponent<InventoryTab> cut) =>
        cut.FindAll(".add-dialog .tile .t b").Select(t => t.TextContent.Trim()).ToList();

    static void Search(IRenderedComponent<InventoryTab> cut, string text) => cut.Find(".add-dialog .search input").Input(text);

    [Fact]
    public void Add_dialog_filters_by_category_and_search()
    {
        var editor = Start();
        var catalog = editor.Catalog();
        var cut = OpenDialog();

        // All, then every category the catalog has, each with its count
        var cats = cut.FindAll(".add-dialog .cat:not(.subc)");
        Assert.Equal("All", cats[0].GetAttribute("data-category"));
        Assert.Equal(Count(catalog.Count), cats[0].QuerySelector(".count")!.TextContent.Trim());
        Assert.Contains("on", cats[0].ClassList);
        Assert.Equal(catalog.Select(c => c.Category.ToString()).Distinct().Order(), cats.Skip(1).Select(c => c.GetAttribute("data-category")!).Order());
        foreach (var cat in cats.Skip(1))
            Assert.Equal(Count(catalog.Count(c => c.Category.ToString() == cat.GetAttribute("data-category"))), cat.QuerySelector(".count")!.TextContent.Trim());
        Assert.Empty(cut.FindAll(".add-dialog .cat.subc"));
        Assert.Equal(120, cut.FindAll(".add-dialog .tile").Count);          // the list stops at 120 tiles
        Assert.Contains($"Showing 120 of {Count(catalog.Count)}", cut.Find(".add-dialog .list").TextContent);
        Assert.Equal("Search all items…", cut.Find(".add-dialog .search input").GetAttribute("placeholder"));

        // Weapons expand into weapon types
        cut.Find(".add-dialog [data-category='Weapons']").Click();
        var types = cut.FindAll(".add-dialog .cat.subc");
        Assert.Equal(catalog.Where(c => c.Category == ItemCategory.Weapons).Select(c => c.SubCategory).Distinct().Order(),
            types.Select(t => t.GetAttribute("data-sub")!).Order());
        var weaponIds = catalog.Where(c => c.Category == ItemCategory.Weapons).Select(c => Id(c.Id)).ToHashSet();
        Assert.All(cut.FindAll(".add-dialog .tile"), t => Assert.Contains(t.GetAttribute("data-id")!, weaponIds));
        Assert.Contains("Showing 120 of 528", cut.Find(".add-dialog .list").TextContent);
        var bows = cut.Find(".add-dialog [data-sub='RangedBow']");
        Assert.Equal(("Bows", "63"), (bows.QuerySelector(".label")!.TextContent.Trim(), bows.QuerySelector(".count")!.TextContent.Trim()));
        Assert.Equal("Other", cut.Find(".add-dialog [data-sub='']").QuerySelector(".label")!.TextContent.Trim());

        bows.Click();
        Assert.Contains("on", cut.Find(".add-dialog [data-sub='RangedBow']").ClassList);
        var names = TileNames(cut);
        Assert.Equal(63, names.Count);
        Assert.Contains("Wolf's Snarl Longbow", names);
        var bowIds = catalog.Where(c => c.SubCategory == "RangedBow").Select(c => Id(c.Id)).Order();
        Assert.Equal(bowIds, cut.FindAll(".add-dialog .tile").Select(t => t.GetAttribute("data-id")!).Order());
        Assert.Equal("Lv 1–50 · Common", cut.Find($".add-dialog .tile[data-id='{Id(WolfsSnarlLongbow)}'] small").TextContent.Trim());

        // Equipment expands into slots; the slotless ones show as Other
        cut.Find(".add-dialog [data-category='Equipment']").Click();
        Assert.Equal("Other", cut.Find(".add-dialog [data-sub='None']").QuerySelector(".label")!.TextContent.Trim());
        Assert.Equal("257", cut.Find(".add-dialog [data-sub='None']").QuerySelector(".count")!.TextContent.Trim());
        Assert.NotNull(cut.Find(".add-dialog [data-sub='Helmet']"));
        Assert.Empty(cut.FindAll(".add-dialog [data-sub='RangedBow']"));

        // The search covers every item, by name or internal name
        Search(cut, "copper ore");
        Assert.Equal(["Copper Ore"], TileNames(cut));
        Assert.Equal("Lv 13 · Common", cut.Find(".add-dialog .tile small").TextContent.Trim());
        Assert.Contains("on", cut.Find(".add-dialog [data-category='All']").ClassList);
        Search(cut, "limestone");
        Assert.Equal("Common", cut.Find(".add-dialog .tile[data-id='cd603dcd'] small").TextContent.Trim());   // no level range
        Search(cut, "weapon_t1_2h_bowepic_02");
        Assert.Equal(["Wolf's Snarl Longbow"], TileNames(cut));

        // Rarity chips filter by the base rarity, and a second click clears them
        Search(cut, "");
        cut.FindAll(".add-dialog .rarities .chip").Single(c => c.TextContent.Trim() == "Legendary").Click();
        Assert.All(cut.FindAll(".add-dialog .tile"), t => Assert.Equal("Legendary", t.GetAttribute("data-rarity")));
        Assert.NotEmpty(cut.FindAll(".add-dialog .tile"));
        cut.FindAll(".add-dialog .rarities .chip").Single(c => c.TextContent.Trim() == "Legendary").Click();
        Assert.Contains(cut.FindAll(".add-dialog .tile"), t => t.GetAttribute("data-rarity") != "Legendary");
    }

    // Owner, 2026-12-28: "emberguard armor" found nothing. The pieces are "Emberguard Chestplate" (Armor_T7_…), so no one
    // name holds the whole phrase: each word may match in either name, in any order.
    [Theory]
    [InlineData("guardian armor")]
    [InlineData("Armor  Guardian")]
    public void Search_matches_each_word_in_either_name(string query)
    {
        Start();
        var cut = OpenDialog();
        Search(cut, query);

        var names = TileNames(cut);
        Assert.Contains("Guardian Chestplate", names);
        Assert.Contains("Guardian Helmet", names);
        Assert.Contains("Guardian Boots", names);
        Assert.All(names, n => Assert.Contains("Guardian", n));
        Assert.DoesNotContain("Guardian Shield", names);                    // every word has to match
    }

    // Owner, 2026-12-28: the Archmage set showed "the same items twice". The game has a normal and a _Loot item of each
    // piece, alike in name, level, rarity and icon, so the loot one says so.
    [Fact]
    public void Loot_versions_are_tagged()
    {
        const uint boots = 0x74707c83, bootsLoot = 0x8243beb7;             // Archmage Boots, Lv 20 · Rare
        Start();
        var cut = OpenDialog();
        Search(cut, "archmage boots");
        Assert.Equal(["Archmage Boots", "Archmage Boots"], TileNames(cut));
        Assert.Equal("Loot", cut.Find($".add-dialog .tile[data-id='{Id(bootsLoot)}'] .tag-loot").TextContent.Trim());
        Assert.Empty(cut.FindAll($".add-dialog .tile[data-id='{Id(boots)}'] .tag-loot"));

        cut.Find($".add-dialog .tile[data-id='{Id(bootsLoot)}']").Click();
        Assert.Equal("Loot", cut.Find(".add-dialog .adding .tag-loot").TextContent.Trim());
        cut.Find($".add-dialog .tile[data-id='{Id(bootsLoot)}']").Click(); // a second click lets go of it
        cut.Find($".add-dialog .tile[data-id='{Id(boots)}']").Click();
        Assert.Empty(cut.FindAll(".add-dialog .adding .tag-loot"));

        Search(cut, "Quick Stack Station");                                // Prop_Storage_Loot_Drop_Station_…
        Assert.NotEmpty(cut.FindAll(".add-dialog .tile"));
        Assert.Empty(cut.FindAll(".add-dialog .tile .tag-loot"));
    }

    // Owner, 2026-12-28: both names count for all items, whatever their category.
    [Fact]
    public void Search_uses_both_names_in_every_category()
    {
        var catalog = Start().Catalog();
        var cut = OpenDialog();
        foreach (var item in catalog.GroupBy(c => c.Category).SelectMany(g => new[] { g.First(), g.Last() }))
            foreach (var query in new[] { item.InternalName, $"{item.Name} {item.InternalName}" })
            {
                Search(cut, query);
                Assert.Contains(Id(item.Id), cut.FindAll(".add-dialog .tile").Select(t => t.GetAttribute("data-id")));
            }
    }

    // Gems were added without a level, and called gear.
    [Fact]
    public void A_gem_is_added_at_a_chosen_level()
    {
        var editor = Start();
        var cut = OpenDialog();
        Search(cut, "gem of burning");
        Click(cut, 0xda5cbec2);

        Assert.Contains("gems don't stack", cut.Find(".add-dialog .how-many").TextContent);
        Assert.Contains("levels 1–55", cut.Find(".add-dialog .level").TextContent);
        cut.Find(".add-dialog .level input").Change("40");
        cut.Find(".add-dialog button.add").Click();

        Assert.Equal("40", cut.Find(".detail .level input").GetAttribute("value"));
    }

    // Owner, 2026-10-26: the Add item dialog scales with the window too (fit.js, "dialog": a share of the window).
    [Fact]
    public void The_dialog_is_fitted_to_the_window()
    {
        Start();
        var fit = _ctx.JSInterop.SetupModule("./_content/EnshroudedSaveEditor.UI/fit.js");
        fit.Mode = JSRuntimeMode.Loose;
        var cut = OpenDialog();

        Assert.Contains(fit.Invocations["attach"], i => (string?)i.Arguments[1] == "dialog");
        cut.Find(".add-dialog button.close").Click();
        Assert.Single(fit.Invocations["detach"]);                          // the dialog's; the inventory stays
    }

    [Fact]
    public void Customization_never_listed()
    {
        var editor = Start();
        var hair = ReferenceGameData.Load().Items.All.First(i => i.Category == ItemCategory.Customization);
        var cut = OpenDialog();

        Assert.Empty(cut.FindAll(".add-dialog [data-category='Customization']"));
        Assert.Equal(Count(editor.Catalog().Count), cut.Find(".add-dialog [data-category='All'] .count").TextContent.Trim());

        Search(cut, hair.Name);
        Assert.Empty(cut.FindAll(".add-dialog .tile"));
        Assert.Contains("No items match.", cut.Find(".add-dialog .list").TextContent);
        Search(cut, "VC_");
        Assert.Empty(cut.FindAll(".add-dialog .tile"));
    }

    [Fact]
    public void Adding_selects_the_new_stack()
    {
        var editor = Start();
        var cut = OpenDialog();
        Assert.Empty(cut.FindAll(".add-dialog .adding .name"));
        Assert.True(cut.Find(".add-dialog button.add").HasAttribute("disabled"));   // nothing picked yet

        Search(cut, "copper ore");
        cut.Find(".add-dialog .tile").Click();

        Assert.Contains("sel", cut.Find(".add-dialog .tile").ClassList);
        Assert.Equal("Copper Ore", cut.Find(".add-dialog .adding .name").TextContent.Trim());
        Assert.Equal("Materials · Common", cut.Find(".add-dialog .adding .sub").TextContent.Trim());
        Assert.Equal("1", cut.Find(".add-dialog .how-many input").GetAttribute("value"));
        Assert.Contains("max 250", cut.Find(".add-dialog .how-many").TextContent);
        Assert.Empty(cut.FindAll(".add-dialog .level"));                    // a stack gets no level or rarity
        Assert.Empty(cut.FindAll(".add-dialog .rarity"));
        Assert.Equal("Backpack · first empty slot (1)", cut.Find(".add-dialog .goes-to").TextContent.Trim());
        Assert.Equal("Add to backpack", cut.Find(".add-dialog button.add").TextContent.Trim());

        cut.Find(".add-dialog .how-many input").Change("10");
        cut.Find(".add-dialog button.add").Click();

        Assert.Empty(cut.FindAll(".add-dialog"));
        Assert.Equal(["Added Copper Ore ×10"], editor.Current.Pending);
        Assert.Contains("sel", cut.Find("[data-ref='Inventory:0']").ClassList);
        Assert.Equal("Copper Ore", cut.Find(".detail .name").TextContent.Trim());
        Assert.Equal("10", cut.Find(".detail .stack input").GetAttribute("value"));

        cut.FindAll(".detail .stack .chip").Single(c => c.TextContent.Trim() == "Max").Click();
        Assert.Equal(["Added Copper Ore ×10", "Copper Ore 10 → 250"], editor.Current.Pending);
    }

    [Fact]
    public void Gear_is_added_one_at_a_time_at_the_chosen_level_and_rarity()
    {
        var editor = Start();
        var cut = OpenDialog();
        cut.Find(".add-dialog [data-category='Weapons']").Click();
        cut.Find(".add-dialog [data-sub='RangedBow']").Click();

        cut.Find($".add-dialog .tile[data-id='{Id(WolfsSnarlLongbow)}']").Click();

        Assert.Equal("Bows · Common", cut.Find(".add-dialog .adding .sub").TextContent.Trim());
        Assert.Equal("1", cut.Find(".add-dialog .how-many input").GetAttribute("value"));
        Assert.All(cut.FindAll(".add-dialog .how-many input, .add-dialog .how-many button"), e => Assert.True(e.HasAttribute("disabled")));
        Assert.Contains("gear doesn't stack", cut.Find(".add-dialog .how-many").TextContent);
        Assert.Equal("7", cut.Find(".add-dialog .level input").GetAttribute("value"));   // the character's level, within 1–50
        Assert.Contains("levels 1–50", cut.Find(".add-dialog .level").TextContent);
        Assert.Equal("Common", cut.Find(".add-dialog .rarity select").GetAttribute("value"));
        Assert.Equal("Common (its usual)", cut.Find(".add-dialog .rarity option[value='Common']").TextContent.Trim());

        cut.Find(".add-dialog .level input").Change("51");
        Assert.Contains("Enter a number from 1 to 50", cut.Find(".add-dialog .level").TextContent);
        cut.Find(".add-dialog .level input").Change("20");
        cut.Find(".add-dialog .rarity select").Change("Legendary");
        cut.Find(".add-dialog button.add").Click();

        var added = editor.Current.Backpack[0];
        Assert.Equal((WolfsSnarlLongbow, 1, 20, Rarity.Legendary), (added.Item!.Id, added.Item.Count, added.Item.Level, added.Item.Rarity));
        Assert.Equal(["Added Wolf's Snarl Longbow"], editor.Current.Pending);
        Assert.Equal("Wolf's Snarl Longbow", cut.Find(".detail .name").TextContent.Trim());
        Assert.Equal("20", cut.Find(".detail .level input").GetAttribute("value"));
    }

    [Fact]
    public void Level_and_rarity_are_offered_only_where_the_new_record_has_them()
    {
        var editor = Start();
        var cut = OpenDialog();

        Search(cut, "Ring of Health");
        cut.Find($".add-dialog .tile[data-id='{Id(RingOfHealth)}']").Click();
        Assert.Equal("10", cut.Find(".add-dialog .level .value").TextContent.Trim());     // fixed at 10
        Assert.Equal("Uncommon", cut.Find(".add-dialog .rarity select").GetAttribute("value"));

        cut.Find($".add-dialog .tile[data-id='{Id(RingOfHealth)}']").Click();             // lets go of the ring

        Search(cut, "Tool_Torch01");
        cut.Find($".add-dialog .tile[data-id='{Id(Torch)}']").Click();
        Assert.Equal((1, false), editor.AddFields(Torch));
        Assert.Equal("1", cut.Find(".add-dialog .level .value").TextContent.Trim());      // fixed at 1
        Assert.Empty(cut.FindAll(".add-dialog .rarity"));

        cut.Find(".add-dialog button.add").Click();
        Assert.Equal((Torch, 1), (editor.Current.Backpack[0].Item!.Id, editor.Current.Backpack[0].Item!.Level));
    }

    // Session B: "Bow Of The Serpent" is five items, each of a fixed level the game enforces.
    [Fact]
    public void Fixed_level_variants_show_their_own_level_and_rarity_and_add_at_it()
    {
        var editor = Start();
        var cut = OpenDialog();
        Search(cut, "Bow Of The Serpent");

        Assert.Equal(["Lv 16 · Rare", "Lv 20 · Epic", "Lv 21 · Rare", "Lv 26 · Rare", "Lv 36 · Rare", "Lv 46 · Rare"],
            cut.FindAll(".add-dialog .tile small").Select(s => s.TextContent.Trim()).Order());

        cut.Find(".add-dialog .tile[data-id='1cf81b28']").Click();
        Assert.Equal("Bows · Rare", cut.Find(".add-dialog .adding .sub").TextContent.Trim());
        Assert.Empty(cut.FindAll(".add-dialog .level input, .add-dialog .level button"));
        Assert.Equal("21", cut.Find(".add-dialog .level .value").TextContent.Trim());
        Assert.Equal("set by the game", cut.Find(".add-dialog .level .max").TextContent.Trim());

        cut.Find(".add-dialog button.add").Click();
        Assert.Equal((0x1cf81b28u, 21), (editor.Current.Backpack[0].Item!.Id, editor.Current.Backpack[0].Item!.Level));
        Assert.Equal("21", cut.Find(".detail .level .value").TextContent.Trim());
    }

    // The dialog used to send a level of at least 1 for every item, so a 0–0 item got level 1 instead of its 0.
    [Fact]
    public void A_0_to_0_item_is_added_at_level_0()
    {
        var editor = Start(1);
        var cut = OpenDialog();
        Search(cut, "Water Pouch");
        cut.Find($".add-dialog .tile[data-id='{Id(WaterPouch)}']").Click();
        Assert.Equal("0", cut.Find(".add-dialog .level .value").TextContent.Trim());

        cut.Find(".add-dialog button.add").Click();
        var added = editor.Current.Backpack.Single(s => s.Ref == new ItemRef(ContainerKind.Extra, 1)).Item!;   // its first free slot
        Assert.Equal((WaterPouch, 0), (added.Id, added.Level));
    }

    [Fact]
    public void No_room_in_the_backpack_says_so_and_adds_nothing()
    {
        var editor = Start();
        for (var i = 0; i < editor.Current.Backpack.Count; i++)
            editor.AddItem(CopperOre, 1, null, null, null);
        var pending = editor.Current.Pending.Count;
        var cut = OpenDialog();

        Search(cut, "copper ore");
        cut.Find(".add-dialog .tile").Click();

        Assert.Equal("No room in the backpack", cut.Find(".add-dialog .goes-to").TextContent.Trim());
        Assert.True(cut.Find(".add-dialog button.add").HasAttribute("disabled"));
        Assert.Equal(pending, editor.Current.Pending.Count);
    }

    static void Click(IRenderedComponent<InventoryTab> cut, uint id) => cut.Find($".add-dialog .tile[data-id='{Id(id)}']").Click();

    // Owner, 2026-12-28: pick several items, give them all one rarity and add them together.
    [Fact]
    public void Several_items_are_added_together_at_one_rarity()
    {
        var editor = Start();
        var cut = OpenDialog();
        Search(cut, "copper ore");
        Click(cut, CopperOre);
        cut.Find(".add-dialog .how-many input").Change("10");
        Search(cut, "Wolf's Snarl Longbow");
        Click(cut, WolfsSnarlLongbow);
        Search(cut, "Ring of Health");
        Click(cut, RingOfHealth);

        Assert.Contains("3 items", cut.Find(".add-dialog .picks-head").TextContent);
        Assert.Equal(["Copper Ore", "Wolf's Snarl Longbow", "Ring of Health"],
            cut.FindAll(".add-dialog .pick b").Select(e => e.TextContent.Trim()));
        Assert.Equal(["×10", "Lv 7", "Lv 10"], cut.FindAll(".add-dialog .pick small").Select(e => e.TextContent.Trim()));
        Assert.Equal("Each item's usual", cut.Find(".add-dialog .rarity option").TextContent.Trim());
        Assert.Contains("2 of the 3", cut.Find(".add-dialog .rarity").TextContent);          // the ore has none
        Assert.Equal("Backpack · the first 3 empty slots", cut.Find(".add-dialog .goes-to").TextContent.Trim());
        Assert.Equal("Add 3 items", cut.Find(".add-dialog button.add").TextContent.Trim());

        cut.Find(".add-dialog .rarity select").Change("Legendary");
        cut.Find(".add-dialog button.add").Click();

        Assert.Empty(cut.FindAll(".add-dialog"));
        Assert.Equal([(CopperOre, 10, false, Rarity.Common), (WolfsSnarlLongbow, 1, true, Rarity.Legendary), (RingOfHealth, 1, true, Rarity.Legendary)],
            editor.Current.Backpack.Take(3).Select(s => (s.Item!.Id, s.Item.Count, s.Item.HasRarity, s.Item.Rarity!.Value)));
        Assert.Equal(["Added Copper Ore ×10, Wolf's Snarl Longbow and 1 more"], editor.Current.Pending);
        Assert.Equal("Copper Ore", cut.Find(".detail .name").TextContent.Trim());

        editor.Undo();                                                      // one step takes them all back
        Assert.All(editor.Current.Backpack, s => Assert.Null(s.Item));
    }

    [Fact]
    public void Several_items_are_enhanced_together_each_up_to_its_rarity()
    {
        var editor = Start();
        var cut = OpenDialog();
        Search(cut, "copper ore");
        Click(cut, CopperOre);
        Assert.Empty(cut.FindAll(".add-dialog .enhancements"));
        Search(cut, "Wolf's Snarl Longbow");
        Click(cut, WolfsSnarlLongbow);
        Search(cut, "Ring of Health");
        Click(cut, RingOfHealth);

        Assert.Equal("Enhancements for all", cut.Find(".add-dialog .enhancements label").TextContent.Trim());
        Assert.Contains("max 2", cut.Find(".add-dialog .enhancements").TextContent);         // the Uncommon ring's
        cut.Find(".add-dialog .enhancements input").Change("2");
        Assert.Equal(["×1", "Lv 8 · +1", "Lv 12 · +2"], cut.FindAll(".add-dialog .pick small").Select(e => e.TextContent.Trim()));
        cut.Find(".add-dialog button.add").Click();

        Assert.Equal([(CopperOre, null, 0), (WolfsSnarlLongbow, 8, 1), (RingOfHealth, 12, 2)],
            editor.Current.Backpack.Take(3).Select(s => (s.Item!.Id, s.Item.Level, s.Item.Enhancements)));
    }

    [Fact]
    public void One_item_can_be_added_fully_enhanced()
    {
        var editor = Start();
        var cut = OpenDialog();
        Search(cut, "Wolf's Snarl Longbow");
        Click(cut, WolfsSnarlLongbow);
        cut.Find(".add-dialog .rarity select").Change("Legendary");
        cut.Find(".add-dialog .level input").Change("50");
        Assert.Equal((5, 0), (cut.FindAll(".add-dialog .perk").Count, cut.FindAll(".add-dialog .perk.active").Count));
        cut.Find(".add-dialog .enhancements input").Change("5");
        Assert.Equal(5, cut.FindAll(".add-dialog .perk.active").Count);
        Assert.Contains("+5 from enhancements", cut.Find(".add-dialog .level").TextContent);
        cut.Find(".add-dialog button.add").Click();

        var bow = editor.Current.Backpack[0].Item!;
        Assert.Equal((55, Rarity.Legendary, 5), (bow.Level!.Value, bow.Rarity!.Value, bow.Enhancements));

        cut.Find("button.add-item").Click();                                // the next pick starts unenhanced
        Click(cut, WolfsSnarlLongbow);
        Assert.Equal("0", cut.Find(".add-dialog .enhancements input").GetAttribute("value"));
    }

    [Fact]
    public void Usual_rarities_stay_each_items_own_and_picks_can_be_dropped()
    {
        var editor = Start();
        var cut = OpenDialog();
        Search(cut, "Wolf's Snarl Longbow");
        Click(cut, WolfsSnarlLongbow);
        Search(cut, "Ring of Health");
        Click(cut, RingOfHealth);
        Search(cut, "copper ore");
        Click(cut, CopperOre);

        cut.FindAll(".add-dialog .pick button")[2].Click();                 // the ore's ×
        Assert.DoesNotContain("sel", cut.Find(".add-dialog .tile").ClassList);
        cut.Find(".add-dialog button.add").Click();

        Assert.Equal([(WolfsSnarlLongbow, Rarity.Common), (RingOfHealth, Rarity.Uncommon)],
            editor.Current.Backpack.Take(2).Select(s => (s.Item!.Id, s.Item.Rarity!.Value)));

        cut.Find("button.add-item").Click();
        Click(cut, CopperOre);
        Search(cut, "Ring of Health");
        Click(cut, RingOfHealth);
        cut.Find(".add-dialog button.clear-picks").Click();
        Assert.Empty(cut.FindAll(".add-dialog .pick, .add-dialog .tile.sel"));
        Assert.Contains("Pick an item", cut.Find(".add-dialog .adding").TextContent);
    }

    [Fact]
    public void Several_items_need_that_many_free_slots()
    {
        var editor = Start();
        for (var i = 0; i < editor.Current.Backpack.Count - 1; i++)
            editor.AddItem(CopperOre, 1, null, null, null);
        var pending = editor.Current.Pending.Count;
        var cut = OpenDialog();
        Search(cut, "Ring of Health");
        Click(cut, RingOfHealth);
        Search(cut, "Wolf's Snarl Longbow");
        Click(cut, WolfsSnarlLongbow);

        Assert.Equal("Not enough room: 2 items, 1 free slot", cut.Find(".add-dialog .goes-to").TextContent.Trim());
        Assert.True(cut.Find(".add-dialog button.add").HasAttribute("disabled"));
        Assert.Equal(pending, editor.Current.Pending.Count);
    }

    [Fact]
    public void Several_items_start_at_the_clicked_slot()
    {
        var editor = Start(1);                                              // character1: action bar slot 30 is free
        var cut = _ctx.Render<InventoryTab>();
        cut.Find("[data-ref='Inventory:30']").Click();
        Search(cut, "Ring of Health");
        Click(cut, RingOfHealth);
        Search(cut, "copper ore");
        Click(cut, CopperOre);
        Assert.Equal("Action bar · slot 15, then the first empty backpack slot", cut.Find(".add-dialog .goes-to").TextContent.Trim());
        var free = editor.Current.Backpack.First(s => s.Item is null).Ref;

        cut.Find(".add-dialog button.add").Click();

        Assert.Equal(RingOfHealth, editor.Current.Hotbar.Single(s => s.Ref.Slot == 30).Item!.Id);
        Assert.Equal(CopperOre, editor.Current.Backpack.Single(s => s.Ref == free).Item!.Id);
    }

    // Owner, 2026-12-28: the dialog opens as it was left: the search and filters, and what was picked but not added.
    [Fact]
    public void The_dialog_reopens_as_it_was_left()
    {
        var editor = Start();
        var cut = OpenDialog();
        cut.Find(".add-dialog [data-category='Weapons']").Click();
        cut.Find(".add-dialog [data-sub='RangedBow']").Click();
        cut.FindAll(".add-dialog .rarities .chip").Single(c => c.TextContent.Trim() == "Epic").Click();
        var bows = TileNames(cut);
        cut.Find(".add-dialog button.close").Click();

        cut = OpenDialog();                                                 // a new tab instance, as after a visit to Skills
        Assert.Equal(bows, TileNames(cut));
        Assert.Contains("on", cut.Find(".add-dialog [data-sub='RangedBow']").ClassList);
        Assert.Contains("on", cut.FindAll(".add-dialog .rarities .chip").Single(c => c.TextContent.Trim() == "Epic").ClassList);
        cut.FindAll(".add-dialog .rarities .chip").Single(c => c.TextContent.Trim() == "Epic").Click();

        Search(cut, "copper ore");
        Click(cut, CopperOre);
        cut.Find(".add-dialog button.close").Click();
        cut.Find("button.add-item").Click();
        Assert.Equal("copper ore", cut.Find(".add-dialog .search input").GetAttribute("value"));
        Assert.Equal(["Copper Ore"], TileNames(cut));
        Assert.Equal("Copper Ore", cut.Find(".add-dialog .adding .name").TextContent.Trim());

        cut.Find(".add-dialog button.add").Click();                         // added: the pick is done with, the search stays
        cut.Find("button.add-item").Click();
        Assert.Equal(["Copper Ore"], TileNames(cut));
        Assert.Empty(cut.FindAll(".add-dialog .tile.sel"));

        Click(cut, CopperOre);
        editor.Open(Path.Combine(_root, "character1.ksd"));                 // another character: nothing picked for it yet
        cut = OpenDialog();
        Assert.Equal(["Copper Ore"], TileNames(cut));
        Assert.Empty(cut.FindAll(".add-dialog .tile.sel"));
    }

    [Fact]
    public void Close_adds_nothing()
    {
        var editor = Start();
        var cut = OpenDialog();
        Search(cut, "copper ore");
        cut.Find(".add-dialog .tile").Click();

        cut.Find(".add-dialog button.close").Click();

        Assert.Empty(cut.FindAll(".add-dialog"));
        Assert.Empty(editor.Current.Pending);
    }
}
