using System.Globalization;
using Bunit;
using EnshroudedSaveEditor.Core.Editing;
using EnshroudedSaveEditor.Core.Records;
using EnshroudedSaveEditor.GameData;
using EnshroudedSaveEditor.UI.Services;
using EnshroudedSaveEditor.UI.Tabs;
using Microsoft.Extensions.DependencyInjection;
using S = EnshroudedSaveEditor.Tests.SyntheticSave;

namespace EnshroudedSaveEditor.Tests;

/// <summary>The Add item dialog's 1 / Max buttons and the inventory's Duplicate button, on the synthetic save.</summary>
public sealed class StackButtonsAndDuplicateTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "enshrouded-ui-synthetic-" + Guid.NewGuid().ToString("N"));
    readonly string _appData = Path.Combine(Path.GetTempPath(), "enshrouded-appdata-" + Guid.NewGuid().ToString("N"));
    readonly BunitContext _ctx = new();

    public void Dispose()
    {
        _ctx.Dispose();
        foreach (var d in new[] { _root, _appData })
            try { Directory.Delete(d, true); } catch (IOException) { }
    }

    EditorService Start(bool inPlaceOnly = false)
    {
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;                      // fit.js: no browser here
        var path = S.WriteTo(_root, inPlaceOnly);
        var options = new EditorOptions([_root], _appData, new EditorServiceTests.FakeProbe(), null);
        var editor = new EditorService(options, new GameDataProvider(ReferenceGameData.Load), new IconService(options.IconCacheRoot));
        _ctx.Services.AddSingleton(editor);
        _ctx.Services.AddSingleton<IAssetUrls>(new FakeAssets());
        editor.Open(path);
        return editor;
    }

    static string Slot(ItemRef r) => $"[data-ref='{r.Kind}:{r.Slot}']";
    static ItemRef Inv(byte slot) => new(ContainerKind.Inventory, slot);
    static ItemRef Eq(byte position) => new(ContainerKind.Equipped, position);
    static string Id(uint id) => id.ToString("x8", CultureInfo.InvariantCulture);

    static ItemView? ItemAt(SessionView v, ItemRef r) =>
        v.Equipped.Concat(v.Backpack).Concat(v.Hotbar).Concat(v.Overflow).Single(s => s.Ref == r).Item;

    static IRenderedComponent<InventoryTab> PickInDialog(IRenderedComponent<InventoryTab> cut, uint id, string search)
    {
        cut.Find("button.add-item").Click();
        cut.Find(".add-dialog .search input").Input(search);
        cut.Find($".add-dialog .tile[data-id='{Id(id)}']").Click();
        return cut;
    }

    static List<string> CountChips(IRenderedComponent<InventoryTab> cut) =>
        cut.FindAll(".add-dialog .how-many .chip").Select(c => c.TextContent.Trim()).ToList();

    static void ClickCountChip(IRenderedComponent<InventoryTab> cut, string label) =>
        cut.FindAll(".add-dialog .how-many .chip").Single(c => c.TextContent.Trim() == label).Click();

    static string HowMany(IRenderedComponent<InventoryTab> cut) => cut.Find(".add-dialog .how-many input").GetAttribute("value")!;

    [Fact]
    public void A_stack_in_the_add_dialog_has_1_and_Max_buttons()
    {
        Start();
        var cut = PickInDialog(_ctx.Render<InventoryTab>(), S.CopperOre, "copper ore");

        Assert.Equal(["1", "Max"], CountChips(cut));
        Assert.Equal("1", HowMany(cut));
        Assert.True(cut.FindAll(".add-dialog .how-many .chip")[0].HasAttribute("disabled"));   // already 1
        Assert.False(cut.FindAll(".add-dialog .how-many .chip")[1].HasAttribute("disabled"));
    }

    [Fact]
    public void Max_sets_a_full_stack_and_1_sets_it_back()
    {
        Start();
        var cut = PickInDialog(_ctx.Render<InventoryTab>(), S.CopperOre, "copper ore");

        ClickCountChip(cut, "Max");
        Assert.Equal("250", HowMany(cut));
        Assert.True(cut.FindAll(".add-dialog .how-many .chip")[1].HasAttribute("disabled"));
        ClickCountChip(cut, "1");
        Assert.Equal("1", HowMany(cut));
    }

    [Fact]
    public void Adding_after_Max_adds_a_full_stack()
    {
        var editor = Start();
        var cut = PickInDialog(_ctx.Render<InventoryTab>(), S.CopperOre, "copper ore");

        ClickCountChip(cut, "Max");
        cut.Find(".add-dialog button.add").Click();

        Assert.Equal(["Added Copper Ore ×250"], editor.Current.Pending);
        Assert.Equal(250, ItemAt(editor.Current, Inv(0))!.Count);
    }

    [Fact]
    public void Max_follows_the_picked_items_stack_size()
    {
        Start();
        var cut = PickInDialog(_ctx.Render<InventoryTab>(), S.FireballI, "fireball i");
        ClickCountChip(cut, "Max");
        Assert.Equal("500", HowMany(cut));
    }

    [Fact]
    public void Gear_in_the_add_dialog_has_no_count_buttons()
    {
        Start();
        var cut = PickInDialog(_ctx.Render<InventoryTab>(), S.WolfsSnarlLongbow, "wolf's snarl longbow");
        Assert.Empty(CountChips(cut));
        Assert.Contains("gear doesn't stack", cut.Find(".add-dialog .how-many").TextContent);
    }

    [Fact]
    public void Duplicate_copies_the_selected_stack_and_selects_the_copy()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(3))).Click();

        cut.Find("button.duplicate").Click();

        Assert.Equal(["Duplicated Copper Ore ×37"], editor.Current.Pending);
        Assert.Equal(37, ItemAt(editor.Current, Inv(0))!.Count);
        Assert.Equal(37, ItemAt(editor.Current, Inv(3))!.Count);
        Assert.Contains("sel", cut.Find(Slot(Inv(0))).ClassList);
        Assert.Equal("37", cut.Find(".detail .stack input").GetAttribute("value"));
    }

    [Fact]
    public void Duplicate_copies_gear_with_its_level_rarity_and_durability()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(5))).Click();

        cut.Find("button.duplicate").Click();

        Assert.Equal(["Duplicated Wolf's Snarl Longbow"], editor.Current.Pending);
        var (copy, bow) = (ItemAt(editor.Current, Inv(0))!, ItemAt(editor.Current, Inv(5))!);
        Assert.Equal((bow.Id, bow.Level, bow.Rarity, bow.Durability, bow.MaxDurability),
            (copy.Id, copy.Level, copy.Rarity, copy.Durability, copy.MaxDurability));
    }

    [Fact]
    public void Equipped_gear_can_be_duplicated_into_the_backpack()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Eq(5))).Click();

        cut.Find("button.duplicate").Click();

        Assert.Single(editor.Current.Pending);
        Assert.Equal(S.AlchemistHat, ItemAt(editor.Current, Inv(0))!.Id);
        Assert.Equal(S.AlchemistHat, ItemAt(editor.Current, Eq(5))!.Id);
    }

    [Fact]
    public void Undo_takes_the_copy_away()
    {
        var editor = Start();
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(3))).Click();
        cut.Find("button.duplicate").Click();

        editor.Undo();

        Assert.Empty(editor.Current.Pending);
        Assert.Null(ItemAt(editor.Current, Inv(0)));
    }

    [Fact]
    public void Duplicate_is_off_when_the_inventory_isnt_fully_read()
    {
        var editor = Start(inPlaceOnly: true);
        var cut = _ctx.Render<InventoryTab>();
        cut.Find(Slot(Inv(3))).Click();

        var button = cut.Find("button.duplicate");
        Assert.True(button.HasAttribute("disabled"));
        Assert.Equal(InventoryEditor.NeedsFull, button.GetAttribute("title"));
        Assert.Empty(editor.Current.Pending);
    }
}
