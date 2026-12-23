using Meitou.Data.Ui;
using Meitou.Modding;
using VehicleFramework.Display;
using VehicleFramework.Tests.Simulation;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// The dev tools' window (<see cref="VehicleToolsWindow"/>): the category a vehicle is listed in, what the lists hold, and its widgets inside their pages.
/// </summary>
public class VehicleToolsWindowTests
{
    static readonly VehicleDefinition s_tracked = TestVehicles.CrawlerDefinition with
    {
        Id = "tools-tracked", Name = "Tracked", Slots = [],
        Wheels = [.. TestVehicles.CrawlerDefinition.Wheels.Select(w => w with { Track = new TrackDefinition("link") { Wheels = [new(new(5, 0), 2), new(new(-5, 0), 2)] } })],
    };

    /// <summary>
    /// A vehicle bare of wheels, whose stock component gives it tracks.
    /// </summary>
    static readonly VehicleDefinition s_fitted = s_tracked with
    {
        Id = "tools-fitted", Name = "Fitted", Wheels = [],
        Slots =
        [
            new SlotDefinition("gear")
            {
                Name = "Gear", Kind = "gear", Required = true,
                Stock = new ComponentDefinition("tools-gear") { Name = "Gear", Kind = "gear", Apply = d => d with { Wheels = s_tracked.Wheels } },
            },
        ],
    };

    [Fact]
    public void AVehicleIsListedByWhatItMovesBy()
    {
        Assert.Equal(VehicleCategory.Wheeled, VehicleCategories.Of(TestVehicles.CarDefinition));
        Assert.Equal(VehicleCategory.Wheeled, VehicleCategories.Of(TestVehicles.CartDefinition));
        Assert.Equal(VehicleCategory.TwoWheeled, VehicleCategories.Of(TestVehicles.BikeDefinition));
        Assert.Equal(VehicleCategory.Tracked, VehicleCategories.Of(s_tracked));
        Assert.Equal(VehicleCategory.Tracked, VehicleCategories.Of(s_fitted));
        Assert.Equal(VehicleCategory.Walkers, VehicleCategories.Of(TestVehicles.WalkerDefinition));
        Assert.Equal(VehicleCategory.Boats, VehicleCategories.Of(TestVehicles.BoatDefinition));
        Assert.Equal(VehicleCategory.Helicopters, VehicleCategories.Of(TestVehicles.HeliDefinition));
        Assert.Equal(VehicleCategory.Airships, VehicleCategories.Of(TestVehicles.AirshipDefinition));
    }

    [Fact]
    public void ItListsTheVehiclesOfTheCategory()
    {
        var window = Window(TestVehicles.CarDefinition, TestVehicles.CartDefinition, TestVehicles.BoatDefinition);

        var all = Draw(window);
        Assert.Equal(["", "Wheeled", "Boats"], Ids(all, VehicleToolsLayout.Categories));
        Assert.Equal(3, Ids(all, VehicleToolsLayout.Kinds).Length);

        window.Act(VehicleToolsLayout.Categories, "select", "Boats");
        Assert.Equal([TestVehicles.BoatDefinition.Id], Ids(Draw(window), VehicleToolsLayout.Kinds));

        window.Act(VehicleToolsLayout.Categories, "select", "");
        Assert.Equal(3, Ids(Draw(window), VehicleToolsLayout.Kinds).Length);
    }

    [Fact]
    public void OnlyAPickedVehicleIsSpawnedAndEachStartsFromItsStockParts()
    {
        var window = Window(s_fitted, TestVehicles.BoatDefinition);
        Assert.Contains(VehicleToolsLayout.Spawn, Draw(window).Bindings.Disabled);

        window.Act(VehicleToolsLayout.Kinds, "select", s_fitted.Id);
        window.Act(VehicleToolsLayout.Templates, "select", VehicleTemplate.Bare);
        var bare = Draw(window);
        Assert.DoesNotContain(VehicleToolsLayout.Spawn, bare.Bindings.Disabled);
        Assert.Equal(VehicleTemplate.Bare, Picked(bare, VehicleToolsLayout.Templates));
        Assert.Contains("Can't move without: Gear", bare.Bindings.Text[VehicleToolsLayout.Figures], StringComparison.Ordinal);

        window.Act(VehicleToolsLayout.Kinds, "select", TestVehicles.BoatDefinition.Id);
        Assert.Equal(VehicleTemplate.Stock, Picked(Draw(window), VehicleToolsLayout.Templates));
    }

    [Fact]
    public void EveryWidgetIsPlacedInsideItsPageOrHidden()
    {
        var window = Window(TestVehicles.CarDefinition);
        window.Act(VehicleToolsLayout.Kinds, "select", TestVehicles.CarDefinition.Id);
        var b = Draw(window).Bindings;
        UiRect tabs = b.LocalPositions[VehicleToolsLayout.Tabs], page = b.LocalPositions[VehicleToolsLayout.SpawnPage];
        Assert.True(page.Y >= VehicleWindow.TabsHeader && page.Y + page.Height <= tabs.Height && page.X + page.Width <= tabs.Width, $"the page at {page} leaves the tabs' frame");
        foreach (var widget in VehicleToolsLayout.Build().Widgets.Where(w => w.Name is not (VehicleToolsLayout.Root or VehicleToolsLayout.SpawnPage or VehicleToolsLayout.DebugPage or VehicleToolsLayout.Status)))
        {
            if (b.Hidden.Contains(widget.Name)) continue;

            Assert.True(b.LocalPositions.TryGetValue(widget.Name, out var at), $"{widget.Name} has no place");
            if (widget.Name != VehicleToolsLayout.Tabs)
                Assert.True(at is { X: >= 0, Y: >= 0, Width: > 0, Height: > 0 } && at.X + at.Width <= page.Width && at.Y + at.Height <= page.Height, $"{widget.Name} at {at} leaves the page");
        }
    }

    static VehicleToolsWindow Window(params VehicleDefinition[] vehicles)
    {
        var framework = new VehicleFrameworkMod();
        foreach (var d in vehicles) framework.AddVehicle(d);
        return new VehicleToolsWindow(framework, () => null, null!);
    }

    static UiWindowBind Draw(VehicleToolsWindow window)
    {
        var bind = WindowScene.Bind(VehicleToolsLayout.Build());
        window.Bind(bind);
        return bind;
    }

    static string[] Ids(UiWindowBind bind, string list) => [.. bind.Bindings.Lists[list].Select(i => i.Id)];

    static string? Picked(UiWindowBind bind, string list) =>
        bind.Bindings.SelectedItems[list] is >= 0 and var at ? bind.Bindings.Lists[list][at].Id : null;
}
