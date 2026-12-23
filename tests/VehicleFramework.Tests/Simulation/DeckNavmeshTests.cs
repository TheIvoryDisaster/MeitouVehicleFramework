using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Navigation;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// An open deck of storeys in the engine's own navmesh (<see cref="DeckNavmesh"/>): a walker on the ground finds its way in at the doorway, up a
/// flight no wider than a stairway, across the storey and out over the lowered ramp onto a wall, whichever way the vehicle faces and leans.
/// </summary>
public class DeckNavmeshTests
{
    const string Tower = "test-navmesh-tower";
    const float Deck = 3, Landing = 33, Upper = 63, Floor = 2;
    /// <summary>
    /// The wall's top over the ground, and how far behind the vehicle's middle it stands (from its near side to its far one).
    /// </summary>
    const float WallTop = 57, WallNear = -65, WallFar = -105;

    /// <summary>
    /// The deck with a switchback of flights 13 wide: from the deck's back up to a landing, and from it back up to a storey over the deck's back
    /// end; a doorway in its port side and its ramp hung from the storey's back edge.
    /// </summary>
    static readonly VehicleDefinition Definition = TestVehicles.AirshipDefinition with
    {
        Id = Tower,
        Medium = VehicleMedium.Ground,
        Flight = null,
        Boxes = [],
        Wheels = [.. TestVehicles.AirshipDefinition.Wheels.Select(w => w with { Driven = true })],
        Deck = TestVehicles.AirshipDefinition.Deck! with
        {
            Levels =
            [
                new(new Vector2(-15, 12), new Vector2(15, 31), Landing, Landing) { Thickness = Floor },
                new(new Vector2(-18, -48), new Vector2(18, -25), Upper, Upper) { Thickness = Floor },
                new(new Vector2(-14, -31), new Vector2(-1, 14), Deck, Landing) { Thickness = Floor },
                new(new Vector2(1, -28), new Vector2(14, 18), Upper, Landing) { Thickness = Floor },
            ],
            Doors = [new DeckDoor(new Vector2(18, 20), 20, 7)],
        },
        Ramp = new RampDefinition(new Vector3(0, Upper, -48), 20, 30) { Seconds = 1 },
    };

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.4f, 0)]
    [InlineData(0.785f, 0)]
    [InlineData(0, 0.12f)]
    [InlineData(0, -0.12f)]
    [InlineData(0.36f, 0.12f)]
    [InlineData(1.2f, -0.12f)]
    public void AWalkerFindsItsWayFromTheGroundUpTheFlightAndOutOverTheRampOntoAWall(float yaw, float lean)
    {
        float Height(float x, float z) => x * lean + (z is < WallNear and > WallFar ? WallTop : 0);
        using var sim = new SimWorld(definitions: new Dictionary<string, VehicleDefinition> { [Tower] = Definition }, shape: Height);
        var tower = sim.Get(sim.Spawn(Tower));
        sim.RunSeconds(3);
        sim.Send(tick => new RampOrder(tower.Id, true) { Tick = tick });
        sim.RunSeconds(4);
        Assert.True(tower.DeckOpen);

        // The deck as it lies, turned with the ground under it: the mesh's cells run along the world's axes, not the vehicle's.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
        var shape = VehicleDeckNav.Shape(sim.Vehicles.View(sim.World, tower.Id)!)!;
        shape = shape with
        {
            Position = Vector3.Transform(shape.Position, turn),
            Boxes = [.. shape.Boxes.Select(b => b with { Centre = Vector3.Transform(b.Centre, turn), Rotation = turn * b.Rotation })],
        };
        Vector3 On(float x, float z) => Vector3.Transform(new Vector3(x, SimWorld.Ground + Height(x, z), z), turn);
        var ground = On(60, 20);
        var nav = new DeckNavmesh(shape, (x, z) =>
        {
            var at = Vector3.Transform(new Vector3(x, 0, z), Quaternion.Inverse(turn));
            return SimWorld.Ground + Height(at.X, at.Z);
        }, ground);

        Vector3 At(float x, float y, float z) => Vector3.Transform(tower.Position + Vector3.Transform(new Vector3(x, y, z), tower.Rotation), turn);
        Assert.NotEmpty(nav.Path(ground, At(10, Deck, 20)));
        Assert.NotEmpty(nav.Path(ground, At(-8, Landing, 24)));
        Assert.NotEmpty(nav.Path(ground, At(0, Upper, -38)));
        Assert.NotEmpty(nav.Path(ground, On(0, (WallNear + WallFar) / 2)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.25f)]
    [InlineData(0.4f)]
    public void ParkedWithItsRampUpItIsWalkedOnByItsDoorwayAlsoWhereTheGroundFallsAway(float fall)
    {
        // Level under the body, falling away from the doorway's side on.
        float Height(float x, float z) => -fall * MathF.Max(0, x - 25);
        using var sim = new SimWorld(definitions: new Dictionary<string, VehicleDefinition> { [Tower] = Definition }, shape: Height);
        var tower = sim.Get(sim.Spawn(Tower));
        sim.RunSeconds(4);
        Assert.True(tower.DoorsOpen && tower.DeckOpen && !tower.RampOpen);

        var ground = new Vector3(90, SimWorld.Ground + Height(90, 20), 20);
        var nav = new DeckNavmesh(VehicleDeckNav.Shape(sim.Vehicles.View(sim.World, tower.Id)!)!, (x, z) => SimWorld.Ground + Height(x, z), ground);
        var storey = tower.Position + Vector3.Transform(new Vector3(0, Upper, -38), tower.Rotation);
        Assert.NotEmpty(nav.Path(ground, storey));
        Assert.NotEmpty(nav.Path(storey, ground));
    }

    [Fact]
    public void AnotherRampDownIsAnotherShape()
    {
        using var sim = new SimWorld(definitions: new Dictionary<string, VehicleDefinition> { [Tower] = Definition });
        var tower = sim.Get(sim.Spawn(Tower));
        sim.RunSeconds(4);
        var parked = sim.Vehicles.View(sim.World, tower.Id)!;
        sim.Send(tick => new RampOrder(tower.Id, true) { Tick = tick });
        sim.RunSeconds(4);
        var lowered = sim.Vehicles.View(sim.World, tower.Id)!;

        Assert.NotEqual(VehicleDeckNav.OpenRamps(parked), VehicleDeckNav.OpenRamps(lowered));
        Assert.True(VehicleDeckNav.Shape(lowered)!.Boxes.Count > VehicleDeckNav.Shape(parked)!.Boxes.Count);
    }

    [Fact]
    public void NoRailCrossesTheFootOfAFlightThatClimbsOffALanding()
    {
        var across = VehicleDeckNav.Fence(Definition).Where(b => MathF.Abs(b.Centre.Y - b.Size.Y / 2 - Landing) < 1 && b.Size.X >= b.Size.Z).ToList();

        // The landing's far edge has a rail; its near one only beside the two flights, not where one climbs off it.
        Assert.Contains(across, b => b.Centre.Z > 25);
        Assert.DoesNotContain(across, b => b.Centre.Z < 20 && b.Centre.X + b.Size.X / 2 > 1 && b.Centre.X - b.Size.X / 2 < 13);
    }

    [Fact]
    public void AHollowLevelsRailsHoldBodiesButStayOutOfTheNavmesh()
    {
        Assert.True(VehicleDeckNav.Fence(Definition).Count() > VehicleDeckNav.Fence(Definition, hollowRails: false).Count());
    }
}
