using System.Numerics;

namespace VehicleFramework.Vehicles;

/// <summary>
/// A hull's screw as an actuator disc (momentum theory): the power it is given, less its blades' and shaft's losses
/// (<see cref="Efficiency"/>), drives water through its disc, and the push that makes is bounded by the disc's size. At rest it pushes
/// with its bollard pull, <c>(2ρA)^⅓ (ηP)^⅔</c>, and no harder than its disc holds before it cavitates (<see cref="Cavitation"/>); as
/// the water comes in faster the push falls toward the power over the speed. A small disc on a big engine wastes most of its power
/// churning the water. A screw of a fixed pitch (<see cref="WaterHull.ScrewPitch"/>) loses its push toward the speed it is pitched for, where
/// it has none: (1 - (V / pitch)³) of it, little until near that speed. Paddles are taken as a screw too.
/// </summary>
public static class HullScrew
{
    /// <summary>
    /// The water's density (kg/m³), world units a metre and the world's force units (kg units/s²) a newton.
    /// </summary>
    const float Water = 1000, Metre = 10, UnitsPerNewton = 10;
    /// <summary>
    /// The share of its power a well matched screw turns into the water's momentum: its blades' drag and the shaft's losses taken out (the
    /// losses of the disc itself come on top of it).
    /// </summary>
    public const float Efficiency = 0.75f;
    /// <summary>
    /// The pressure over its disc a screw holds at rest before it cavitates (Pa: about the air's on the water); the water flowing in adds
    /// its own dynamic pressure, so a screw bites harder at speed.
    /// </summary>
    public const float Cavitation = 100_000;
    /// <summary>
    /// A screw's default diameter as a share of its hull's draft, and the least (units): an outboard's on a skiff.
    /// </summary>
    public const float DraftShare = 0.7f, LeastDiameter = 2.5f;

    /// <summary>
    /// The diameter of <paramref name="d"/>'s screw (units).
    /// </summary>
    public static float Diameter(VehicleDefinition d)
    {
        var hull = d.Hull ?? new WaterHull();
        return hull.ScrewDiameter ?? MathF.Max(DraftShare * hull.Draft, LeastDiameter);
    }

    /// <summary>
    /// Where <paramref name="d"/>'s screw is in the vehicle's space.
    /// </summary>
    public static Vector3 Position(VehicleDefinition d) => (d.Hull ?? new WaterHull()).Screw ?? new Vector3(0, -d.Size.Y / 2, -d.Size.Z / 2);

    /// <summary>
    /// What <paramref name="d"/>'s screw pushes with on <paramref name="watts"/> with the water coming into it at <paramref name="inflow"/>
    /// (units per second, along the way it pushes; none or less: from rest), a force in the world's units.
    /// </summary>
    public static float Thrust(VehicleDefinition d, float watts, float inflow) =>
        Thrust(Diameter(d), watts, inflow, pitch: (d.Hull ?? new WaterHull()).ScrewPitch ?? float.PositiveInfinity);

    /// <summary>
    /// What a screw of <paramref name="diameter"/> units pushes with on <paramref name="watts"/> at <paramref name="inflow"/>, <paramref name="share"/>
    /// of the power reaching the water, pitched for <paramref name="pitch"/> units a second (see <see cref="Thrust(VehicleDefinition, float, float)"/>).
    /// </summary>
    public static float Thrust(float diameter, float watts, float inflow, float share = Efficiency, float pitch = float.PositiveInfinity)
    {
        if (!(watts > 0 && diameter > 0)) return 0;

        double radius = diameter / Metre / 2, area = Math.PI * radius * radius, speed = Math.Max(0, inflow / Metre), power = share * watts;
        // The speed through the far wake's middle, u: power = 2ρA u² (u - V). From above, Newton's steps fall straight onto the root.
        double k = 2 * Water * area, u = speed + Math.Cbrt(power / k);
        for (int i = 0; i < 12; i++)
        {
            double f = k * u * u * (u - speed) - power, slope = k * u * (3 * u - 2 * speed);
            double next = u - f / slope;
            if (!(next < u)) break;
            u = next;
        }

        double thrust = Math.Min(power / u, area * (Cavitation + Water * speed * speed / 2));
        if (float.IsFinite(pitch))
        {
            double near = inflow / pitch;
            thrust *= Math.Max(0, 1 - near * near * near);
        }

        return (float)(thrust * UnitsPerNewton);
    }

    /// <summary>
    /// The speed of the screw's wash behind it (units per second) while it pushes with <paramref name="thrust"/> (world units) at
    /// <paramref name="inflow"/>: the far wake's, what a rudder behind it is swept by.
    /// </summary>
    public static float Wash(VehicleDefinition d, float thrust, float inflow)
    {
        float radius = Diameter(d) / Metre / 2, area = MathF.PI * radius * radius, speed = MathF.Max(0, inflow / Metre);
        float newtons = MathF.Abs(thrust) / UnitsPerNewton;
        return MathF.Sqrt(speed * speed + 2 * newtons / (Water * area)) * Metre;
    }
}
