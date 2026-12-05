using Bunit;
using EnshroudedSaveEditor.Core.Editing;
using EnshroudedSaveEditor.Core.Files;
using EnshroudedSaveEditor.Core.Records;
using EnshroudedSaveEditor.GameData;
using EnshroudedSaveEditor.UI.Services;
using EnshroudedSaveEditor.UI.Tabs;
using Microsoft.Extensions.DependencyInjection;
using S = EnshroudedSaveEditor.Tests.SyntheticSave;

namespace EnshroudedSaveEditor.Tests;

/// <summary>The editor service and the inventory tab on the synthetic save: what UI tests can build on without real saves.</summary>
public sealed class SyntheticSaveUiTests : IDisposable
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

    EditorService Start()
    {
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;                      // fit.js: no browser here
        var path = S.WriteTo(_root);
        var options = new EditorOptions([_root], _appData, new EditorServiceTests.FakeProbe(), null);
        var editor = new EditorService(options, new GameDataProvider(ReferenceGameData.Load), new IconService(options.IconCacheRoot));
        _ctx.Services.AddSingleton(editor);
        _ctx.Services.AddSingleton<IAssetUrls>(new FakeAssets());
        editor.Open(path);
        return editor;
    }

    [Fact]
    public void The_editor_opens_it_editable()
    {
        var editor = Start();
        var s = editor.Current;
        Assert.False(s.ReadOnly);
        Assert.Equal(InventoryStatus.Full, s.Inventory);
        Assert.Empty(s.Pending);
    }

    [Fact]
    public void The_inventory_tab_shows_its_items_where_they_are()
    {
        Start();
        var cut = _ctx.Render<InventoryTab>();

        cut.Find("[data-ref='Inventory:3']").Click();
        Assert.Equal("Copper Ore", cut.Find(".detail .name").TextContent.Trim());
        Assert.Equal("37", cut.Find(".detail .stack input").GetAttribute("value"));

        cut.Find("[data-ref='Inventory:5']").Click();
        Assert.Equal("Wolf's Snarl Longbow", cut.Find(".detail .name").TextContent.Trim());
        Assert.Equal(S.BowLevel.ToString(), cut.Find(".detail .level input").GetAttribute("value"));

        Assert.Contains("addslot", cut.Find("[data-ref='Inventory:7']").ClassList);   // the ghost shows as a free slot
    }

    [Fact]
    public void An_edit_on_it_saves()
    {
        var editor = Start();
        editor.SetCount(new ItemRef(ContainerKind.Inventory, 3), 100);
        Assert.Equal(["Copper Ore 37 → 100"], editor.Current.Pending);

        Assert.Equal(SaveResult.Saved, editor.Save());

        Assert.Empty(editor.Current.Pending);
        var back = SaveSession.Open(Path.Combine(_root, "character0.ksd"), _ => true);
        Assert.Equal(100, back.Player.Container(ContainerKind.Inventory)!.Records.Single(r => r.Slot == 3).Count);
    }
}
