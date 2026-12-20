using System.Collections.Frozen;

namespace VehicleFramework.Vehicles;

/// <summary>
/// The waves the hulls float on, as the simulation reads them (<see cref="HullSea.Water"/>): the one seam between the hulls' physics and
/// wherever the waves come from. In the game that is the water the renderer draws (<see cref="DrawnWaves"/>), on purpose: for this framework
/// the water is an active medium like rough terrain. The tests give waves of their own; with none the water is flat.
/// </summary>
public interface IHullWaves
{
    /// <summary>
    /// The water's surface under (<paramref name="x"/>, <paramref name="z"/>) for <paramref name="hull"/> at the world's
    /// <paramref name="ticks"/> (fractions between ticks too): its height (world units) and how fast it rises (units a tick); null where there
    /// is nothing to read there (flat water at the level).
    /// </summary>
    (float Height, float Rate)? At(VehicleId hull, float x, float z, double ticks);

    /// <summary>
    /// Whether there is water to read for <paramref name="hull"/> at <paramref name="ticks"/> (a hull without it eases onto flat water).
    /// </summary>
    bool Covers(VehicleId hull, double ticks);
}

/// <summary>
/// The drawn water under each hull, sampled by the display every frame (<c>Display/WaveSampler</c>) and read by the tick: a patch of heights
/// on a lattice fixed in the world round where the hull will be, with how fast each rises, swapped in whole (the tick only reads the
/// patches it finds). A patch older than <see cref="MaxAge"/> ticks is none (flat water: no frames, a paused display, another world); between
/// frames the water is carried on by its rate for at most <see cref="MaxLead"/> ticks (ticks outrun frames at a high game speed), then held.
/// Accepted on purpose: without a renderer (a server, the tests, <c>mod-check</c>), with the Faithful water and past the waves' fade from the
/// camera the hulls float on flat water, and on the sea the simulation is not repeatable.
/// </summary>
public sealed class DrawnWaves : IHullWaves
{
    /// <summary>
    /// The oldest patch read (ticks), and the longest a patch's water is carried on by its rate.
    /// </summary>
    public const double MaxAge = 30, MaxLead = 6;

    /// <summary>
    /// One hull's water: sampled at <paramref name="Ticks"/> on a lattice of <paramref name="Spacing"/> units whose first node is
    /// (<paramref name="I0"/>, <paramref name="K0"/>) spacings from the world's origin, <paramref name="Columns"/> along x and
    /// <paramref name="Rows"/> along z; heights and rates (units a tick) row by row.
    /// </summary>
    public sealed record Patch(double Ticks, float Spacing, int I0, int K0, int Columns, int Rows, float[] Heights, float[] Rates);

    FrozenDictionary<int, Patch> _patches = FrozenDictionary<int, Patch>.Empty;

    /// <summary>
    /// The frame's patches by vehicle id, in place of the last (host thread).
    /// </summary>
    public void Publish(IReadOnlyDictionary<int, Patch> patches) => Volatile.Write(ref _patches, patches.ToFrozenDictionary());

    Patch? Fresh(VehicleId hull, double ticks) =>
        Volatile.Read(ref _patches).TryGetValue(hull.Value, out var patch) && Math.Abs(ticks - patch.Ticks) <= MaxAge ? patch : null;

    public bool Covers(VehicleId hull, double ticks) => Fresh(hull, ticks) is not null;

    public (float Height, float Rate)? At(VehicleId hull, float x, float z, double ticks)
    {
        if (Fresh(hull, ticks) is not { } p) return null;

        float u = x / p.Spacing - p.I0, w = z / p.Spacing - p.K0;
        if (!(u >= 0 && w >= 0 && u <= p.Columns - 1 && w <= p.Rows - 1)) return null;

        int i = Math.Min((int)u, p.Columns - 2), k = Math.Min((int)w, p.Rows - 2);
        float fu = u - i, fw = w - k;
        float Lerp(float[] a)
        {
            int at = k * p.Columns + i;
            float near = a[at] + (a[at + 1] - a[at]) * fu, far = a[at + p.Columns] + (a[at + p.Columns + 1] - a[at + p.Columns]) * fu;
            return near + (far - near) * fw;
        }

        float rate = Lerp(p.Rates);
        double age = ticks - p.Ticks;
        return (Lerp(p.Heights) + rate * (float)Math.Clamp(age, 0, MaxLead), age > MaxLead ? 0 : rate);
    }
}
