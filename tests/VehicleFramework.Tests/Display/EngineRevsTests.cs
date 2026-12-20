using VehicleFramework.Display;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// A hull's engine heard unloaded with its screw out of the water.
/// </summary>
public class EngineRevsTests
{
    [Fact]
    public void AnEngineWithItsScrewInTheWaterRunsAsLoadedAndOutOfItRunsUpFree()
    {
        foreach (float share in new[] { 0f, 0.3f, 0.9f, 1 })
        foreach (float throttle in new[] { 0f, 0.5f, 1, -1 })
            Assert.Equal(share, EngineRevs.Unloaded(share, throttle, 1));

        Assert.True(EngineRevs.Unloaded(1, 1, 0) > 1, "a free engine at full throttle runs at its loaded top speed");
        Assert.Equal(0, EngineRevs.Unloaded(0.8f, 0, 0));
        float half = EngineRevs.Unloaded(0.5f, 1, 0.5f);
        Assert.True(half > 0.5f && half < EngineRevs.Unloaded(0.5f, 1, 0));
    }
}
