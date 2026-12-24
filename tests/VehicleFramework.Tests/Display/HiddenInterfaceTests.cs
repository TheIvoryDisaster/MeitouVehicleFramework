using VehicleFramework.Display;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// The game's interface under the route map (<see cref="HiddenInterface"/>): afterwards it is as the player had it, however many plans' maps
/// came one after another.
/// </summary>
public class HiddenInterfaceTests
{
    bool _hidden;

    bool? Switch(bool hide)
    {
        bool was = _hidden;
        _hidden = hide;
        return was;
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 3)]
    [InlineData(true, 1)]
    [InlineData(true, 3)]
    public void ItComesBackAsThePlayerHadIt(bool hiddenByPlayer, int maps)
    {
        _hidden = hiddenByPlayer;
        var hiding = new HiddenInterface(Switch);
        for (int k = 0; k < maps; k++) hiding.Hide();
        Assert.True(_hidden);

        hiding.PutBack();

        Assert.Equal(hiddenByPlayer, _hidden);
    }

    [Fact]
    public void OncePutBackItIsThePlayersAgain()
    {
        var hiding = new HiddenInterface(Switch);
        hiding.Hide();
        hiding.PutBack();

        _hidden = true;
        hiding.PutBack();
        Assert.True(_hidden);

        hiding.Hide();
        hiding.PutBack();
        Assert.True(_hidden);
    }
}
