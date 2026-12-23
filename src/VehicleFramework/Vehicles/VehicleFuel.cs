using Meitou.Data.Gameplay.Construction;

namespace VehicleFramework.Vehicles;

/// <summary>
/// What a vehicle that needs fuel (<see cref="VehicleDefinition.Fuelled"/>) burns: while its engine is on, each tick its
/// <see cref="VehicleDefinition.Burn"/> times its <see cref="VehicleDefinition.FuelUse"/>, of which it burns
/// <see cref="IdleShare"/> idling and the rest by the share of its rated power in use: what its drive is given this tick and what
/// its generator takes (<see cref="Vehicle.EngineLoad"/>), out of the tanks it uses in their order (<see cref="FuelTanks.Burn"/>). Run after the
/// engine's and the electricity's steps, once the tick's input is known. One that runs dry stops (<see cref="Vehicle.Dry"/>, <see cref="VehicleEngines"/>).
/// </summary>
internal static class VehicleFuel
{
    /// <summary>
    /// The share of its full burn an engine burns idling.
    /// </summary>
    public const float IdleShare = 0.1f;
    /// <summary>
    /// In-game hours a second of game time.
    /// </summary>
    public const float HoursPerSecond = 24 / MachineData.DaySeconds;
    /// <summary>
    /// The burn shown (<see cref="Vehicle.FuelRate"/>): averaged over windows of this many game seconds, each taken into an exponential
    /// average that settles in about <see cref="RateSettle"/> seconds, so a helicopter's hover reads steadily.
    /// </summary>
    public const float RateWindow = 0.5f, RateSettle = 2;

    /// <summary>
    /// One tick of <paramref name="v"/>'s fuel: what its engine burns now (<see cref="Vehicle.FuelBurn"/>) taken from the tanks it uses.
    /// </summary>
    public static void Step(World world, Vehicle v)
    {
        var d = v.Definition;
        if (!d.Fuelled || !v.EngineOn || v.Dry || v.Cheats.Contains(VehicleCheat.FreeFuel))
        {
            v.FuelBurn = 0;
            (v.FuelRate, v.RateSum, v.RateSeconds) = (0, 0, 0);
            return;
        }

        float rated = d.Power.Watts, used = Drive(v) + v.EngineLoad * d.Power.UnitWatts;
        float load = rated > 0 ? Math.Clamp(used / rated, 0, 1) : 0;
        v.FuelBurn = d.Burn * d.FuelUse * (IdleShare + (1 - IdleShare) * load);
        FuelTanks.Burn(v, v.FuelBurn * world.TickSeconds * HoursPerSecond, world.Tick);
        Rate(v, world.TickSeconds);
    }

    /// <summary>
    /// The burn shown: <paramref name="seconds"/> more of <see cref="Vehicle.FuelBurn"/> in the window, which once <see cref="RateWindow"/>
    /// long goes into <see cref="Vehicle.FuelRate"/> (the first window, or the first after the engine stopped, as it is).
    /// </summary>
    internal static void Rate(Vehicle v, float seconds)
    {
        v.RateSum += v.FuelBurn * seconds;
        v.RateSeconds += seconds;
        if (v.RateSeconds < RateWindow) return;

        float mean = v.RateSum / v.RateSeconds;
        v.FuelRate = v.FuelRate > 0 ? v.FuelRate + (mean - v.FuelRate) * (1 - MathF.Exp(-v.RateSeconds / RateSettle)) : mean;
        (v.RateSum, v.RateSeconds) = (0, 0);
    }

    /// <summary>
    /// The power <paramref name="v"/>'s drive takes now (watts): the throttle's share of what it has (wheels, legs; a hull's screw, braking too), an
    /// airship's push, a rotor's lift (its thrust grows as the power to the two thirds, so the power as the lift to the three halves;
    /// the lift is a share of what the rated power lifts).
    /// </summary>
    static float Drive(Vehicle v) => (v.Definition.Flight, v.Flight) switch
    {
        ({ Gas: not null }, { } f) => MathF.Min(1, MathF.Abs(f.Thrust)) * v.Watts,
        (not null, { } f) => MathF.Pow(Math.Clamp(f.Lift, 0, 1), 1.5f) * v.Definition.Power.Watts,
        _ when v.Definition.Medium == VehicleMedium.Water => MathF.Min(1, HullDynamics.Work(v)) * v.Watts,
        _ => MathF.Min(1, MathF.Abs(v.Input.Throttle)) * v.Watts,
    };
}
