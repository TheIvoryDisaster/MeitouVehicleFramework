using System.Numerics;
using Meitou.Data.World;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// Hands the drawn water to the simulation (<see cref="DrawnWaves"/>): every frame, for each hull afloat, the drawn surface
/// (<see cref="ModContext.WaterSurface"/>) on a lattice fixed in the world over its footprint, grown by a margin and by the way it makes in
/// <see cref="LeadSeconds"/> (the tick reads it a frame or two later), stamped with the world's moment the frame shows. How fast the water
/// rises at each node is its change since a sample at least a tick older (the lattice is the world's, so the nodes are the same). Its
/// spacing is a share of the hull's beam: a narrow boat reads the chop it rocks in, a ship the waves it lies on. A new world starts with none.
/// Host thread. Also the console's <c>vehicle-waves</c> (dev tools): what the simulation reads under each hull against the drawn water.
/// </summary>
sealed class WaveSampler(ModContext mod, DrawnWaves waves)
{
    /// <summary>
    /// The lattice's spacing as a share of the beam, its least and most (units); the margin round the footprint (units) and the seconds of way
    /// it is grown by.
    /// </summary>
    const float BeamShare = 0.34f, MinSpacing = 6, MaxSpacing = 40, Margin = 8, LeadSeconds = 0.3f;
    /// <summary>
    /// How far over the water's level a hull's bottom may be and still be sampled (units): one thrown off a crest falls back into it.
    /// </summary>
    const float Clear = 60;
    /// <summary>
    /// The ticks a sample must be older to measure the water's rate against, and the most.
    /// </summary>
    const double RateTicks = 1, RateStale = 15;

    /// <summary>
    /// Each hull's sample the rates are measured against, and its last patch (whose rates stand until a new measure).
    /// </summary>
    Dictionary<int, DrawnWaves.Patch> _reference = [], _last = [];
    int _world = -1;

    internal void Update(ModFrame frame)
    {
        if (frame.WorldNumber != _world)
        {
            _world = frame.WorldNumber;
            (_reference, _last) = ([], []);
            waves.Publish(new Dictionary<int, DrawnWaves.Patch>());
        }

        if (frame.Snapshot.Extra<VehicleViews>() is not { } views) return;

        var before = frame.PreviousSnapshot;
        double ticks = before.Tick + (frame.Snapshot.Tick - before.Tick) * (double)frame.Alpha;
        var patches = new Dictionary<int, DrawnWaves.Patch>();
        var references = new Dictionary<int, DrawnWaves.Patch>();
        foreach (var v in views.All)
        {
            var d = v.Definition;
            if (d.Medium != VehicleMedium.Water || v.Destroyed || v.Position.Y - d.Size.Y / 2 > WorldWater.Height + Clear) continue;

            var old = _reference.GetValueOrDefault(v.Id.Value);
            var patch = Sample(v, ticks, old, _last.GetValueOrDefault(v.Id.Value));
            patches[v.Id.Value] = patch;
            references[v.Id.Value] = old is not null && ticks - old.Ticks < RateTicks && ticks >= old.Ticks ? old : patch;
        }

        (_reference, _last) = (references, patches);
        waves.Publish(patches);
    }

    DrawnWaves.Patch Sample(VehicleSnapshot v, double ticks, DrawnWaves.Patch? old, DrawnWaves.Patch? last)
    {
        var d = v.Definition;
        float spacing = Math.Clamp(BeamShare * d.Size.X, MinSpacing, MaxSpacing);
        float reach = new Vector2(d.Size.X, d.Size.Z).Length() / 2 + Margin + MathF.Abs(v.Speed) * LeadSeconds;
        int i0 = (int)MathF.Floor((v.Position.X - reach) / spacing), k0 = (int)MathF.Floor((v.Position.Z - reach) / spacing);
        int columns = (int)MathF.Ceiling((v.Position.X + reach) / spacing) - i0 + 1, rows = (int)MathF.Ceiling((v.Position.Z + reach) / spacing) - k0 + 1;
        var heights = new float[columns * rows];
        var rates = new float[heights.Length];
        bool measured = old is not null && old.Spacing == spacing && ticks - old.Ticks is >= RateTicks and <= RateStale;
        // Not measured this frame: the last measure stands.
        var from = measured ? old : last is not null && last.Spacing == spacing ? last : null;
        for (int k = 0; k < rows; k++)
        {
            for (int i = 0; i < columns; i++)
            {
                int at = k * columns + i;
                heights[at] = mod.WaterSurface(new Vector3((i0 + i) * spacing, WorldWater.Height, (k0 + k) * spacing));
                if (from is null) continue;

                int oi = i0 + i - from.I0, ok = k0 + k - from.K0;
                if (oi < 0 || ok < 0 || oi >= from.Columns || ok >= from.Rows) continue;

                int was = ok * from.Columns + oi;
                rates[at] = measured ? (heights[at] - from.Heights[was]) / (float)(ticks - from.Ticks) : from.Rates[was];
            }
        }

        return new DrawnWaves.Patch(ticks, spacing, i0, k0, columns, rows, heights, rates);
    }

    /// <summary>
    /// The console's <c>vehicle-waves</c>: for each hull its share of the waves, the height the simulation reads under its middle (as sampled
    /// a frame ago, the share in) against the drawn water there now, and its screw's immersion.
    /// </summary>
    internal string Report(ConsoleCommandContext c)
    {
        var hulls = c.Snapshot.Extra<VehicleViews>()?.All.Where(v => v.Definition.Medium == VehicleMedium.Water && !v.Destroyed).ToList() ?? [];
        if (hulls.Count == 0) return "no hulls";

        double ticks = c.Snapshot.Tick;
        return string.Join('\n', hulls.Select(v =>
        {
            var read = waves.At(v.Id, v.Position.X, v.Position.Z, ticks);
            float drawn = mod.WaterSurface(v.Position) - WorldWater.Height;
            string sim = read is { } r ? (WorldWater.Height + (r.Height - WorldWater.Height) * v.SeaShare - WorldWater.Height).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "none";
            return string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{v.Id.Value} {v.Definition.Id}: share {v.SeaShare:0.00}, read {sim}, drawn {drawn:0.00}, bottom {v.Position.Y - v.Definition.Size.Y / 2 - WorldWater.Height:0.00}, screw {v.Immersion:0.00}, rough {v.Roughness:0.00}{(v.TooRough ? " (no ramp)" : "")}");
        }));
    }
}
