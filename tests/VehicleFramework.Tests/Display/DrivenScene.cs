using System.Numerics;
using Meitou.Simulation;
using VehicleFramework.Tests.Definitions;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// A snapshot made by hand for the HUD's tests: vehicles and the characters in them, in the order they are added.
/// </summary>
sealed class DrivenScene
{
    readonly List<CharacterSnapshot> _characters = [];
    readonly List<VehicleSnapshot> _vehicles = [];

    public WorldSnapshot Shown => new(0, [.. _characters]) { Extras = [new VehicleViews([.. _vehicles])] };

    public IReadOnlyList<VehicleFramework.Display.DrivenVehicle> Driven => new VehicleFramework.Display.DrivenVehicles().Of(Shown);

    /// <summary>
    /// A vehicle nobody is in, as <paramref name="change"/> makes it.
    /// </summary>
    public VehicleSnapshot Park(VehicleDefinition definition, Func<VehicleSnapshot, VehicleSnapshot>? change = null)
    {
        var riders = new CharacterId[definition.Seats.Count];
        Array.Fill(riders, CharacterId.None);
        var vehicle = new VehicleSnapshot(new VehicleId(_vehicles.Count + 1), definition, Vector3.Zero, Quaternion.Identity, [], riders);
        _vehicles.Add(change?.Invoke(vehicle) ?? vehicle);
        return _vehicles[^1];
    }

    /// <summary>
    /// A character named <paramref name="name"/> in seat <paramref name="seat"/> of <paramref name="vehicle"/>.
    /// </summary>
    public void Seat(string name, VehicleSnapshot vehicle, int seat, bool selected = true)
    {
        var id = new CharacterId(_characters.Count + 1, 1);
        var c = new CharacterSnapshot(id, null, Vector3.Zero, 0, []);
        Set(c, nameof(c.Name), name);
        Set(c, nameof(c.IsPlayer), true);
        Set(c, nameof(c.Selected), selected);
        _characters.Add(c);
        vehicle.Riders[seat] = id;
    }

    /// <summary>
    /// A vehicle a selected character drives.
    /// </summary>
    public VehicleSnapshot Drive(VehicleDefinition definition, Func<VehicleSnapshot, VehicleSnapshot>? change = null)
    {
        var vehicle = Park(definition, change);
        Seat("Pilot " + vehicle.Id.Value, vehicle, definition.DriverSeat);
        return vehicle;
    }

    /// <summary>
    /// The engine alone fills a snapshot's characters: their setters are its own.
    /// </summary>
    static void Set(CharacterSnapshot c, string property, object? value) => typeof(CharacterSnapshot).GetProperty(property)!.SetValue(c, value);

    public static VehicleDefinition Car { get; } = TestVehicles.Car() with { Burn = 10 };

    /// <summary>
    /// A cart two pull, with a seat on it.
    /// </summary>
    public static VehicleDefinition TeamCart { get; } = TestVehicles.Car() with
    {
        Seats = [TestVehicles.Driver() with { Walks = true }, TestVehicles.Passenger("Second") with { Walks = true }, TestVehicles.Passenger("Bench")],
    };
}
