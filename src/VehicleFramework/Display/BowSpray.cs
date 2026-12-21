using System.Globalization;
using System.Numerics;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// The white water a hull under way throws off its bow (display only): for the hulls nearest the camera that are afloat and going ahead,
/// kept up at both sides of the stem (<c>mod/vehicle_spray.pu</c>). The same water as a wave's on the hull (<see cref="HullSurf"/>):
/// white water that leaves the stem and runs aft along the hull's water line (<see cref="HullOutline"/>), sized by the hull's speed, so
/// it runs faster and further the faster the hull goes; and over it, from the Froude number (its speed over √(g × its length)) where a
/// bow wave breaks, the sheet the bow lifts, thrown out and aft as fast as a share of the hull's speed, so its height goes by the speed
/// (torn clumps and streaks at one speed, falling at a quarter of gravity, hung over the bow as a cloud; thrown out from the hull, the
/// white water stood off it). Its particles stay in the bow's frame (the systems' <c>keep_local</c>): thrown in the world, they fell
/// behind a fast hull and the spray seemed to start half way along it. On tracked points renewed each frame.
/// </summary>
sealed class BowSpray(ModContext mod)
{
    static readonly string[] Systems = ["vehicle_bow_churn", "vehicle_bow_sheet"];
    const int Churn = 0, Sheet = 1;
    /// <summary>
    /// How many hulls throw spray at once (the nearest to the camera) and how far from it (units).
    /// </summary>
    const int MaxHulls = 4;
    const float Reach = 2500;
    /// <summary>
    /// The Froude numbers the white water and the sheet over it start at.
    /// </summary>
    const float From = 0.12f, SheetFrom = 0.25f;
    /// <summary>
    /// Where the white water leaves, aft of the stem along the water line, and how far aft of that its way along the hull is taken to
    /// (beams); how far out from the hull it is aimed, as a share of its way along it (the white water's and the sheet's).
    /// </summary>
    const float StemAft = 0.04f, Run = 0.4f, Out = 0.12f, SheetOut = 0.6f;
    /// <summary>
    /// The hull's speed the white water is drawn for (units per second) and the least and most it is sized by: the size scales its speed
    /// along the hull, how far it gets and its particles, so it grows with the hull's speed. How long a kept system emits past its last
    /// renewal (seconds).
    /// </summary>
    const float DrawnSpeed = 50, MinSize = 0.35f, MaxSize = 1.8f, Renewal = 0.3f;
    /// <summary>
    /// How high the white water gets at size 1 (units, for whether a wave hides it); the sheet's speed up as a share of the hull's, the
    /// speed the system is drawn at (units per second), and the least and most it is sized by (a planing skiff's spray goes out flat, not
    /// up by its speed).
    /// </summary>
    const float Height = 8, Lift = 0.6f, SheetSpeed = 25, MinSheet = 0.6f, MaxSheet = 1.8f;
    static readonly int[] Sides = [-1, 1];

    readonly List<(VehicleSnapshot Vehicle, Vector3 Position, Quaternion Rotation, float Froude, float Distance)> _offered = [];
    /// <summary>
    /// The layers each hull keeps on each side of its bow.
    /// </summary>
    readonly HashSet<(VehicleId Vehicle, int Side, int Layer)> _kept = [];
    readonly HashSet<(VehicleId, int, int)> _wanted = [];
    readonly Func<Vector3, float> _surface = mod.WaterSurface;
    Vector3 _eye;

    internal void Offer(VehicleSnapshot v, Vector3 position, Quaternion rotation, Vector3 camera, float wet)
    {
        if (v.Speed <= 0 || v.Ramps.Any(r => r.Lowered > 0) || wet <= 0) return;

        float froude = v.Speed / MathF.Sqrt(VehiclePhysics.Gravity * MathF.Max(v.Definition.Size.Z, 1));
        float d2 = Vector3.DistanceSquared(position, camera);
        _eye = camera;
        if (froude > From && d2 <= Reach * Reach) _offered.Add((v, position, rotation, froude, d2));
    }

    /// <summary>
    /// After the frame's offers: the nearest hulls' spray kept, the others' stopped.
    /// </summary>
    internal void Show()
    {
        _wanted.Clear();
        if (_offered.Count > 0 && Systems.All(mod.HasEffect))
        {
            _offered.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            for (int i = 0; i < _offered.Count && i < MaxHulls; i++) Throws(_offered[i].Vehicle, _offered[i].Position, _offered[i].Rotation, _offered[i].Froude);
        }

        _offered.Clear();
        if (_kept.Count == _wanted.Count) return;

        foreach (var key in _kept.Where(k => !_wanted.Contains(k)).ToArray())
        {
            mod.StopEffect(Systems[key.Layer], Anchor(key.Vehicle, key.Side, key.Layer, default, default));
            _kept.Remove(key);
        }
    }

    void Throws(VehicleSnapshot v, Vector3 position, Quaternion rotation, float froude)
    {
        var d = v.Definition;
        float churn = Math.Clamp(v.Speed / DrawnSpeed, MinSize, MaxSize);
        float sheet = Math.Clamp(Lift * v.Speed / SheetSpeed, MinSheet, MaxSheet);
        var tint = HullSurf.Tint(v.Daylight);
        foreach (int side in Sides)
        {
            var (at, outward) = HullOutline.FromStem(d, side, StemAft * d.Size.X);
            var aft = HullOutline.FromStem(d, side, (StemAft + Run) * d.Size.X).At - at;
            var point = position + Vector3.Transform(new Vector3(at.X, 0, at.Y), rotation);
            point.Y = mod.WaterSurface(point);
            // A wave between the camera and the bow hides it: nothing new is thrown there (what flies lives out).
            if (WaterSight.Hidden(_surface, _eye, point, Height * churn)) continue;

            var along = Flat(new Vector3(aft.X, 0, aft.Y), rotation);
            var away = Flat(new Vector3(outward.X, 0, outward.Y), rotation);
            Keep((v.Id, side, Churn), Anchor(v.Id, side, Churn, point, Turn(along + away * Out)).Sized(churn), tint);
            if (froude >= SheetFrom) Keep((v.Id, side, Sheet), Anchor(v.Id, side, Sheet, point, Turn(along + away * SheetOut)).Sized(sheet), tint);
        }
    }

    static Vector3 Flat(Vector3 local, Quaternion rotation)
    {
        var flat = Vector3.Transform(local, rotation) with { Y = 0 };
        return flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.Zero;
    }

    /// <summary>
    /// A system's +z turned to <paramref name="way"/>.
    /// </summary>
    static Quaternion Turn(Vector3 way) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(way.X, way.Z));

    /// <summary>
    /// Keeps a layer on a hull's side in <paramref name="tint"/> (<see cref="HullSurf.Tint"/>).
    /// </summary>
    void Keep((VehicleId Vehicle, int Side, int Layer) key, EffectAnchor anchor, Vector3 tint)
    {
        if (mod.KeepEffect(Systems[key.Layer], anchor.LitTranslucent().AtFullResolution(), Renewal, tint)) _kept.Add(key);
        _wanted.Add(key);
    }

    static EffectAnchor Anchor(VehicleId id, int side, int layer, Vector3 at, Quaternion turn) =>
        EffectAnchor.Tracked(string.Create(CultureInfo.InvariantCulture, $"bow spray {side} {layer} {id.Value}"), at, turn);
}
