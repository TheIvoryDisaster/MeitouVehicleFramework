using System.Numerics;
using Meitou.Data.Ui;
using VehicleFramework.Display;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// The route line on the maps (<see cref="RouteLines.Dabs"/>), and what the patch of the Meitou map relies on (<see cref="MapPatch"/>).
/// </summary>
public class RouteLinesTests
{
    static readonly Vector2[] Way = [new(0, 0), new(300, 40), new(500, 400), new(900, 420), new(1400, -200)];

    /// <summary>
    /// The engine's method is where the patch looks for it: renamed or reshaped, the Meitou map would lose its lines with only a log line.
    /// </summary>
    [Fact]
    public void TheEnginesMapIsWhatThePatchExpects() => Assert.NotNull(MapPatch.Target());

    [Theory]
    [InlineData(1000, 1)]
    [InlineData(40, 1)]
    [InlineData(40, 6)]
    public void TheLineHasNoGapsAndKeepsToItsPieces(int most, float zoom)
    {
        var dabs = RouteLines.Dabs(Way, p => p * zoom, most, null).ToList();

        Assert.InRange(dabs.Count, 2, most);
        for (int i = 1; i < dabs.Count; i++)
            Assert.True(Vector2.Distance(Middle(dabs[i - 1].Box), Middle(dabs[i].Box)) <= dabs[i].Box.Width, $"a gap before piece {i}");
        Assert.True(Vector2.Distance(Middle(dabs[0].Box), Way[0] * zoom) <= dabs[0].Box.Width);
        Assert.True(Vector2.Distance(Middle(dabs[^1].Box), Way[^1] * zoom) <= 2 * dabs[^1].Box.Width);
    }

    /// <summary>
    /// Zoomed in, the pieces go to the stretch on the screen, not to the whole way.
    /// </summary>
    [Fact]
    public void OnlyWhatTheMapShowsIsDrawn()
    {
        var view = new UiRect(400, 200, 300, 300);
        var dabs = RouteLines.Dabs(Way, p => p, 1000, view).ToList();

        Assert.NotEmpty(dabs);
        Assert.All(dabs, d => Assert.True(d.Box.Intersect(new UiRect(view.X - 32, view.Y - 32, view.Width + 64, view.Height + 64)).Width > 0));
        Assert.True(dabs.Count < RouteLines.Dabs(Way, p => p, 1000, null).Count());
    }

    static Vector2 Middle(UiRect box) => new(box.X + box.Width / 2, box.Y + box.Height / 2);
}
