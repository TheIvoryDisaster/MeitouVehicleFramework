using System.Numerics;
using VehicleFramework.Display;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// The movement marker of a driven vehicle: when it is what, its size and colour, and the steering wheel's form and turn
/// (<see cref="VehicleMarker"/>, <see cref="SteeringWheel"/>).
/// </summary>
public class VehicleMarkerTests
{
    [Fact]
    public void ItIsAWheelWhileSteeredAndUntilItHasFadedButNotWhereItIsPutDownAnew()
    {
        var look = MarkerLook.Stock;
        float before = 0;
        MarkerLook Frame(bool driven, bool steered, float strength)
        {
            (look, before) = (VehicleMarker.Next(look, driven, steered, strength, before), strength);
            return look;
        }

        // The button down, not yet held; then held; then up: direct control lasts a little, the marker fades longer, whoever is selected then.
        Assert.Equal(MarkerLook.Order, Frame(true, false, 0.98f));
        Assert.Equal(MarkerLook.Order, Frame(true, false, 0.98f));
        Assert.Equal(MarkerLook.Wheel, Frame(true, true, 0.98f));
        Assert.Equal(MarkerLook.Wheel, Frame(true, true, 0.6f));
        Assert.Equal(MarkerLook.Wheel, Frame(true, false, 0.5f));
        Assert.Equal(MarkerLook.Wheel, Frame(false, false, 0.2f));

        // A click before it is gone, and one for somebody on foot.
        Assert.Equal(MarkerLook.Order, Frame(true, false, 0.98f));
        Assert.Equal(MarkerLook.Order, Frame(true, false, 0.5f));
        Assert.Equal(MarkerLook.Stock, Frame(false, false, 0.98f));
    }

    [Fact]
    public void ItIsAsBrightAndAsClearAsThePassItIsDrawnIn()
    {
        var open = VehicleMarker.Tint(new Vector4(0.612f, 0.694f, 0.529f, 1));
        var hidden = VehicleMarker.Tint(new Vector4(0.306f, 0.347f, 0.2645f, 0.3f));
        Assert.True(open.Z > 0.9f && open.Z > 1.5f * open.X && open.Z > 1.5f * open.Y, $"{open}");
        Assert.Equal(open.Z / 2, hidden.Z, 0.01f);
        Assert.Equal((1f, 0.3f), (open.W, hidden.W));
    }

    /// <summary>
    /// Ahead it stands level; to the left (+x of a vehicle facing +z) it turns to the left, and no further than its stop.
    /// </summary>
    [Fact]
    public void ItTurnsTowardThePoint()
    {
        Assert.Equal(0, VehicleMarker.Turn(Vector3.UnitZ, new Vector3(0, 5, 100)), 0.001f);
        Assert.Equal(MathF.PI / 4, VehicleMarker.Turn(Vector3.UnitZ, new Vector3(100, 0, 100)), 0.001f);
        Assert.Equal(-MathF.PI / 4, VehicleMarker.Turn(Vector3.UnitX, new Vector3(100, 0, 100)), 0.001f);
        Assert.Equal(2, MathF.Abs(VehicleMarker.Turn(Vector3.UnitZ, new Vector3(1, 0, -100))), 0.001f);
    }

    [Theory]
    [InlineData(0, -50, 100)]
    [InlineData(80, -80, -20)]
    [InlineData(0, -100, 0)]
    public void TheWheelStandsOnItsPointAndFacesTheEye(float x, float y, float z)
    {
        var foot = new Vector3(x, y, z);
        var (turn, middle) = VehicleMarker.Stand(foot, 20, 0);
        var face = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, turn));
        Assert.True(Vector3.Dot(face, -Vector3.Normalize(foot)) > 0.999f, $"faces {face}");
        Assert.True(turn.GetDeterminant() > 0, "mirrored");
        Assert.InRange(Vector3.Distance(foot, middle), 9.9f, 11);
        Assert.True(middle.Y >= foot.Y, $"middle {middle}");
    }

    [Fact]
    public void TheWheelIsOneAcrossAndItsFacesLookOutward()
    {
        var data = SteeringWheel.Make();
        Assert.Equal(0, data.Length % 18);
        float most = 0;
        for (int t = 0; t < data.Length; t += 18)
        {
            Vector3 At(int k) => new(data[t + k * 6], data[t + k * 6 + 1], data[t + k * 6 + 2]);
            Vector3 Normal(int k) => new(data[t + k * 6 + 3], data[t + k * 6 + 4], data[t + k * 6 + 5]);
            var face = Vector3.Normalize(Vector3.Cross(At(1) - At(0), At(2) - At(0)));
            for (int k = 0; k < 3; k++)
            {
                Assert.True(Vector3.Dot(face, Normal(k)) > 0.7f, $"triangle {t / 18}: {face} against {Normal(k)}");
                Assert.Equal(1, Normal(k).Length(), 0.001f);
                most = MathF.Max(most, new Vector2(At(k).X, At(k).Y).Length());
            }
        }

        Assert.Equal(0.5f, most, 0.001f);
    }
}
